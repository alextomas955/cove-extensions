using Cove.Plugins;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;
using WhisparrSync.Connection;
using WhisparrSync.Identity;
using WhisparrSync.Missing;
using WhisparrSync.Options;
using WhisparrSync.Providers;
using WhisparrSync.Setup;
using WhisparrSync.Whisparr;
using CoreJobProgress = Cove.Core.Interfaces.IJobProgress;

namespace WhisparrSync;

public sealed partial class WhisparrSync
{
    // Cancellation is rethrown after the summary is written, so the host classifies the run as
    // cancelled while the reader is still told what it managed to mark. A run that marked no
    // scene because it failed, or one whose list of scenes could not be read, throws for the same reason, behind
    // the cancellation so a stop stays a stop.
    private async Task RunMissingMonitorAllAsync(
        MissingMonitorAllBatch batch,
        IExtensionServiceScopeFactory scopes,
        CoreJobProgress progress,
        CancellationToken ct)
    {
        var (refused, checkedAddress) = await RecheckSetupAsync(scopes, ct).ConfigureAwait(false);
        if (refused is not null)
        {
            throw NothingDone(SetupGate.NothingChangedSentence + " " + refused, progress);
        }

        var run = await MarkListedScenesAsync(batch, checkedAddress, scopes, progress, ct).ConfigureAwait(false);

        var summary = MissingBulkJob.SummaryOf(run, batch.Verb);
        progress.SetSummary(summary);
        ct.ThrowIfCancellationRequested();

        if (run.Outcome == MissingBulkRunOutcome.StoppedAnswering)
        {
            throw new WhisparrStoppedAnsweringException();
        }

        if (run.Outcome is MissingBulkRunOutcome.EverySceneFailed
            or MissingBulkRunOutcome.NotStarted
            or MissingBulkRunOutcome.ScenesNotRead)
        {
            throw new InvalidOperationException(summary);
        }
    }

    // Reached by the Monitor all and Unmonitor all runs, and by monitoring an entity the instance
    // already held, whose listed scenes the entity's own flag does not reach. progress is null for the
    // second, whose run reports units of its own.
    private async Task<MissingBulkRun> MarkListedScenesAsync(
        MissingMonitorAllBatch batch,
        string? checkedAddress,
        IExtensionServiceScopeFactory scopes,
        CoreJobProgress? progress,
        CancellationToken ct)
    {
        try
        {
            return await MissingMonitorAllJob
                .RunAsync(batch, scopes, AimAsync, ReadScenesAsync, progress, ct)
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
        Task<SceneMarking> AimAsync(IServiceProvider services, CancellationToken runCt)
            => ComposeSceneMarkAsync(
                batch.Kind, batch.CoveId, batch.Verb, checkedAddress, services, runCt);

        Task<IReadOnlyList<string>?> ReadScenesAsync(
            IServiceProvider services, MissingMonitorAllBatch reading, CancellationToken runCt)
            => ReadMonitorAllScenesAsync(services, reading, checkedAddress, _log, runCt);
    }

    // Null where the set could not be derived. It uses the same request shape as the grid's read,
    // so the run marks what the reader was looking at. No ordering is asked for: an ordering decides
    // which page a scene lands on and not whether it is in the set.
    private static async Task<IReadOnlyList<string>?> ReadMonitorAllScenesAsync(
        IServiceProvider services,
        MissingMonitorAllBatch batch,
        string? checkedAddress,
        ILogger log,
        CancellationToken ct)
    {
        var (context, _) = await ResolveMissingContextAsync(
                WhisparrAccess.ForRun(services, checkedAddress),
                services.GetRequiredService<ProviderEndpointPort>(),
                ct)
            .ConfigureAwait(false);
        if (context is null)
        {
            return null;
        }

        // The planner takes the endpoint owned scenes are matched under from the provider, and reads
        // nothing from the provider itself for an entity carrying its own identifier. A library with
        // no metadata server set up therefore marks the same scenes as one with it.
        if (context.Provider is null)
        {
            context = context with
            {
                Provider = new ResolvedProvider(
                    await IdentityEndpoint.NamespacedAsync(
                            services.GetRequiredService<OptionsStore>(), context.Source, ct)
                        .ConfigureAwait(false),
                    ApiKey: string.Empty,
                    MaxRequestsPerMinute: 0),
            };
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
