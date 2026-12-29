using Cove.Plugins;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using WhisparrSync.Adding;
using WhisparrSync.Addressing;
using WhisparrSync.Connection;
using WhisparrSync.Jobs;
using WhisparrSync.Whisparr;

using CoreJobProgress = Cove.Core.Interfaces.IJobProgress;
using JobUnitOutcome = Cove.Core.Interfaces.JobUnitOutcome;

namespace WhisparrSync.Syncing;

/// <summary>
/// Adds the scenes of the library to Whisparr and links their files. Scenes alone, because Whisparr
/// makes the studio and the performers of a scene itself.
/// </summary>
internal sealed class SyncLibraryJob(
    SetupRecheck setup,
    SyncLibraryAiming aiming,
    SyncLibraryWalk walk,
    SyncCount count,
    OutboundRefusals refusals,
    IExtensionServiceScopeFactory scopes,
    IHostApplicationLifetime cove)
{
    internal const string JobId = "sync-library";

    internal async Task RunAsync(bool alsoMonitor, CoreJobProgress progress, CancellationToken ct)
    {
        var checkedAddress = await setup.RequireAsync(progress, ct).ConfigureAwait(false);
        await RecordUnfinishedAsync(true, ct).ConfigureAwait(false);
        try
        {
            await SyncAsync(alsoMonitor, checkedAddress, progress, ct).ConfigureAwait(false);
        }
        finally
        {
            // Cove cancels its jobs when it stops, and the job looks as one that the user cancelled.
            if (!(ct.IsCancellationRequested && cove.ApplicationStopping.IsCancellationRequested))
            {
                await RecordUnfinishedAsync(false, CancellationToken.None).ConfigureAwait(false);
            }
        }
    }

    private async Task SyncAsync(
        bool alsoMonitor, string? checkedAddress, CoreJobProgress progress, CancellationToken ct)
    {
        var aim = await aiming.AimAsync(alsoMonitor, checkedAddress, progress, ct).ConfigureAwait(false);
        var run = await walk.RunAsync(aim, progress, ct).ConfigureAwait(false);
        await refusals.RecordAsync(run.Linked.AddressRefusals).ConfigureAwait(false);

        var ended = run;
        try
        {
            await EndAsync(aim.Target.Whisparr.Binding, run, ct).ConfigureAwait(false);
        }
        catch (OperationCanceledException) when (
            ct.IsCancellationRequested && run.Ending is RunEnding.Reached && !run.NothingToRegister)
        {
            // Every scene was offered before the stop, so the summary does not say yet that the job
            // stopped.
            ended = run with { Ending = RunEnding.Cancelled };
            throw;
        }
        finally
        {
            // After the count, or the page would take a failed linking for a failed scene while it
            // counts. Cove clears the summary when a unit starts.
            ReportLinking(run, progress);
            progress.SetSummary(ended.Summary);
        }

        if (run.EverySceneFailed)
        {
            // The linking part of the summary holds the reason a scene was not added.
            throw new InvalidOperationException(
                run.Scenes[SceneRegistration.NotAdded] > 0 ? run.Summary : run.ScenesSummary);
        }
    }

    private static void ReportLinking(SyncLibraryRun run, CoreJobProgress progress)
    {
        if (run.LeftWorkUndone)
        {
            RunReport.ReportLinking(progress, JobUnitOutcome.Failed);
        }
        else if (run.Ending is RunEnding.Reached && !run.NothingToRegister)
        {
            RunReport.ReportLinking(progress, JobUnitOutcome.Succeeded);
        }
    }

    private async Task EndAsync(WhisparrBinding aimedAt, SyncLibraryRun run, CancellationToken ct)
    {
        ct.ThrowIfCancellationRequested();

        // Failed and not completed, because the run did not reach every scene.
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

    // Withheld where a save moved the address while the run was going.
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
                    Connection = stored.ConnectionOrNew(now) with
                    {
                        LastLibrarySyncAtUtc = now,
                        LibrarySyncIsUnfinished = false,
                    },
                }
                : stored,
            ct).ConfigureAwait(false);
    }

    private async Task RecordUnfinishedAsync(bool unfinished, CancellationToken ct)
    {
        await using var scope = scopes.CreateAsyncScope();
        await scope.ServiceProvider.GetRequiredService<OptionsWriter>().MutateAsync(
            stored => stored.Connection is { } connection
                ? stored with { Connection = connection with { LibrarySyncIsUnfinished = unfinished } }
                : stored,
            ct).ConfigureAwait(false);
    }
}
