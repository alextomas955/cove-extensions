using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;
using WhisparrSync.Api;
using WhisparrSync.Diagnostics;
using WhisparrSync.Identity;
using WhisparrSync.Jobs;
using WhisparrSync.Missing;
using WhisparrSync.Providers;
using WhisparrSync.Setup;
using WhisparrSync.Whisparr;
using CoreJobProgress = Cove.Core.Interfaces.IJobProgress;

namespace WhisparrSync;

public sealed partial class WhisparrSync
{
    private sealed class MissingListJob(
        WhisparrSync owner, IServiceProvider services, SetupRecheck setup)
    {
        internal async Task RunAsync(
            MissingMonitorAllBatch batch, CoreJobProgress progress, CancellationToken ct)
        {
            var (refused, checkedAddress) = await setup.ReadAsync(ct).ConfigureAwait(false);
            if (refused is not null)
            {
                throw RunReport.NothingDone(SetupGate.NothingChangedSentence + " " + refused, progress);
            }

            var run = await owner.MarkListedScenesAsync(batch, checkedAddress, services, progress, ct)
                .ConfigureAwait(false);

            new RunReport(MissingBulkJob.SummaryOf(run, batch.Verb), run.Ending)
            {
                NothingWorked = run.NothingWorked,
            }.End(progress, ct);
        }
    }

    // Reached by the Monitor all and Unmonitor all runs, and by monitoring an entity the instance
    // already held, whose listed scenes the entity's own flag does not reach. progress is null for the
    // second, whose run reports units of its own.
    private async Task<MissingBulkRun> MarkListedScenesAsync(
        MissingMonitorAllBatch batch,
        string? checkedAddress,
        IServiceProvider services,
        CoreJobProgress? progress,
        CancellationToken ct)
    {
        try
        {
            return await MissingBulkJob
                .RunAsync(AimAsync, ReadScenesAsync, progress, ct)
                .ConfigureAwait(false);
        }
        finally
        {
            // The run wrote to the instance, so what the catalogue held describes a state that has
            // moved. Left held, the page read after this run draws the flags from before it. A run
            // that threw may have written first.
            services.GetRequiredService<InstanceCatalogueCache>().Forget();
        }

        // The scenes come from the entity's own catalogue on the instance, so this run's are
        // normally ones it already holds a row for and marking one is a flip of that row.
        Task<SceneMarking> AimAsync(CancellationToken runCt)
            => ComposeSceneMarkAsync(
                batch.Kind, batch.CoveId, batch.Verb, checkedAddress, services, runCt);

        Task<IReadOnlyList<string>?> ReadScenesAsync(CancellationToken runCt)
            => ReadMonitorAllScenesAsync(services, batch, checkedAddress, _log, runCt);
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
        var (context, _) = MissingContextOf(
            await services.GetRequiredService<WhisparrTargets>()
                .ResolveForRunAsync(checkedAddress, ct)
                .ConfigureAwait(false),
            services.GetRequiredService<ProviderEndpointPort>());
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
                    IdentityEndpoint.StandardFor(context.Source),
                    ApiKey: string.Empty,
                    MaxRequestsPerMinute: 0),
            };
        }

        var request = new MissingPageRequest(
            batch.Kind,
            batch.CoveId,
            Page: 1,
            RouteInput.MissingPerPage,
            Sort: null,
            batch.TitleSearch,
            MissingFilterForm.Read(batch.Filters),
            MenusAlreadyHeld: true);

        try
        {
            return await services
                .GetRequiredService<MissingPagePlanner>()
                .NarrowedSceneIdsAsync(request, context, ct)
                .ConfigureAwait(false);
        }
        catch (Exception failure) when (OutboundFailure.Contained(failure, ct))
        {
            WhisparrSyncLog.CatalogueReadContained(log, WhisparrSyncLog.Classify(failure));
            return null;
        }
    }
}
