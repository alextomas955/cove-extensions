using WhisparrSync.Monitoring;
using CoreJobProgress = Cove.Core.Interfaces.IJobProgress;

namespace WhisparrSync.Linking;

// One scene a reader asked to link. A setup check that failed is this job's whole result, so it
// fails with that reason rather than ending as a link that worked.
internal sealed class LinkSceneFileJob(SceneLinking linking)
{
    internal async Task RunAsync(SceneToLink scene, CoreJobProgress progress, CancellationToken ct)
    {
        if (await linking.RunAsync([scene], (_, _) => { }, progress, ct).ConfigureAwait(false)
            is { } notReady)
        {
            throw new InvalidOperationException(notReady);
        }
    }
}
