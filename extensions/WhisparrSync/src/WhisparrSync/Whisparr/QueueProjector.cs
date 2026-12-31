using System.Globalization;
using System.Text.Json.Nodes;
using WhisparrSync.Contracts;
using static WhisparrSync.Whisparr.WhisparrPayloadReader;

namespace WhisparrSync.Whisparr;

/// <param name="QueueId">Whisparr's own id of the row. It stays the same for as long as Whisparr follows the
/// download.</param>
/// <param name="SceneId">Null where Whisparr does not say which scene the download is for.</param>
/// <param name="CanBeRemoved">Whether it still runs, so that no finished file is lost with it.</param>
internal sealed record QueuedDownload(int QueueId, int? SceneId, bool CanBeRemoved)
{
    // Null for a row that cannot be named in a request.
    internal static QueuedDownload? In(JsonObject row)
        => PositiveId(row) is { } id
            ? new QueuedDownload(id, PositiveId(row, "movieId"), QueueProjector.DownloadOf(row) is { CanBeRemoved: true })
            : null;
}

internal static class QueueProjector
{
    internal static int? CountIn(string body)
        => ObjectIn(body)?["totalCount"] is JsonValue value && value.TryGetValue<int>(out var count) && count >= 0
            ? count
            : null;

    // Null where the answer is not a list of rows.
    internal static IReadOnlyDictionary<int, IReadOnlyList<SceneDownload>>? RowsIn(string? body, int sceneId)
        => ArrayIn(body) is { } rows
            ? ByScene(rows.OfType<JsonObject>().Where(row => PositiveId(row, "movieId") == sceneId))
            : null;

    // Holds only the rows of the scenes asked about, because a queue has no limit.
    internal static async Task<IReadOnlyDictionary<int, IReadOnlyList<SceneDownload>>> RowsInAsync(
        IAsyncEnumerable<JsonObject> rows, IReadOnlyCollection<int> asked, CancellationToken ct)
        => ByScene(await rows
            .Where(row => PositiveId(row, "movieId") is { } sceneId && asked.Contains(sceneId))
            .ToListAsync(ct)
            .ConfigureAwait(false));

    // Null where the answer is not a list of rows.
    internal static IReadOnlyList<QueuedDownload>? QueuedIn(string? body, int sceneId)
        => ArrayIn(body) is { } rows
            ?
            [
                .. rows.OfType<JsonObject>()
                    .Select(QueuedDownload.In)
                    .OfType<QueuedDownload>()
                    .Where(download => download.SceneId == sceneId),
            ]
            : null;

    // The download with the least time left is first, and of equal ones the furthest along. Whisparr sorts
    // its own queue by the same two.
    private static Dictionary<int, IReadOnlyList<SceneDownload>> ByScene(IEnumerable<JsonObject> rows)
    {
        var downloads = new Dictionary<int, List<SceneDownload>>();
        foreach (var entry in rows.OrderBy(TimeLeft).ThenByDescending(row => DoneOf(row) ?? 0))
        {
            if (PositiveId(entry, "movieId") is { } sceneId && DownloadOf(entry) is { } download)
            {
                if (!downloads.TryGetValue(sceneId, out var ofScene))
                {
                    downloads[sceneId] = ofScene = [];
                }

                ofScene.Add(download);
            }
        }

        return downloads.ToDictionary(held => held.Key, held => (IReadOnlyList<SceneDownload>)held.Value);
    }

    // A row with no time left stated is after every row that states one.
    private static TimeSpan TimeLeft(JsonObject row)
        => TimeSpan.TryParse(Text(row, "timeleft"), CultureInfo.InvariantCulture, out var left)
            ? left
            : TimeSpan.MaxValue;

    // The precedence of Whisparr's own queue view: an error on the tracked download outranks every
    // status, and a finished release reads its import step. A status with no stage here answers
    // null.
    internal static SceneDownload? DownloadOf(JsonObject row)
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
                ReasonIn(row),
                NeedsADecision: status == "completed" && IsWhisparrs(row));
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
            read,
            showsProgress ? PercentOf(row) : null,
            needsAttention ? ReasonIn(row) : null,
            StillRuns(read, row),
            read is SceneDownloadStage.ImportBlocked && IsWhisparrs(row));
    }

    // Whisparr also warns about each finished download in the client that it did not start and that is
    // in no category. Those stay at this state and name no indexer. A download of its own stays there
    // too, where Whisparr cannot open its path.
    private static bool IsWhisparrs(JsonObject row)
        => Text(row, "trackedDownloadState") != "downloading" || NonBlankText(row, "indexer") is not null;

    // The stage alone does not tell. A download client can call a download queued while it checks the whole
    // file, or warn about one that is whole.
    private static bool StillRuns(SceneDownloadStage stage, JsonObject row)
        => stage is SceneDownloadStage.Queued or SceneDownloadStage.Downloading or SceneDownloadStage.Paused
                or SceneDownloadStage.Pending or SceneDownloadStage.Warning
            && Text(row, "trackedDownloadState") is null or "downloading"
            && SizesOf(row) is not (_, <= 0);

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
        => SizesOf(row) is var (size, remaining) ? (size - remaining) / size * 100 : null;

    private static (double Size, double Left)? SizesOf(JsonObject row)
        => row["size"] is JsonValue sized
            && sized.TryGetValue<double>(out var size)
            && size > 0
            && row["sizeleft"] is JsonValue left
            && left.TryGetValue<double>(out var remaining)
                ? (size, remaining)
                : null;
}
