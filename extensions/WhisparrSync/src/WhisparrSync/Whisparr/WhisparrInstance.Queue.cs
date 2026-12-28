using System.Globalization;
using WhisparrSync.Contracts;
using WhisparrApi = Whisparr5.Net.Api;

namespace WhisparrSync.Whisparr;

internal sealed partial class WhisparrInstance
{
    // Well above the scenes one page shows, because a row past this page is not read.
    internal const int QueueRowsRead = 200;

    private const string QueuePath = "api/v5/queue";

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
}
