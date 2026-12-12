using System.Globalization;
using WhisparrSync.Contracts;
using WhisparrApi = Whisparr5.Net.Api;

namespace WhisparrSync.Whisparr;

// What the instance is doing now: its download queue and its health checks.
internal sealed partial class WhisparrInstance
{
    // A surface asks about the scenes it shows, at most one Missing page of them, and a scene
    // normally holds one queue row.
    internal const int QueueRowsRead = 200;

    private const string QueuePath = "api/v5/queue";

    public async Task<IReadOnlyDictionary<int, SceneDownload>> ReadDownloadsAsync(
        IReadOnlyList<int> sceneIds, CancellationToken ct)
    {
        ArgumentNullException.ThrowIfNull(sceneIds);

        if (sceneIds.Count == 0)
        {
            return new Dictionary<int, SceneDownload>();
        }

        // Hand-composed: the generated queue read joins movieIds into one comma-separated value,
        // and the instance binds its id array only from repeated keys, so it refuses a request
        // naming more than one scene.
        List<int> asked = [.. sceneIds];
        var named = string.Join(
            '&', asked.Select(id => "movieIds=" + id.ToString(CultureInfo.InvariantCulture)));
        var path = string.Create(
            CultureInfo.InvariantCulture, $"{QueuePath}?page=1&pageSize={QueueRowsRead}&{named}");
        var answered = await transport
            .SendAsync(binding.BaseAddress, binding.ApiKey, HttpMethod.Get, path, body: null, ct)
            .ConfigureAwait(false);

        if (answered.Outcome() is not MonitorRefusalKind.None)
        {
            throw new HttpRequestException("The instance did not answer its queue.");
        }

        return QueueProjector.ByScene(answered.Body, asked)
            ?? throw new HttpRequestException(
                "The instance's answer could not be read as its queue.");
    }

    public Task<WhisparrResponse> ReadHealthAsync(CancellationToken ct)
        => GeneratedReadAsync(api => api.Api<WhisparrApi.IHealthApi>().GetHealthAsync(ct));
}
