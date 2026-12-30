using System.Globalization;
using WhisparrSync.Contracts;
using GeneratedClient = Whisparr5.Net.Client;
using WhisparrApi = Whisparr5.Net.Api;

namespace WhisparrSync.Whisparr;

internal sealed partial class WhisparrInstance
{
    // Long enough that one request answers for an ordinary queue.
    internal const int QueueRowsRead = 200;

    private const string LeastTimeLeftSortKey = "timeleft";

    private const string SceneHistory = "its history of a scene";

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
    // One scene is asked for by its own route. Several share one page of the queue, and only where the
    // queue is longer than that page is each scene that is not on it asked for by itself. So the number of
    // requests is bounded by the scenes asked about, whatever the queue holds.
    //
    // The page is asked for in the order that QueueProjector chooses by. Where a request states no
    // direction, Whisparr lists the most time left first, and the download of a scene that has the least
    // can then be past the page while another one of the scene is on it.
    //
    // Not every build of Whisparr can filter its lists of the queue and the history by scene, and a query
    // value that it does not know is ignored with no error. So each row is compared with the scene.
    public async Task<WhisparrAnswer<IReadOnlyDictionary<int, SceneDownload>>> ReadDownloadsAsync(
        IReadOnlyList<int> sceneIds, CancellationToken ct)
    {
        var downloads = new Dictionary<int, SceneDownload>();
        if (sceneIds.Count > 1)
        {
            var first = await QueueReadAsync(
                    (WhisparrApi.QueueApi api) => api.GetQueueAsync(
                        page: 1,
                        pageSize: QueueRowsRead,
                        sortKey: LeastTimeLeftSortKey,
                        sortDirection: Whisparr5.Net.Model.SortDirection.Ascending,
                        cancellationToken: ct),
                    body => QueueProjector.PageIn(body, sceneIds),
                    ct)
                .ConfigureAwait(false);
            if (first.Value is not { } page)
            {
                return new WhisparrAnswer<IReadOnlyDictionary<int, SceneDownload>>(
                    first.Outcome, first.StatusCode, null);
            }

            downloads = page.Downloads;
            if (page.IsWholeQueue)
            {
                sceneIds = [];
            }
        }

        foreach (var sceneId in sceneIds.Where(sceneId => !downloads.ContainsKey(sceneId)))
        {
            var own = await QueueReadAsync(
                    (WhisparrApi.QueueDetailsApi api) => api.GetQueueDetailsAsync(
                        movieId: sceneId, cancellationToken: ct),
                    body => QueueProjector.RowsIn(body, sceneId),
                    ct)
                .ConfigureAwait(false);
            if (own.Value is not { } rows)
            {
                return new WhisparrAnswer<IReadOnlyDictionary<int, SceneDownload>>(
                    own.Outcome, own.StatusCode, null);
            }

            if (rows.TryGetValue(sceneId, out var download))
            {
                downloads[sceneId] = download;
            }
        }

        return new WhisparrAnswer<IReadOnlyDictionary<int, SceneDownload>>(
            WhisparrOutcome.Accepted, null, downloads);
    }

    /// <summary>
    /// Null where the last download of the scene did not fail, where Whisparr gives no reason, and where
    /// its history was not read.
    /// </summary>
    public async Task<SceneDownloadFailure?> ReadLastDownloadFailureAsync(int sceneId, CancellationToken ct)
    {
        // This route takes one event type at most, and the last download can have ended in several ways. So
        // the whole history of the scene is read.
        var answered = await GeneratedReadAsync(
                (WhisparrApi.HistoryApi api) => api.GetHistoryMovieAsync(movieId: sceneId, cancellationToken: ct),
                ct,
                about: SceneHistory)
            .ConfigureAwait(false);
        if (answered.StatusCode is { } status && !answered.Taken)
        {
            RequestLost(SceneHistory)(string.Create(CultureInfo.InvariantCulture, $"answered {status}"));
        }

        return answered.Read(body => HistoryProjector.DownloadFailureIn(body, sceneId)).Value;
    }

    private async Task<WhisparrAnswer<TRead>> QueueReadAsync<TApi, TResponse, TRead>(
        Func<TApi, Task<TResponse>> call, Func<string, TRead?> read, CancellationToken ct)
        where TApi : class
        where TResponse : GeneratedClient.IApiResponse
        where TRead : class
    {
        var answered = (await GeneratedReadAsync(call, ct, about: Queue).ConfigureAwait(false)).Read(read);
        if (answered.StatusCode is { } status && answered.Value is null)
        {
            RequestLost(Queue)(string.Create(CultureInfo.InvariantCulture, $"answered {status}"));
        }

        return answered;
    }
}
