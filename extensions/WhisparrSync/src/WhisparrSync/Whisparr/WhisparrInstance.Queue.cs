using System.Globalization;
using WhisparrSync.Contracts;
using WhisparrApi = Whisparr5.Net.Api;

namespace WhisparrSync.Whisparr;

// The instance's download queue: how long it is, and where the scenes a surface shows stand in it.
internal sealed partial class WhisparrInstance
{
    // A surface asks about the scenes it shows, at most one Missing page of them, and a scene
    // normally holds one queue row.
    internal const int QueueRowsRead = 200;

    private const string QueuePath = "api/v5/queue";

    /// <summary>Reads the instance's queue counts, one object however long the queue is.</summary>
    public async Task<WhisparrAnswer<int?>> ReadQueueStatusAsync(CancellationToken ct)
        => (await GeneratedReadAsync(
                (WhisparrApi.QueueStatusApi api) => api.GetQueueStatusAsync(ct),
                ct,
                about: "the length of its queue")
                .ConfigureAwait(false))
            .Read(QueueProjector.CountIn);

    /// <summary>Where each of the scenes <paramref name="sceneIds"/> names stands in the instance's queue.</summary>
    /// <remarks>
    /// Keyed by the instance's own scene ids. An id with no key is a scene the queue names no stage
    /// for. One request, which the instance filters to the scenes asked about and answers as one
    /// page of at most <see cref="QueueRowsRead"/> rows. A row past that page is not
    /// read, so the bound is set well above the scenes one surface shows.
    /// <para>
    /// An empty input answers empty with no request.
    /// </para>
    /// </remarks>
    public async Task<WhisparrAnswer<IReadOnlyDictionary<int, SceneDownload>>> ReadDownloadsAsync(
        IReadOnlyList<int> sceneIds, CancellationToken ct)
    {
        if (sceneIds.Count == 0)
        {
            return new WhisparrAnswer<IReadOnlyDictionary<int, SceneDownload>>(
                WhisparrOutcome.Accepted, null, new Dictionary<int, SceneDownload>());
        }

        // Hand-composed: the generated queue read joins movieIds into one comma-separated value,
        // and the instance binds its id array only from repeated keys, so it refuses a request
        // naming more than one scene.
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
