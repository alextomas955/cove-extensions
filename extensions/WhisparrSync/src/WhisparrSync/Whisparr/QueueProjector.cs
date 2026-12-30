using System.Globalization;
using System.Text.Json.Nodes;
using WhisparrSync.Contracts;
using static WhisparrSync.Whisparr.WhisparrPayloadReader;

namespace WhisparrSync.Whisparr;

/// <summary><c>IsWholeQueue</c> is false where the queue goes on after this page.</summary>
internal sealed record QueuePage(Dictionary<int, SceneDownload> Downloads, bool IsWholeQueue);

internal static class QueueProjector
{
    internal static int? CountIn(string body)
        => ObjectIn(body)?["totalCount"] is JsonValue value && value.TryGetValue<int>(out var count) && count >= 0
            ? count
            : null;

    // Null where the answer is not a page of rows.
    internal static QueuePage? PageIn(string? body, IReadOnlyCollection<int> asked)
        => ObjectIn(body) is { } page && page["records"] is JsonArray rows
            ? new QueuePage(ByScene(rows, asked), WholeNumber(page, "totalRecords") <= rows.Count)
            : null;

    // Null where the answer is not a list of rows.
    internal static IReadOnlyDictionary<int, SceneDownload>? RowsIn(string? body, int sceneId)
        => ArrayIn(body) is { } rows ? ByScene(rows, [sceneId]) : null;

    // A scene with several rows takes the one with the least time left, and of equal ones the furthest along.
    // Whisparr sorts its own queue by the same two. A row of a scene not asked about is dropped, and so is one that names no scene.
    private static Dictionary<int, SceneDownload> ByScene(JsonArray rows, IReadOnlyCollection<int> asked)
    {
        var downloads = new Dictionary<int, SceneDownload>();
        foreach (var entry in rows.OfType<JsonObject>().OrderBy(TimeLeft).ThenByDescending(row => DoneOf(row) ?? 0))
        {
            if (PositiveId(entry, "movieId") is { } sceneId
                && asked.Contains(sceneId)
                && !downloads.ContainsKey(sceneId)
                && DownloadOf(entry) is { } download)
            {
                downloads[sceneId] = download;
            }
        }

        return downloads;
    }

    // A row with no time left stated is after every row that states one.
    private static TimeSpan TimeLeft(JsonObject row)
        => TimeSpan.TryParse(Text(row, "timeleft"), CultureInfo.InvariantCulture, out var left)
            ? left
            : TimeSpan.MaxValue;

    // The precedence of Whisparr's own queue view: an error on the tracked download outranks every
    // status, and a finished release reads its import step. A status with no stage here answers
    // null.
    private static SceneDownload? DownloadOf(JsonObject row)
    {
        var status = Text(row, "status");
        var health = Text(row, "trackedDownloadStatus");
        if (health == "error")
        {
            return new SceneDownload(
                status == "completed"
                    ? SceneDownloadStage.ImportFailed
                    : SceneDownloadStage.DownloadFailed,
                null,
                ReasonIn(row));
        }

        var stage = status switch
        {
            "failed" => SceneDownloadStage.DownloadFailed,
            "warning" => SceneDownloadStage.Warning,
            "delay" or "downloadClientUnavailable" => SceneDownloadStage.Pending,
            "queued" => SceneDownloadStage.Queued,
            "paused" => SceneDownloadStage.Paused,
            "downloading" => SceneDownloadStage.Downloading,

            // Some imports that Whisparr cannot make keep the step they were at, and only the warning
            // says so. It also stands while Whisparr tries the import again.
            "completed" => Text(row, "trackedDownloadState") switch
            {
                "importing" => SceneDownloadStage.Importing,
                "importBlocked" => SceneDownloadStage.ImportBlocked,
                _ when health == "warning" => SceneDownloadStage.ImportBlocked,
                "importPending" => SceneDownloadStage.WaitingToImport,
                _ => SceneDownloadStage.Downloaded,
            },
            _ => (SceneDownloadStage?)null,
        };

        if (stage is not { } read)
        {
            return null;
        }

        var showsProgress = read is SceneDownloadStage.Downloading or SceneDownloadStage.Paused;
        var needsAttention = read
            is SceneDownloadStage.DownloadFailed or SceneDownloadStage.ImportBlocked or SceneDownloadStage.Warning;
        return new SceneDownload(
            read, showsProgress ? PercentOf(row) : null, needsAttention ? ReasonIn(row) : null);
    }

    // An import explains itself in the messages, and a download client in errorMessage. An entry with
    // a title and no messages is only a heading.
    private static string? ReasonIn(JsonObject row)
    {
        var messages = (row["statusMessages"] as JsonArray ?? [])
            .OfType<JsonObject>()
            .SelectMany(entry => entry["messages"] as JsonArray ?? [])
            .OfType<JsonValue>()
            .Select(message => message.TryGetValue<string>(out var text) ? text : null)
            .Where(text => !string.IsNullOrWhiteSpace(text));
        var reason = string.Join(' ', messages);
        return reason.Length > 0 ? reason : NonBlankText(row, "errorMessage");
    }

    private static int? PercentOf(JsonObject row)
        => DoneOf(row) is { } done ? (int)Math.Clamp(Math.Floor(done), 0, 100) : null;

    // Not rounded, as Whisparr sorts by it. Null where the size is not known.
    private static double? DoneOf(JsonObject row)
    {
        if (row["size"] is not JsonValue sized
            || !sized.TryGetValue<double>(out var size)
            || size <= 0
            || row["sizeleft"] is not JsonValue left
            || !left.TryGetValue<double>(out var remaining))
        {
            return null;
        }

        return (size - remaining) / size * 100;
    }
}
