using Cove.Core.Auth;
using Cove.Plugins;

namespace WhisparrSync;

public sealed partial class WhisparrSync
{
    private const string SettingsTabKey = "whisparr-sync";

    private const string MissingTabKey = "whisparr-missing";

    private const string MissingTabComponentName = "WhisparrMissingTab";

    private const string MissingTabLabel = "Missing";

    private const int MissingTabOrder = 150;

    private const string MissingTabIcon = "list-x";

    // Derived from the mapped route, so the endpoint the host calls and the endpoint this extension
    // mounts cannot drift apart. The host fills in only {entityId}; the mapped route names it
    // {coveId} for the binding every entity route shares.
    private string MissingCountEndpointFor(string kind)
        => MissingCountRoute
            .Replace("{kind}", kind, StringComparison.Ordinal)
            .Replace("{coveId}", "{entityId}", StringComparison.Ordinal);

    private const string SceneTabKey = "whisparr-scene";

    private const string SceneTabComponentName = "WhisparrSceneTab";

    private const string SceneTabLabel = "Whisparr";

    private const int SceneTabOrder = 150;

    private const string LibraryToggleComponentName = "WhisparrLibraryToggle";

    private const string BulkActionLabel = "Whisparr";

    private const string BulkHandlerName = "whisparrMonitorSelected";

    // The spelling the host's selection bar passes. The bar normalizes only the two media plurals,
    // so a studio or performer selection arrives as the raw plural, and the host matches an action's
    // declared types by exact string membership: a singular spelling makes the button not appear,
    // with no error anywhere.
    private const string StudiosSelectionType = "studios";

    private const string PerformersSelectionType = "performers";

    // Singular, unlike the studio and performer spellings: the bar's normalizer maps the videos
    // plural to the singular. The plural here would make the button not appear, with no error.
    private const string VideosSelectionType = "video";

    private const string SceneBatchActionId = "whisparr-scene-batch";

    private const string SceneBatchHandlerName = "whisparrSceneBatch";

    /// <summary>
    /// The surfaces the host mounts: a settings tab, a control in the studio and performer action
    /// rows, a catalogue tab per entity page type, a scene tab on the video detail page, one
    /// bulk action per selection bar, and a dashboard widget.
    /// </summary>
    /// <remarks>
    /// Every <c>componentName</c> and <c>handlerName</c> must be byte-identical to the key in the
    /// bundle's <c>defineExtension</c> map: the host resolves one to the other by exact string and
    /// renders or dispatches nothing, with no error, when they differ.
    /// <para>
    /// The action-row slot is the only position an extension can reach on either page. The host's
    /// own entity-action contribution point answers with an empty list for anything but a video or an
    /// image, so a control registered there would never render at all.
    /// </para>
    /// <para>
    /// A bulk action is registered once per entity kind rather than once carrying both types: the
    /// host allows a single required permission per action and filters visibility by both the entity
    /// type in context and that permission. Each declares a handler and no api endpoint, because the
    /// handler asks for a verb and a scope before anything is sent.
    /// </para>
    /// </remarks>
    public override UIManifest GetUIManifest()
    {
        var manifest = ManifestBuilder()
            .AddSettingsTab(
                key: SettingsTabKey,
                label: "Whisparr Sync",
                description: "Connects Cove to a Whisparr v5 instance.",
                order: 100,
                layout: SettingsTabLayout.Page)
            .AddSettingsSection(
                targetTab: SettingsTabKey,
                label: "Whisparr Sync",
                componentName: "WhisparrSyncPage")
            .AddSlot("studio-detail-actions", componentName: "WhisparrStudioActions", order: 100)

            .AddSlot("studios-list-toolbar-end", componentName: LibraryToggleComponentName, order: 100)
            .AddSlot("studio-card-footer", componentName: "WhisparrStudioCardBadge", order: 100)
            .AddSlot("studios-list-row", componentName: "WhisparrStudioLibraryRow", order: 100)

            // One component, registered once per page type. The host passes a tab component only the
            // entity id and a navigate callback, so the component reads its own kind from its route.
            //
            // A tag names no entity either metadata source publishes a catalogue for, so the tab
            // had nothing to list under one and is registered on no tag page.
            //
            // Each countEndpoint bakes its own kind: the host substitutes the literal {entityId} and
            // nothing else, so the kind cannot travel as a second placeholder.
            .AddTab(
                pageType: "studio",
                key: MissingTabKey,
                label: MissingTabLabel,
                componentName: MissingTabComponentName,
                order: MissingTabOrder,
                countEndpoint: MissingCountEndpointFor("studio"),
                icon: MissingTabIcon)
            // No bulk action names an icon: the host draws its own glyph on these buttons whatever an
            // action declares.
            .AddAction(
                id: "whisparr-monitor-selected-studios",
                label: BulkActionLabel,
                actionType: "bulk",
                entityTypes: [StudiosSelectionType],
                icon: null,
                apiEndpoint: null,
                handlerName: BulkHandlerName,
                order: 100,
                requiredPermission: Permissions.ExtensionsConfigure,
                // The work reports into the host's own job drawer, so its queued-success alert would
                // say the same thing twice.
                suppressSuccessAlert: true)
            .WithJsBundle("index.mjs");

        // The scene tab carries no countEndpoint, because the video detail page fetches no count for a
        // contributed tab.
        manifest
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
                    componentName: MissingTabComponentName,
                    order: MissingTabOrder,
                    countEndpoint: MissingCountEndpointFor("performer"),
                    icon: MissingTabIcon)
                .AddSlot(
                    "performers-list-toolbar-end", componentName: LibraryToggleComponentName, order: 100)
                .AddSlot(
                    "performer-card-footer", componentName: "WhisparrPerformerCardBadge", order: 100)
                .AddSlot(
                    "performers-list-row", componentName: "WhisparrPerformerLibraryRow", order: 100)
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
                    entityTypes: [PerformersSelectionType],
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
                    entityTypes: [VideosSelectionType],
                    icon: null,
                    apiEndpoint: null,
                    handlerName: SceneBatchHandlerName,
                    order: 100,
                    requiredPermission: Permissions.ExtensionsConfigure,
                    suppressSuccessAlert: true)

                // Gated on the tier of the two routes it reads, so a person who would see only
                // refusals is not offered it.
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
                    });

        return manifest.Build();
    }
}
