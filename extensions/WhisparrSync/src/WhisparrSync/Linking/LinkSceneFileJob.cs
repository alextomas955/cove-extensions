using CoreJobProgress = Cove.Core.Interfaces.IJobProgress;

namespace WhisparrSync.Linking;

// The user asked for this one scene, so a setup check that failed fails the job.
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
