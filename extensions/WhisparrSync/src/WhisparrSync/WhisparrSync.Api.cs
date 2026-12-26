using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Routing;
using WhisparrSync.Adding;
using WhisparrSync.Api;
using WhisparrSync.Jobs;
using WhisparrSync.Missing;
using WhisparrSync.Scene;

namespace WhisparrSync;

public sealed partial class WhisparrSync
{
    // Stated, not inferred: an inferred tag falls back to the entry assembly for a handler that
    // captures nothing, so it would change with the process that emits the wire document.
    private const string WireTag = "WhisparrSync";

    /// <summary>Registers every endpoint, each declaring the gate its own handler re-checks.</summary>
    /// <remarks>
    /// The host enforces and audits each declaration before the handler runs, and each handler checks
    /// the same array again.
    /// </remarks>
    public override void MapEndpoints(IEndpointRouteBuilder endpoints)
    {
        ArgumentNullException.ThrowIfNull(endpoints);

        MapSettingsEndpoints(Slice());
        QualityProfileEndpoints.Map(Slice());
        MapSetupEndpoints(Slice());
        AccessEndpoints.Map(Slice());
        MapHealthEndpoints(Slice());
        MapActivityEndpoints(Slice());
        MapMonitoringEndpoints(Slice());
        MapReflectOwnedEndpoints(Slice());
        MapAddAllMissingEndpoints(Slice());
        MapMonitoringBulkEndpoints(Slice());
        JobStatusEndpoints.Map(Slice());
        MissingEndpoints.Map(Slice());
        MissingBulkEndpoints.Map(Slice());
        MapMissingTrackEndpoints(Slice());
        MissingMonitorAllEndpoints.Map(Slice());
        MissingCardEndpoints.Map(Slice());
        SceneEndpoints.Map(Slice());
        MapSceneLinkEndpoints(Slice());
        SceneBatchEndpoints.Map(Slice());
        MapLibraryStatusEndpoints(Slice());
        MapSyncLibraryEndpoints(Slice());
        MapCallbackEndpoints(Slice());

        // The framework builds the handlers of a group together, at the first request to one of them. A
        // group for each slice keeps that small for a test, which mounts the routes again each time.
        RouteGroupBuilder Slice() => endpoints.MapGroup(Identity.RouteBase).WithTags(WireTag);
    }
}
