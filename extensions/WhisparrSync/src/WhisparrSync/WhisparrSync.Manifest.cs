using Cove.Core.Auth;
using Cove.Plugins;
using WhisparrSync.Api;
using WhisparrSync.Missing;

namespace WhisparrSync;

public sealed partial class WhisparrSync
{
    private const string SettingsTabKey = "whisparr-sync";

    private const string MissingTabKey = "whisparr-missing";

    private const string MissingTabLabel = "Missing";

    private const int MissingTabOrder = 150;

    // Derived from the mapped route, so the two cannot differ. Cove fills in only {entityId}, and
    // the mapped route names it {coveId}.
    private string MissingCountEndpointFor(string kind)
        => (Identity.RouteBase + MissingEndpoints.CountRoute)
            .Replace("{kind}", kind, StringComparison.Ordinal)
            .Replace("{coveId}", "{entityId}", StringComparison.Ordinal);

    private const string SceneTabKey = "whisparr-scene";

    private const string SceneTabComponentName = "WhisparrSceneTab";

    private const string SceneTabLabel = "Whisparr";

    private const int SceneTabOrder = 150;

    private const string LibraryToggleComponentName = "WhisparrLibraryToggle";

    private const string BulkActionLabel = "Whisparr";

    private const string BulkHandlerName = "whisparrMonitorSelected";

    private const string SceneBatchActionId = "whisparr-scene-batch";

    private const string SceneBatchHandlerName = "whisparrSceneBatch";

    /// <summary>
    /// Every <c>componentName</c> and <c>handlerName</c> must equal the key in the bundle's
    /// <c>defineExtension</c> map exactly. Where they differ, Cove renders or dispatches nothing,
    /// with no error.
    /// </summary>
    /// <remarks>
    /// The studio and performer controls are action-row slots, because Cove answers its
    /// entity-action contribution point only for a video or an image.
    /// <para>
    /// A bulk action is registered once per entity kind, because Cove allows one required
    /// permission per action. Each declares a handler and no api endpoint, because the handler asks
    /// for a verb and a scope before anything is sent.
    /// </para>
    /// <para>
    /// No contribution but the settings tab names an icon, so Cove draws the <c>default</c> icon of
    /// <c>extension.json</c> on each. A Cove that does not read that field draws its own fallback.
    /// </para>
    /// </remarks>
    public override UIManifest GetUIManifest()
    {
        return ManifestBuilder()
            .AddSettingsTab(
                key: SettingsTabKey,
                label: "Whisparr Sync",
                description: "Connects Cove to a Whisparr v5 instance.",
                order: 100,
                icon: "extension:settings",
                layout: SettingsTabLayout.Page)
            .AddSettingsSection(
                targetTab: SettingsTabKey,
                label: "Whisparr Sync",
                componentName: "WhisparrSyncPage")
            .AddSlot("studio-detail-actions", componentName: "WhisparrStudioActions", order: 100)

            .AddSlot("studios-list-toolbar-end", componentName: LibraryToggleComponentName, order: 100)
            .AddSlot("studio-card-footer", componentName: "WhisparrStudioCardBadge", order: 100)
            .AddSlot("studios-list-row", componentName: "WhisparrStudioLibraryRow", order: 100)

            // One component for each page type, because Cove passes a tab component only the entity
            // id and a navigate callback, and nothing that names the kind. For the same reason each
            // countEndpoint carries its own kind.
            .AddTab(
                pageType: "studio",
                key: MissingTabKey,
                label: MissingTabLabel,
                componentName: "WhisparrStudioMissingTab",
                order: MissingTabOrder,
                countEndpoint: MissingCountEndpointFor("studio"))
            .AddAction(
                id: "whisparr-monitor-selected-studios",
                label: BulkActionLabel,
                actionType: "bulk",
                entityTypes: [SelectionInput.StudiosType],
                icon: null,
                apiEndpoint: null,
                handlerName: BulkHandlerName,
                order: 100,
                requiredPermission: Permissions.ExtensionsConfigure,
                // The work reports into Cove's job drawer, so its queued-success alert would say it
                // twice.
                suppressSuccessAlert: true)

            .AddSlot("videos-list-toolbar-end", componentName: LibraryToggleComponentName, order: 100)
            .AddSlot("video-card-content", componentName: "WhisparrVideoCardBadge", order: 100)
            .AddSlot("videos-list-row", componentName: "WhisparrVideoLibraryRow", order: 100)

            // The scene lists inside studio, performer, tag, gallery and group pages.
            .AddSlot("videos-detail-list-toolbar-end", componentName: LibraryToggleComponentName, order: 100)
            .AddSlot("videos-detail-list-row", componentName: "WhisparrVideoLibraryRow", order: 100)
            .AddSlot("groupitems-detail-list-toolbar-end", componentName: LibraryToggleComponentName, order: 100)
            .AddSlot("groupitems-detail-list-row", componentName: "WhisparrVideoLibraryRow", order: 100)
            .AddSlot("performer-detail-actions", componentName: "WhisparrPerformerActions", order: 100)
            .AddTab(
                pageType: "performer",
                key: MissingTabKey,
                label: MissingTabLabel,
                componentName: "WhisparrPerformerMissingTab",
                order: MissingTabOrder,
                countEndpoint: MissingCountEndpointFor("performer"))
            .AddSlot(
                "performers-list-toolbar-end", componentName: LibraryToggleComponentName, order: 100)
            .AddSlot(
                "performer-card-footer", componentName: "WhisparrPerformerCardBadge", order: 100)
            .AddSlot(
                "performers-list-row", componentName: "WhisparrPerformerLibraryRow", order: 100)

            // No countEndpoint, because the video detail page fetches no count for a contributed
            // tab.
            .AddTab(
                pageType: "video",
                key: SceneTabKey,
                label: SceneTabLabel,
                componentName: SceneTabComponentName,
                order: SceneTabOrder)

            .AddAction(
                id: "whisparr-monitor-selected-performers",
                label: BulkActionLabel,
                actionType: "bulk",
                entityTypes: [SelectionInput.PerformersType],
                icon: null,
                apiEndpoint: null,
                handlerName: BulkHandlerName,
                order: 100,
                requiredPermission: Permissions.ExtensionsConfigure,
                suppressSuccessAlert: true)

            .AddAction(
                id: SceneBatchActionId,
                label: BulkActionLabel,
                actionType: "bulk",
                entityTypes: [SelectionInput.VideosType],
                icon: null,
                apiEndpoint: null,
                handlerName: SceneBatchHandlerName,
                order: 100,
                requiredPermission: Permissions.ExtensionsConfigure,
                suppressSuccessAlert: true)

            // The permission of the two routes it reads, so an account that would see only refusals
            // is not offered it.
            .AddDashboardWidget(
                new UIDashboardWidgetContribution(
                    Id: "whisparr-status",
                    Label: "Whisparr Sync",
                    ExtensionId: Id,
                    ComponentName: "WhisparrDashboardWidget",
                    Description: "Whisparr's queue, the last import, and whether the setup is finished.",
                    AllowMultiple: false)
                {
                    RequiredPermission = Permissions.VideosRead,
                })
            .WithJsBundle("index.mjs")
            .Build();
    }
}
