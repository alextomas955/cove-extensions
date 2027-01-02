using WhisparrSync.Connection;
using WhisparrSync.Identity;
using WhisparrSync.Jobs;
using WhisparrSync.Linking;
using CoreJobProgress = Cove.Core.Interfaces.IJobProgress;

namespace WhisparrSync.Scene;

/// <summary>
/// The linking part of a sync of selected scenes. It starts once every scene had its turn, so the
/// setup is checked again once and not for each scene.
/// </summary>
internal sealed class SceneBatchLinking(
    SetupRecheck setup, EntityIdentityPort identities, LinkAiming aiming, SceneHandOver handOver)
{
    private readonly List<int> _videos = [];

    internal LinkRun Linked { get; private set; } = new();

    internal string? NotLinkedBecause { get; private set; }

    internal void Take(int coveId) => _videos.Add(coveId);

    internal async Task LinkAsync(
        WhisparrTarget? resolved, SceneSyncProgress? synced, CoreJobProgress progress, CancellationToken ct)
    {
        if (resolved is not { } target || _videos.Count == 0)
        {
            return;
        }

        synced?.Report();

        var ending = await RunReport.EndingOfAsync(LinkTakenAsync, ct).ConfigureAwait(false);
        if (ending is not RunEnding.Reached)
        {
            Linked = Linked with { Ending = ending };
        }

        async Task LinkTakenAsync()
        {
            NotLinkedBecause = await setup.LinkingRefusalAsync(target, ct).ConfigureAwait(false);
            if (NotLinkedBecause is not null)
            {
                return;
            }

            var aimed = aiming.For(target, LinkAiming.NothingLinked);
            var identified = await identities.ResolveScenesAsync(_videos, aimed.Source, ct).ConfigureAwait(false);

            // Two videos can have one scene.
            string[] remoteIds = [.. identified.Select(scene => scene.RemoteId).Distinct()];
            synced?.Without(_videos.Count - remoteIds.Length);
            Linked = await aiming.RunAsync(
                aimed,
                pass => handOver.HandOverEachAsync(
                    pass with { Progress = progress, Synced = synced }, remoteIds.ToAsyncEnumerable, ct),
                ct).ConfigureAwait(false);
        }
    }
}
