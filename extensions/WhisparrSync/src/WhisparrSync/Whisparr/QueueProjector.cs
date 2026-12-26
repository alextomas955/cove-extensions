using System.Text.Json.Nodes;
using WhisparrSync.Contracts;
using static WhisparrSync.Whisparr.WhisparrPayloadReader;

namespace WhisparrSync.Whisparr;

internal static class QueueProjector
{
    internal static int? CountIn(string body)
        => ObjectIn(body)?["totalCount"] is JsonValue value && value.TryGetValue<int>(out var count) && count >= 0
            ? count
            : null;

    // A scene with several queue rows takes the first row the answer lists for it, which is the
    // order the queue answered in. A row naming a scene not asked about is dropped, so the result
    // is bounded by the scenes asked about.
    //
    // Null where the answer is not a page of rows at all.
    internal static IReadOnlyDictionary<int, SceneDownload>? ByScene(
        string? body, IReadOnlyCollection<int> asked)
    {
        if (ObjectIn(body)?["records"] is not JsonArray rows)
        {
            return null;
        }

        var downloads = new Dictionary<int, SceneDownload>();
        foreach (var row in rows)
        {
            if (row is JsonObject entry
                && PositiveId(entry, "movieId") is { } sceneId
                && asked.Contains(sceneId)
                && !downloads.ContainsKey(sceneId)
                && DownloadOf(entry) is { } download)
            {
                downloads[sceneId] = download;
            }
        }

        return downloads;
    }

    // The precedence the instance's own queue status reads: an error on the tracked download
    // outranks every status, and a finished release reads its import step. A status this product
    // has no stage for answers null, so the scene states nothing rather than a guess.
    private static SceneDownload? DownloadOf(JsonObject row)
    {
        var status = Text(row, "status");
        if (Text(row, "trackedDownloadStatus") == "error")
        {
            return new SceneDownload(
                status == "completed"
                    ? SceneDownloadStage.ImportFailed
                    : SceneDownloadStage.DownloadFailed,
                null);
        }

        var stage = status switch
        {
            "failed" => SceneDownloadStage.DownloadFailed,
            "warning" => SceneDownloadStage.Warning,
            "delay" or "downloadClientUnavailable" => SceneDownloadStage.Pending,
            "queued" => SceneDownloadStage.Queued,
            "paused" => SceneDownloadStage.Paused,
            "downloading" => SceneDownloadStage.Downloading,
            "completed" => Text(row, "trackedDownloadState") switch
            {
                "importPending" => SceneDownloadStage.WaitingToImport,
                "importing" => SceneDownloadStage.Importing,
                "importBlocked" => SceneDownloadStage.ImportBlocked,
                _ => SceneDownloadStage.Downloaded,
            },
            _ => (SceneDownloadStage?)null,
        };

        if (stage is not { } read)
        {
            return null;
        }

        var showsProgress = read is SceneDownloadStage.Downloading or SceneDownloadStage.Paused;
        return new SceneDownload(read, showsProgress ? PercentOf(row) : null);
    }

    private static int? PercentOf(JsonObject row)
    {
        if (row["size"] is not JsonValue sized
            || !sized.TryGetValue<double>(out var size)
            || size <= 0
            || row["sizeleft"] is not JsonValue left
            || !left.TryGetValue<double>(out var remaining))
        {
            return null;
        }

        return (int)Math.Clamp(Math.Floor((size - remaining) / size * 100), 0, 100);
    }
}
