using Cove.Plugins;
using Microsoft.Extensions.DependencyInjection;
using WhisparrSync.Adding;
using WhisparrSync.Addressing;
using WhisparrSync.Connection;
using WhisparrSync.Jobs;
using WhisparrSync.Whisparr;

using CoreJobProgress = Cove.Core.Interfaces.IJobProgress;

namespace WhisparrSync.Syncing;

/// <summary>Adds the scenes of the library to Whisparr and links their files.</summary>
/// <remarks>Scenes alone, because Whisparr makes the studio and the performers of a scene itself.</remarks>
internal sealed class SyncLibraryJob(
    SetupRecheck setup,
    SyncLibraryAiming aiming,
    SyncLibraryWalk walk,
    SyncCount count,
    OutboundRefusals refusals,
    IExtensionServiceScopeFactory scopes)
{
    internal const string JobId = "sync-library";

    internal async Task RunAsync(bool alsoMonitor, CoreJobProgress progress, CancellationToken ct)
    {
        var checkedAddress = await setup.RequireAsync(progress, ct).ConfigureAwait(false);

        var aim = await aiming.AimAsync(alsoMonitor, checkedAddress, progress, ct).ConfigureAwait(false);
        var run = await walk.RunAsync(aim, progress, ct).ConfigureAwait(false);
        await refusals.RecordAsync(run.Linked.AddressRefusals).ConfigureAwait(false);

        try
        {
            await EndAsync(aim.Target.Whisparr.Binding, run, ct).ConfigureAwait(false);
        }
        catch (OperationCanceledException) when (
            ct.IsCancellationRequested && run.Ending is RunEnding.Reached && !run.NothingToRegister)
        {
            // Every scene was offered before the stop, so the summary does not say yet that the job
            // stopped.
            progress.SetSummary((run with { Ending = RunEnding.Cancelled }).Summary);
            throw;
        }

        if (run.EverySceneFailed)
        {
            // The linking part of the summary holds the reason a scene was not added.
            throw new InvalidOperationException(
                run.Scenes[SceneRegistration.NotAdded] > 0 ? run.Summary : run.ScenesSummary);
        }
    }

    // What follows the last scene: the sync is recorded, and the counts are taken again.
    private async Task EndAsync(WhisparrBinding aimedAt, SyncLibraryRun run, CancellationToken ct)
    {
        ct.ThrowIfCancellationRequested();

        // Failed rather than completed, so the run does not read as a sync that reached every scene.
        if (run.Ending is RunEnding.StoppedAnswering)
        {
            throw new WhisparrStoppedAnsweringException();
        }

        if (!run.EverySceneFailed)
        {
            await RecordSyncedAsync(aimedAt.BaseAddress.ToString(), ct).ConfigureAwait(false);
        }

        await count.CountAgainAsync(aimedAt.Instance, ct).ConfigureAwait(false);
    }

    // Withheld where a save moved the address while the run was going: the instant describes an
    // instance the stored connection no longer names.
    private async Task RecordSyncedAsync(string aimedAt, CancellationToken ct)
    {
        await using var scope = scopes.CreateAsyncScope();
        var services = scope.ServiceProvider;
        var now = services.GetRequiredService<TimeProvider>().GetUtcNow();

        await services.GetRequiredService<OptionsWriter>().MutateCheckingAddressAsync(
            aimedAt,
            (stored, stillThere) => stillThere
                ? stored with
                {
                    Connection = stored.ConnectionOrNew(now) with { LastLibrarySyncAtUtc = now },
                }
                : stored,
            ct).ConfigureAwait(false);
    }
}
