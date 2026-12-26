using Cove.Core.Auth;
using Microsoft.AspNetCore.Routing;
using WhisparrSync.Adding;
using WhisparrSync.Connection;

namespace WhisparrSync;

public sealed partial class WhisparrSync
{
    // Both the endpoint reference and the mapped route come from one base so they cannot drift.
    // Instance members because Id comes from extension.json: reading a route before the host applies
    // the manifest throws instead of mounting the endpoints under the wrong id.
    private string RouteBase => "/api/extensions/" + Id;
    private string HostConfigurationRoute => RouteBase + "/host-configuration";
    private string ConnectionTestRoute => RouteBase + "/connection/test";
    private string SettingsRoute => RouteBase + "/settings";
    private string ImportBannerRoute => RouteBase + "/import/banner";
    private string ImportDismissRoute => RouteBase + "/import/banner/dismiss";
    private string ImportRetryRoute => RouteBase + "/import/banner/retry";
    private string FolderMappingsRoute => RouteBase + "/addressing/folder-mappings";
    private string MonitoringReadRoute => RouteBase + "/entity/{kind}/{coveId}/monitoring";

    private string SetupRoute => RouteBase + "/setup";
    private string AccessRoute => RouteBase + "/access";
    private string SetupCheckRoute => RouteBase + "/setup/check";
    private string SetupRenamingRoute => RouteBase + "/setup/renaming";

    private string SetupSettingRoute => RouteBase + "/setup/setting";
    private string SetupReadAgainRoute => RouteBase + "/setup/read-again";
    private string HealthRoute => RouteBase + "/whisparr-health";
    private string ActivityRoute => RouteBase + "/activity";
    private string MonitorRoute => RouteBase + "/entity/{kind}/{coveId}/monitor";
    private string UnmonitorRoute => RouteBase + "/entity/{kind}/{coveId}/unmonitor";
    private string MonitorScopeRoute => RouteBase + "/entity/{kind}/{coveId}/scope";
    private string ReflectOwnedRoute => RouteBase + "/entity/{kind}/{coveId}/reflect-owned";
    private string AddAllMissingRoute => RouteBase + "/entity/{kind}/{coveId}/add-all-missing";
    private string SearchAllMonitoredRoute =>
        RouteBase + "/entity/{kind}/{coveId}/search-all-monitored";
    private string MissingPageRoute => RouteBase + "/entity/{kind}/{coveId}/missing";
    private string MissingCountRoute => RouteBase + "/entity/{kind}/{coveId}/missing/count";
    private string MissingEntryOfferRoute => RouteBase + "/entity/{kind}/{coveId}/missing/entry";
    private string MissingTrackRoute => RouteBase + "/entity/{kind}/{coveId}/missing/track";
    private string MissingBulkMonitorRoute =>
        RouteBase + "/entity/{kind}/{coveId}/missing/bulk-monitor";
    private string MissingMonitorAllRoute =>
        RouteBase + "/entity/{kind}/{coveId}/missing/monitor-all";
    private string MissingUnmonitorAllRoute =>
        RouteBase + "/entity/{kind}/{coveId}/missing/unmonitor-all";
    private string MissingSceneMonitorRoute =>
        RouteBase + "/entity/{kind}/{coveId}/missing/{providerSceneId}/monitor";
    private string MissingSceneUnmonitorRoute =>
        RouteBase + "/entity/{kind}/{coveId}/missing/{providerSceneId}/unmonitor";
    private string MissingSceneSearchRoute =>
        RouteBase + "/entity/{kind}/{coveId}/missing/{providerSceneId}/search";
    private string SceneDetailRoute => RouteBase + "/scene/{coveId}";
    private string SceneAddRoute => RouteBase + "/scene/{coveId}/add";
    private string SceneMonitorRoute => RouteBase + "/scene/{coveId}/monitor";
    private string SceneUnmonitorRoute => RouteBase + "/scene/{coveId}/unmonitor";
    private string SceneExcludeRoute => RouteBase + "/scene/{coveId}/exclude";
    private string SceneRemoveExclusionRoute => RouteBase + "/scene/{coveId}/remove-exclusion";
    private string SceneSearchRoute => RouteBase + "/scene/{coveId}/search";
    private string SceneLinkFileRoute => RouteBase + "/scene/{coveId}/link-file";
    private string SceneBatchRoute => RouteBase + "/scenes/batch";
    private string LibraryStatusRoute => RouteBase + "/library/{kind}/status";
    private string BulkMonitorRoute => RouteBase + "/entities/bulk-monitor";
    private string SyncPreviewRoute => RouteBase + "/sync/preview";
    private string SyncRunRoute => RouteBase + "/sync/run";
    private string JobStatusRoute => RouteBase + "/job-status/{jobId}";

