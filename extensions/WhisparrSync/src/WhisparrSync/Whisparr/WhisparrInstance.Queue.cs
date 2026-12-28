using System.Globalization;
using WhisparrSync.Contracts;
using WhisparrApi = Whisparr5.Net.Api;

namespace WhisparrSync.Whisparr;

internal sealed partial class WhisparrInstance
{
    // Well above the scenes one page shows, because a row past this page is not read.
    internal const int QueueRowsRead = 200;

    private const string QueuePath = "api/v5/queue";

    private const string SceneHistory = "its history of a scene";

    // The events that end a download: imported, failed, ignored, and found by a disk scan. The newest
    // of them says how the last download ended.
    private const string DownloadEnded = "eventType=3&eventType=4&eventType=9&eventType=10";

    public async Task<WhisparrAnswer<int?>> ReadQueueStatusAsync(CancellationToken ct)
        => (await GeneratedReadAsync(
                (WhisparrApi.QueueStatusApi api) => api.GetQueueStatusAsync(ct),
                ct,
                about: "the length of its queue")
                .ConfigureAwait(false))
            .Read(QueueProjector.CountIn);

    /// <summary>
    /// Keyed by Whisparr's own scene ids. An id with no key is a scene the queue names no stage
    /// for.
    /// </summary>
    public async Task<WhisparrAnswer<IReadOnlyDictionary<int, SceneDownload>>> ReadDownloadsAsync(
        IReadOnlyList<int> sceneIds, CancellationToken ct)
    {
        if (sceneIds.Count == 0)
        {
            return new WhisparrAnswer<IReadOnlyDictionary<int, SceneDownload>>(
                WhisparrOutcome.Accepted, null, new Dictionary<int, SceneDownload>());
        }

        // Hand-composed: the generated queue read joins movieIds into one comma-separated value,
        // and Whisparr binds its id array only from repeated keys, so it refuses a request naming
        // more than one scene.
        List<int> asked = [.. sceneIds];
        var named = string.Join(
            '&', asked.Select(id => "movieIds=" + id.ToString(CultureInfo.InvariantCulture)));
        var path = string.Create(
            CultureInfo.InvariantCulture, $"{QueuePath}?page=1&pageSize={QueueRowsRead}&{named}");
        var answered = await ContainedAsync(
                () => transport.SendAsync(
                    binding, HttpMethod.Get, path, body: null, WhisparrTransport.RequestTimeout, ct),
                RequestLost(Queue),
                ct)
            .ConfigureAwait(false);
        var downloads = answered.Read(body => QueueProjector.ByScene(body, asked));
        if (downloads.StatusCode is { } status && downloads.Value is null)
        {
            RequestLost(Queue)(string.Create(CultureInfo.InvariantCulture, $"answered {status}"));
        }

        return downloads;
    }

    /// <summary>
    /// Null where the last download of the scene did not fail, where Whisparr gives no reason, and where
    /// its history was not read.
    /// </summary>
    public async Task<SceneDownloadFailure?> ReadLastDownloadFailureAsync(int sceneId, CancellationToken ct)
    {
        // Hand-composed for the reason in ReadDownloadsAsync: the event types are an array too.
        var path = string.Create(
            CultureInfo.InvariantCulture,
            $"api/v5/history?movieIds={sceneId}&{DownloadEnded}&page=1&pageSize=1&sortKey={NewestFirstSortKey}&sortDirection=descending");
        var answered = await ContainedAsync(
                () => transport.SendAsync(
                    binding, HttpMethod.Get, path, body: null, WhisparrTransport.RequestTimeout, ct),
                RequestLost(SceneHistory),
                ct)
            .ConfigureAwait(false);
        if (answered.StatusCode is { } status && !answered.Taken)
        {
            RequestLost(SceneHistory)(string.Create(CultureInfo.InvariantCulture, $"answered {status}"));
        }

        return answered.Read(HistoryProjector.DownloadFailureIn).Value;
    }
}
