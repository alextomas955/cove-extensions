using System.Globalization;
using WhisparrSync.Contracts;

namespace WhisparrSync.Whisparr;

// The instance's download queue, read for the scenes a surface shows.
internal sealed partial class WhisparrInstance
{
    // A surface asks about the scenes it shows, at most one Missing page of them, and a scene
    // normally holds one queue row.
    internal const int QueueRowsRead = 200;

    private const string QueuePath = "api/v5/queue";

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
    /// <exception cref="HttpRequestException">
    /// Nothing whole arrived, or the answer could not be read. Raised rather than answered as an
    /// empty queue, which would state that nothing is downloading.
    /// </exception>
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
            .SendAsync(
                binding.BaseAddress,
                binding.ApiKey,
                HttpMethod.Get,
                path,
                body: null,
                WhisparrTransport.RequestTimeout,
                ct)
            .ConfigureAwait(false);

        if (answered.Outcome() is not MonitorRefusalKind.None)
        {
            throw new HttpRequestException("The instance did not answer its queue.");
        }

        return QueueProjector.ByScene(answered.Body, asked)
            ?? throw new HttpRequestException(
                "The instance's answer could not be read as its queue.");
    }
}