    // Derived from the same builder the registered address is, so the route Whisparr is told to call
    // and the route this extension mounts cannot drift apart.
    private string CallbackRoute => CallbackAddress.RouteFor(Id);
    private string CallbackRegisterRoute => CallbackRoute + "/register";
    private string CallbackStatusRoute => CallbackRoute + "/status";

    /// <summary>Registers every endpoint, each declaring the gate its own handler re-checks.</summary>
    /// <remarks>
    /// The host enforces and audits each declaration before the handler runs, and each handler checks
    /// the same array again.
    /// </remarks>
    public override void MapEndpoints(IEndpointRouteBuilder endpoints)
    {
        ArgumentNullException.ThrowIfNull(endpoints);

        MapSettingsEndpoints(endpoints);
        QualityProfileEndpoints.Map(endpoints, RouteBase);
        MapSetupEndpoints(endpoints);
        MapAccessEndpoints(endpoints);
        MapHealthEndpoints(endpoints);
        MapActivityEndpoints(endpoints);
        MapMonitoringEndpoints(endpoints);
        MapReflectOwnedEndpoints(endpoints);
        MapAddAllMissingEndpoints(endpoints);
        MapMonitoringBulkEndpoints(endpoints);
        MapJobStatusEndpoints(endpoints);
        MapMissingEndpoints(endpoints);
        MapMissingBulkEndpoints(endpoints);
        MapMissingTrackEndpoints(endpoints);
        MapMissingMonitorAllEndpoints(endpoints);
        MapMissingCardEndpoints(endpoints);
        MapSceneEndpoints(endpoints);
        MapSceneLinkEndpoints(endpoints);
        MapSceneBatchEndpoints(endpoints);
        MapLibraryStatusEndpoints(endpoints);
        MapSyncLibraryEndpoints(endpoints);
        MapCallbackEndpoints(endpoints);
    }

    // Stated, not inferred: an inferred tag falls back to the entry assembly for a handler that
    // captures nothing, so it would change with the process that emits the wire document.
    internal const string WireTag = "WhisparrSync";

    // One array per tier, read by both the route declaration and the handler check: an endpoint
    // advertising one gate and enforcing another passes every test that drives the handler.
    //
    // Read tier where a route only reports what the library, the instance or the source already
    // holds. Configure tier where it aims the stored credential outward, writes settings, or spends
    // the reader's traffic and disk; no default Viewer or Member role holds it, which keeps the
    // connection test away from a caller who could aim it at an internal address. Whether a route
    // reaches one entity or a set does not lower the tier.
    private static readonly string[] ReadPermissions = [Permissions.VideosRead];

    internal static readonly string[] ConfigurePermissions = [Permissions.ExtensionsConfigure];

    private static bool HasReadPermission(ICurrentPrincipalAccessor principal)
        => principal.Current is { } current && Array.Exists(ReadPermissions, current.Has);

    internal static bool HasConfigurePermission(ICurrentPrincipalAccessor principal)
        => principal.Current is { } current && Array.Exists(ConfigurePermissions, current.Has);
}
