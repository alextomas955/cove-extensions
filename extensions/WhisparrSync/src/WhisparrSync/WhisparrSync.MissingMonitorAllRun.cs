using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;
using WhisparrSync.Connection;
using WhisparrSync.Missing;
using WhisparrSync.Monitoring;
using WhisparrSync.Providers;
using WhisparrSync.Whisparr;
using CoreJobProgress = Cove.Core.Interfaces.IJobProgress;

namespace WhisparrSync;

public sealed partial class WhisparrSync
{
    // Cancellation is rethrown after the summary is written, so the host classifies the run as
    // cancelled while the reader is still told what it managed to mark. A run the instance refused
    // outright, or one whose list of scenes could not be read, throws for the same reason, behind
    // the cancellation so a stop stays a stop.
    private async Task RunMissingMonitorAllAsync(
        MissingMonitorAllBatch batch,
        IServiceScopeFactory scopes,
        CoreJobProgress progress,
        CancellationToken ct)
    {
        var run = await MarkListedScenesAsync(batch, checkedAddress: null, scopes, ct).ConfigureAwait(false);

        var summary = MissingBulkJob.SummaryOf(run, batch.Verb);
        progress.SetSummary(summary);
        ct.ThrowIfCancellationRequested();

        if (run.Outcome == MissingBulkRunOutcome.StoppedAnswering)
        {
            throw new WhisparrStoppedAnsweringException();
        }

        if (run.Outcome is MissingBulkRunOutcome.EverythingRefused
            or MissingBulkRunOutcome.ScenesNotRead)
        {
            throw new InvalidOperationException(summary);
        }
    }

    // Reached by the Monitor all and Unmonitor all runs, and by monitoring an entity the instance
    // already held, whose listed scenes the entity's own flag does not reach.
    private async Task<MissingBulkRun> MarkListedScenesAsync(
        MissingMonitorAllBatch batch,
        string? checkedAddress,
        IServiceScopeFactory scopes,
        CancellationToken ct)
    {
        try
        {
            return await MissingMonitorAllJob
                .RunAsync(batch, scopes, AimAsync, ReadScenesAsync, ct)
                .ConfigureAwait(false);
        }
        finally
        {
            // The run wrote to the instance, so what the catalogue held describes a state that has
            // moved. Left held, the page read after this run draws the flags from before it. A run
            // that threw may have written first.
            ForgetHeldCatalogue(scopes);
        }

        // The scenes come from the entity's own catalogue on the instance, so this run's are
        // normally ones it already holds a row for and marking one is a flip of that row.
        Task<Func<string, CancellationToken, Task<SceneRegistration>>?> AimAsync(
            IServiceProvider services, CancellationToken runCt)
            => ComposeSceneMarkAsync(
                batch.Kind, batch.CoveId, batch.Verb, checkedAddress, services, runCt);

        Task<IReadOnlyList<string>?> ReadScenesAsync(
            IServiceProvider services, MissingMonitorAllBatch reading, CancellationToken runCt)
            => ReadMonitorAllScenesAsync(services, reading, _log, runCt);
    }

    // Null where the set could not be derived. It uses the same request shape as the grid's read,
    // so the run marks what the reader was looking at. No ordering is asked for: an ordering decides
    // which page a scene lands on and not whether it is in the set.
    private static async Task<IReadOnlyList<string>?> ReadMonitorAllScenesAsync(
        IServiceProvider services,
        MissingMonitorAllBatch batch,
        ILogger log,
        CancellationToken ct)
    {
        var (context, _) = await ResolveMissingContextAsync(
                WhisparrAccess.ForRun(services),
                services.GetRequiredService<ProviderEndpointPort>(),
                ct)
            .ConfigureAwait(false);
        if (context is null)
        {
            return null;
        }

        var request = new MissingPageRequest(
            batch.Kind,
            batch.CoveId,
            Page: 1,
            MissingPerPage,
            Sort: null,
            batch.TitleSearch,
            MissingFilterForm.Read(batch.Filters),
            MenusAlreadyHeld: true);

        try
        {
            return await services
                .GetRequiredService<MissingPagePlanner>()
                .NarrowedSceneIdsAsync(request, context, log, ct)
                .ConfigureAwait(false);
        }
        catch (Exception failure) when (OutboundFailure.Contained(failure, ct))
        {
            WhisparrSyncLog.CatalogueReadContained(log, WhisparrSyncLog.Classify(failure));
            return null;
        }
    }
}
