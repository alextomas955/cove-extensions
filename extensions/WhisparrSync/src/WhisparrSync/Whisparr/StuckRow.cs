using System.Text.Json.Nodes;
using static WhisparrSync.Whisparr.WhisparrPayloadReader;

namespace WhisparrSync.Whisparr;

/// <summary>
/// A finished download that waits in Whisparr's queue for the user. <c>Scene</c> is null where Whisparr
/// knows none, and where the read did not ask for it. <c>IsNotAScene</c> is a download for a movie or a
/// JAV title. <c>Blocked</c> is false where Whisparr could not use the file at all.
/// </summary>
/// <remarks>
/// Whisparr keeps the scene as it was when it first saw the download. So <c>SceneHasFile</c> does not show
/// a file the scene got since. <see cref="WhisparrInstance.ReadSceneHasFileAsync"/> does.
/// </remarks>
internal sealed record StuckRow(
    string DownloadId,
    string Name,
    int? SceneId,
    WhisparrCatalogueScene? Scene,
    bool IsNotAScene,
    bool SceneHasFile,
    bool Blocked,
    string? Reason)
{
    /// <summary>What the queue alone can say. The import checks more.</summary>
    internal bool MayImport => this is { Blocked: true, SceneId: not null, Scene: not null, SceneHasFile: false };

    // Null for every other row of the queue.
    internal static StuckRow? In(JsonObject row)
    {
        if (NonBlankText(row, "downloadId") is not { } downloadId
            || QueueProjector.DownloadOf(row) is not { NeedsADecision: true } download)
        {
            return null;
        }

        var scene = row["movie"] as JsonObject;
        return new StuckRow(
            downloadId,
            NonBlankText(row, "title") ?? downloadId,
            PositiveId(row, "movieId"),
            CatalogueSceneProjector.Scene(scene),
            scene is not null && ItemTypeOf(scene) is not WhisparrItemType.Scene,
            scene is not null && PositiveId(scene, "movieFileId") is not null,
            Text(row, "trackedDownloadState") == "importBlocked",
            download.Reason);
    }
}

/// <summary>
/// <c>Count</c> covers every such download. <c>First</c> holds a few: the ones Cove can import before
/// the others, and the oldest first.
/// </summary>
internal sealed record StuckRows(int Count, IReadOnlyList<StuckRow> First);

/// <summary>
/// What Whisparr answers about the files of one download. <c>Only</c> is null where it lists none or
/// several.
/// </summary>
internal sealed record DownloadedFiles(int Count, DownloadedFile? Only)
{
    internal static DownloadedFiles? In(string body)
    {
        if (ArrayIn(body) is not { } rows)
        {
            return null;
        }

        return new DownloadedFiles(rows.Count, rows is [JsonObject only] ? DownloadedFile.In(only) : null);
    }
}

/// <summary>
/// <c>SceneId</c> is null where Whisparr knows no scene for the file, and where it failed on the file. It
/// then names no objection either. <c>Reading</c> is null where it read no quality. <c>Row</c> is the
/// answer itself, because the import sends parts of it back.
/// </summary>
internal sealed record DownloadedFile(
    string? Path, int? SceneId, IReadOnlyList<string> Objections, FileReading? Reading, JsonObject Row)
{
    internal static DownloadedFile In(JsonObject row)
    {
        var scene = row["movie"] as JsonObject;
        return new DownloadedFile(
            NonBlankText(row, "path"),
            scene is null ? null : PositiveId(scene),
            [.. (row["rejections"] as JsonArray ?? []).OfType<JsonObject>()
                .Select(rejection => NonBlankText(rejection, "reason") ?? string.Empty)],
            FileReading.Of(row),
            row);
    }
}
