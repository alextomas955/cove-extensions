using System.Text.Json.Nodes;
using WhisparrSync.Contracts;
using static WhisparrSync.Whisparr.WhisparrPayloadReader;

namespace WhisparrSync.Whisparr;

/// <summary>
/// <c>Import</c> is null for a record of anything but an import of a scene or a movie, and where the newest
/// record of the page about the file says that Whisparr deleted it.
/// </summary>
internal sealed record HistoryRecord(DateTimeOffset At, long Id, HistoryImport? Import);

/// <summary>
/// <c>Path</c> is null where the record carries no readable one. <c>RemoteId</c> is null for a file
/// Whisparr never matched, and for a movie, which <c>Movie</c> names. <c>HeldId</c> is Whisparr's own id of
/// either.
/// </summary>
internal sealed record HistoryImport(
    string? Path, string? RemoteId, long? Size, int? HeldId, WhisparrMovie? Movie = null);

/// <summary>
/// A release that Whisparr sent to a download client. <c>HeldId</c> is Whisparr's own id of what it is for.
/// <c>IsPicked</c> is whether the user picked it in Whisparr's interactive search.
/// </summary>
internal sealed record GrabbedRelease(int HeldId, bool IsPicked);

// History spells event types in camelCase. The webhook spells the same events in PascalCase.
internal static class HistoryProjector
{
    // The webhook calls the same event Download.
    internal const string ImportedEventType = "downloadFolderImported";

    // A request names an event type by its number.
    internal const int GrabbedEventNumber = 1;

    private const string EventType = "eventType";

    private const string DownloadFailedEventType = "downloadFailed";

    // The newest of these says how the last download of a scene ended.
    private static readonly string[] DownloadEnded =
        [ImportedEventType, DownloadFailedEventType, "downloadIgnored", "diskScanImported"];

    // Null where the body is no page of records. An empty page ends a walk, so the two must not be
    // confused. A page with a record that has no date or no id is refused whole, because a walk
    // stops and places pages by both.
    internal static IReadOnlyList<HistoryRecord>? PageIn(string body)
    {
        if (ObjectIn(body)?["records"] is not JsonArray rows)
        {
            return null;
        }

        var records = new List<HistoryRecord>(rows.Count);
        foreach (var row in rows)
        {
            if (row is not JsonObject record
                || Instant(record, "date") is not { } at
                || WholeNumber(record, "id") is not { } id)
            {
                return null;
            }

            var import = ImportIn(record);
            records.Add(new HistoryRecord(
                at, id, import?.Path is { } path && IsDeletedIn(rows, path.Equals) ? null : import));
        }

        return records;
    }

    // Null where the body is no page of records.
    internal static bool? NewestIsAnImportIn(string body)
        => ObjectIn(body)?["records"] is JsonArray rows
            ? RenderedText(rows.FirstOrDefault() as JsonObject, EventType) == ImportedEventType
            : null;

    // Null where the body is no page of records.
    internal static IReadOnlyList<GrabbedRelease>? GrabsIn(string body)
        => ObjectIn(body)?["records"] is JsonArray rows
            ? [.. rows.OfType<JsonObject>()
                .Where(row => PositiveId(row, "movieId") is not null)
                .Select(row => new GrabbedRelease(
                    PositiveId(row, "movieId")!.Value,
                    RenderedText(row["data"] as JsonObject, "releaseSource") == "InteractiveSearch"))]
            : null;

    // The body is the history of one scene, newest first. Null where the last download of the scene did not
    // fail, or gives no reason for it.
    internal static SceneDownloadFailure? DownloadFailureIn(string body)
        => ArrayIn(body)?.OfType<JsonObject>().FirstOrDefault(row =>
                DownloadEnded.Contains(RenderedText(row, EventType))) is { } newest
            && RenderedText(newest, EventType) == DownloadFailedEventType
            && Instant(newest, "date") is { } at
            && NonBlankText(newest["data"] as JsonObject, "message") is { } reason
                ? new SceneDownloadFailure(at, reason)
                : null;

    // The body is the history of one scene or movie.
    internal static bool IsDeletedIn(string body, Func<string, bool> isItsPath)
        => ArrayIn(body) is { } rows && IsDeletedIn(rows, isItsPath);

    // Whisparr can have got a file at the same path again, by a download or because it found one on disk. So the
    // newest record about the path decides.
    private static bool IsDeletedIn(JsonArray rows, Func<string, bool> isItsPath)
        => rows.OfType<JsonObject>()
            .Where(row => (DeletedIn(row) ?? RenderedText(row["data"] as JsonObject, "importedPath")) is { } path
                && isItsPath(path))
            .MaxBy(row => WholeNumber(row, "id")) is { } newest
                && DeletedIn(newest) is not null;

    // Whisparr writes the same event with another reason where it only dropped its record of the file.
    private static string? DeletedIn(JsonObject record)
        => RenderedText(record, EventType) == "movieFileDeleted"
            && RenderedText(record["data"] as JsonObject, "reason") is "Upgrade" or "Manual"
                ? RenderedText(record, "sourceTitle")
                : null;

    private static HistoryImport? ImportIn(JsonObject record)
    {
        if (RenderedText(record, EventType) != ImportedEventType)
        {
            return null;
        }

        // Whisparr records the imports of every item type under this same event.
        var item = record["movie"] as JsonObject;
        var data = record["data"] as JsonObject;
        var path = RenderedText(data, "importedPath");
        var size = WholeNumber(data, "size");
        var heldId = PositiveId(record, "movieId");
        if (item is null || ItemTypeOf(item) is WhisparrItemType.Scene)
        {
            return new HistoryImport(path, RemoteId(item, "foreignId"), size, heldId);
        }

        return ItemTypeOf(item) is WhisparrItemType.Movie && WhisparrMovie.FromResource(item) is { } movie
            ? new HistoryImport(path, null, size, heldId, movie)
            : null;
    }
}
