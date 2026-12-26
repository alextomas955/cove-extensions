using Microsoft.Extensions.Logging;
using WhisparrSync.Api;
using WhisparrSync.Contracts;
using WhisparrSync.Diagnostics;
using WhisparrSync.Identity;
using WhisparrSync.Providers;
using WhisparrSync.Whisparr;
using CoreJobProgress = Cove.Core.Interfaces.IJobProgress;

namespace WhisparrSync.Missing;

/// <summary>Marks the scenes Whisparr lists for one studio or performer.</summary>
internal sealed class ListedSceneMarker(
    SceneMarker marker,
    WhisparrTargets targets,
    ProviderEndpointPort endpoints,
    MissingPagePlanner planner,
    InstanceCatalogueCache cache,
    ILogger<ListedSceneMarker> log)
{
    // Reached by the Monitor all and Unmonitor all runs, and by monitoring an entity the instance
    // already held, whose listed scenes the entity's own flag does not reach. progress is null for the
    // second, whose run reports units of its own.
    internal async Task<MissingBulkRun> RunAsync(
        MissingMonitorAllBatch batch,
        string? checkedAddress,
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
            cache.Forget();
        }

        // The scenes come from the entity's own catalogue on the instance, so this run's are
        // normally ones it already holds a row for and marking one is a flip of that row.
        async Task<SceneMarking> AimAsync(CancellationToken runCt)
            => await targets.ResolveForRunAsync(checkedAddress, runCt).ConfigureAwait(false) is { } target
                ? await marker.ComposeAsync(batch.Kind, batch.CoveId, batch.Verb, target, runCt)
                    .ConfigureAwait(false)
                : SceneMarking.NotStarted(MonitorRefusalKind.NotConfigured);

        Task<IReadOnlyList<string>?> ReadScenesAsync(CancellationToken runCt)
            => ReadListedAsync(batch, checkedAddress, runCt);
    }

    // Null where the set could not be derived. It uses the same request shape as the grid's read,
    // so the run marks what the reader was looking at. No ordering is asked for: an ordering decides
    // which page a scene lands on and not whether it is in the set.
    private async Task<IReadOnlyList<string>?> ReadListedAsync(
        MissingMonitorAllBatch batch,
        string? checkedAddress,
        CancellationToken ct)
    {
        var (context, _) = MissingPageContext.Of(
            await targets.ResolveForRunAsync(checkedAddress, ct).ConfigureAwait(false), endpoints);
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
            return await planner.NarrowedSceneIdsAsync(request, context, ct).ConfigureAwait(false);
        }
        catch (Exception failure) when (OutboundFailure.Contained(failure, ct))
        {
            WhisparrSyncLog.CatalogueReadContained(log, WhisparrSyncLog.Classify(failure));
            return null;
        }
    }
}
