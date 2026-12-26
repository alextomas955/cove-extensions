using Microsoft.Extensions.Logging;
using WhisparrSync.Contracts;
using WhisparrSync.Diagnostics;

namespace WhisparrSync.Whisparr;

// The scene tab and the Missing page both state a download beside facts read elsewhere, so a queue
// that did not answer leaves those facts standing and states no download. A surface showing no
// scene the instance holds asks nothing.
internal static class SceneDownloadReading
{
    internal static async Task<IReadOnlyDictionary<int, SceneDownload>> ReadAsync(
        WhisparrInstance instance,
        WhisparrBinding binding,
        IReadOnlyList<int> sceneIds,
        ILogger log,
        CancellationToken ct)
    {
        if (sceneIds.Count == 0)
        {
            return new Dictionary<int, SceneDownload>();
        }

        return await Containment.AnswerOrNullAsync(
                () => instance.ReadDownloadsAsync(sceneIds, ct), "its queue", binding, log, ct)
            .ConfigureAwait(false)
            ?? new Dictionary<int, SceneDownload>();
    }
}
