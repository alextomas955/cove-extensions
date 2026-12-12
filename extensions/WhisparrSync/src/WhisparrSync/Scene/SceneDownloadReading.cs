using Microsoft.Extensions.Logging;
using WhisparrSync.Contracts;
using WhisparrSync.Whisparr;

namespace WhisparrSync.Scene;

// The scene tab and the Missing page both state a download beside facts read elsewhere, so a queue
// that did not answer leaves those facts standing and states no download. A surface showing no
// scene the instance holds asks nothing.
internal static class SceneDownloadReading
{
    internal static async Task<IReadOnlyDictionary<int, SceneDownload>> ReadAsync(
        IWhisparrClient instance,
        WhisparrBinding binding,
        IReadOnlyList<int> sceneIds,
        ILogger log,
        CancellationToken ct)
    {
        if (sceneIds.Count == 0)
        {
            return new Dictionary<int, SceneDownload>();
        }

        try
        {
            return await instance.ReadDownloadsAsync(sceneIds, ct).ConfigureAwait(false);
        }
        catch (Exception failure) when (OutboundFailure.Contained(failure, ct))
        {
            WhisparrSyncLog.QueueReadContained(
                log, WhisparrSyncLog.Classify(failure), binding.BaseAddress.Host);
            return new Dictionary<int, SceneDownload>();
        }
    }
}
