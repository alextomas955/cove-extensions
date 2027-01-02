using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Routing;
using WhisparrSync.Adding;
using WhisparrSync.Addressing;
using WhisparrSync.Api;
using WhisparrSync.Callback;
using WhisparrSync.Connection;
using WhisparrSync.Import;
using WhisparrSync.Library;
using WhisparrSync.Linking;
using WhisparrSync.Missing;
using WhisparrSync.Monitoring;
using WhisparrSync.Pausing;
using WhisparrSync.Scene;
using WhisparrSync.Setup;
using WhisparrSync.StuckDownloads;
using WhisparrSync.Syncing;
using WhisparrSync.Waiting;

namespace WhisparrSync;

public sealed partial class WhisparrSync
{
    // Stated, because an inferred tag falls back to the entry assembly for a handler that captures
    // nothing, and would change with the process that emits the wire document.
    private const string WireTag = "WhisparrSync";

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
        PauseEndpoints.Map(Slice());
        StuckDownloadEndpoints.Map(Slice());
        WaitingCountEndpoints.Map(Slice());
        MonitoringEndpoints.Map(Slice());
        EntityQualityProfileEndpoints.Map(Slice());
        EntitySearchNameEndpoints.Map(Slice());
        SceneCountEndpoints.Map(Slice());
        SyncScenesEndpoints.Map(Slice());
        MonitoringBulkEndpoints.Map(Slice());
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

        // The framework builds the handlers of a group together, at the first request to one of
        // them. A group for each slice keeps that small for a test, which mounts the routes again
        // each time.
        RouteGroupBuilder Slice() => endpoints.MapGroup(Identity.RouteBase).WithTags(WireTag);
    }
}
