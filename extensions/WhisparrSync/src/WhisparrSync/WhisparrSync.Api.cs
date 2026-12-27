using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Routing;
using WhisparrSync.Adding;
using WhisparrSync.Addressing;
using WhisparrSync.Api;
using WhisparrSync.Callback;
using WhisparrSync.Connection;
using WhisparrSync.Import;
using WhisparrSync.Jobs;
using WhisparrSync.Library;
using WhisparrSync.Linking;
using WhisparrSync.Missing;
using WhisparrSync.Monitoring;
using WhisparrSync.Scene;
using WhisparrSync.Setup;
using WhisparrSync.Syncing;
using WhisparrSync.Whisparr;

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

        SettingsEndpoints.Map(Slice());
        ImportBannerEndpoints.Map(Slice());
        FolderMappingEndpoints.Map(Slice());
        QualityProfileEndpoints.Map(Slice());
        SetupEndpoints.Map(Slice());
        AccessEndpoints.Map(Slice());
        HealthEndpoints.Map(Slice());
        ActivityEndpoints.Map(Slice());
        MonitoringEndpoints.Map(Slice());
        EntityLinkEndpoints.Map(Slice());
        AddMyScenesEndpoints.Map(Slice());
        MonitoringBulkEndpoints.Map(Slice());
        JobStatusEndpoints.Map(Slice());
        MissingEndpoints.Map(Slice());
        MissingBulkEndpoints.MapSelection(Slice());
        MissingTrackEndpoints.Map(Slice());
        MissingBulkEndpoints.MapLists(Slice());
        MissingCardEndpoints.Map(Slice());
        SceneEndpoints.Map(Slice());
        SceneLinkEndpoints.Map(Slice());
        SceneBatchEndpoints.Map(Slice());
        LibraryStatusEndpoints.Map(Slice());
        SyncLibraryEndpoints.Map(Slice());
        ImportCallbackEndpoints.Map(Slice());
        CallbackEndpoints.Map(Slice());

        // The framework builds the handlers of a group together, at the first request to one of them. A
        // group for each slice keeps that small for a test, which mounts the routes again each time.
        RouteGroupBuilder Slice() => endpoints.MapGroup(Identity.RouteBase).WithTags(WireTag);
    }
}
