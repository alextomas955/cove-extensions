using System.Text.Json.Nodes;
using WhisparrSync.Contracts;
using static WhisparrSync.Whisparr.WhisparrPayloadReader;

namespace WhisparrSync.Whisparr;

/// <summary><c>Import</c> is null for a record of anything but an import of a scene or a
/// movie.</summary>
internal sealed record HistoryRecord(DateTimeOffset At, long Id, HistoryImport? Import);

/// <summary>
/// <c>Path</c> is null where the record carries no readable one. <c>RemoteId</c> is null for a file
/// Whisparr never matched, and for a movie, which <c>Movie</c> names.
/// </summary>
internal sealed record HistoryImport(string? Path, string? RemoteId, long? Size, WhisparrMovie? Movie = null);

// History spells event types in camelCase. The webhook spells the same events in PascalCase.
internal static class HistoryProjector
{
    // The webhook calls the same event Download.
    internal const string ImportedEventType = "downloadFolderImported";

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

            records.Add(new HistoryRecord(at, id, ImportIn(record)));
        }

        return records;
    }

    // Null where the body is no page of records.
    internal static bool? NewestIsAnImportIn(string body)
        => ObjectIn(body)?["records"] is JsonArray rows
            ? RenderedText(rows.FirstOrDefault() as JsonObject, "eventType") == ImportedEventType
            : null;

    // The body is the history of one scene, newest first. Null where the last download of the scene did not
    // fail, or gives no reason for it.
    internal static SceneDownloadFailure? DownloadFailureIn(string body)
        => ArrayIn(body)?.OfType<JsonObject>().FirstOrDefault(row =>
                DownloadEnded.Contains(RenderedText(row, "eventType"))) is { } newest
            && RenderedText(newest, "eventType") == DownloadFailedEventType
            && Instant(newest, "date") is { } at
            && NonBlankText(newest["data"] as JsonObject, "message") is { } reason
                ? new SceneDownloadFailure(at, reason)
                : null;

    private static HistoryImport? ImportIn(JsonObject record)
    {
        if (RenderedText(record, "eventType") != ImportedEventType)
        {
            return null;
        }

        // Whisparr records the imports of every item type under this same event.
        var item = record["movie"] as JsonObject;
        var data = record["data"] as JsonObject;
        var path = RenderedText(data, "importedPath");
        var size = WholeNumber(data, "size");
        if (item is null || ItemTypeOf(item) is WhisparrItemType.Scene)
        {
            return new HistoryImport(path, RemoteId(item, "foreignId"), size);
        }

        return ItemTypeOf(item) is WhisparrItemType.Movie && WhisparrMovie.FromResource(item) is { } movie
            ? new HistoryImport(path, null, size, movie)
            : null;
    }
}
