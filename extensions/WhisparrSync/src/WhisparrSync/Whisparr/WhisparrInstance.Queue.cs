using System.Globalization;
using WhisparrSync.Contracts;
using GeneratedClient = Whisparr5.Net.Client;
using WhisparrApi = Whisparr5.Net.Api;

namespace WhisparrSync.Whisparr;

internal sealed partial class WhisparrInstance
{
    private const string QueueDetailsPath = "api/v5/queue/details";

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
    // Whisparr takes one scene at most, so for several its whole queue is read as it arrives, and only their
    // rows are kept. A page of the queue would not do: a scene on it can have more downloads after it.
    public async Task<WhisparrAnswer<IReadOnlyDictionary<int, IReadOnlyList<SceneDownload>>>> ReadDownloadsAsync(
        IReadOnlyList<int> sceneIds, CancellationToken ct)
        => sceneIds switch
        {
            [] => new WhisparrAnswer<IReadOnlyDictionary<int, IReadOnlyList<SceneDownload>>>(
                WhisparrOutcome.Accepted, null, new Dictionary<int, IReadOnlyList<SceneDownload>>()),
            [var one] => await QueueReadAsync(
                (WhisparrApi.QueueDetailsApi api) => api.GetQueueDetailsAsync(movieId: one, cancellationToken: ct),
                body => QueueProjector.RowsIn(body, one),
                ct).ConfigureAwait(false),
            _ => await RowsAsync(
                QueueDetailsPath,
                rows => QueueProjector.RowsInAsync(rows, sceneIds, ct),
                RequestLost(Queue),
                ct).ConfigureAwait(false),
        };

    /// <summary>
    /// Every download that Whisparr says is for the scene, also one that it holds back. A row that names
    /// another scene or none is never in the answer, whatever Whisparr answered.
    /// </summary>
    public Task<WhisparrAnswer<IReadOnlyList<QueuedDownload>>> ReadQueuedDownloadsOfAsync(
        int sceneId, CancellationToken ct)
        => QueueReadAsync(
            (WhisparrApi.QueueDetailsApi api) => api.GetQueueDetailsAsync(movieId: sceneId, cancellationToken: ct),
            body => QueueProjector.QueuedIn(body, sceneId),
            ct);

    /// <summary>Which of the rows are still in the queue, whatever scene they name now.</summary>
    // Whisparr has no route for one row, so its whole queue is read as it arrives.
    public Task<WhisparrAnswer<IReadOnlyList<QueuedDownload>>> FindQueuedDownloadsAsync(
        IReadOnlyCollection<int> queueIds, CancellationToken ct)
        => RowsAsync<IReadOnlyList<QueuedDownload>>(
            QueueDetailsPath,
            async rows =>
            {
                var found = new List<QueuedDownload>();
                await foreach (var row in rows.WithCancellation(ct).ConfigureAwait(false))
                {
                    if (QueuedDownload.In(row) is { } download && queueIds.Contains(download.QueueId))
                    {
                        found.Add(download);
                    }
                }

                return found;
            },
            RequestLost(Queue),
            ct);

    /// <summary>
    /// Takes one download out of the queue. The download client deletes it with everything it has
    /// downloaded, a finished file too. Not found is a row that is gone already.
    /// </summary>
    /// <param name="queueId">Whisparr's own id of the row. The caller answers for what it names.</param>
    // Not blocked for later, so Whisparr can find the same release again.
    public async Task<WhisparrAnswer> RemoveFromQueueAsync(int queueId, CancellationToken ct)
    {
        ArgumentOutOfRangeException.ThrowIfLessThan(queueId, 1);

        return await GeneratedSendAsync(
            (WhisparrApi.QueueApi api) => api.DeleteQueueByIdAsync(
                queueId, removeFromClient: true, blocklist: false, cancellationToken: ct),
            ct,
            about: Queue).ConfigureAwait(false);
    }

    /// <summary>
    /// Null where the last download of the scene did not fail, where Whisparr gives no reason, and where
    /// its history was not read.
    /// </summary>
    // This route takes one event type at most, and the last download can have ended in several ways. So the whole
    // history of the scene is read.
    public async Task<SceneDownloadFailure?> ReadLastDownloadFailureAsync(int sceneId, CancellationToken ct)
        => (await ReadHistoryOfAsync(sceneId, ct).ConfigureAwait(false)).Read(HistoryProjector.DownloadFailureIn).Value;

    /// <summary>
    /// Whether Whisparr deleted the file that it had at the path that <paramref name="isItsPath"/> accepts.
    /// </summary>
    public async Task<WhisparrAnswer<bool?>> ReadIsDeletedAsync(
        int entityId, Func<string, bool> isItsPath, CancellationToken ct)
        => (await ReadHistoryOfAsync(entityId, ct).ConfigureAwait(false))
            .Read<bool?>(body => HistoryProjector.IsDeletedIn(body, isItsPath));

    private async Task<WhisparrAnswer<string>> ReadHistoryOfAsync(int entityId, CancellationToken ct)
    {
        var answered = await GeneratedReadAsync(
                (WhisparrApi.HistoryApi api) => api.GetHistoryMovieAsync(movieId: entityId, cancellationToken: ct),
                ct,
                about: SceneHistory)
            .ConfigureAwait(false);
        if (answered.StatusCode is { } status && !answered.Taken)
        {
            RequestLost(SceneHistory)(string.Create(CultureInfo.InvariantCulture, $"answered {status}"));
        }

        return answered;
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
