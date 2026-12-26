using System.Globalization;
using WhisparrSync.Tests.TestSupport;

namespace WhisparrSync.Tests;

// A slot nothing registers makes the host render no wrapper element, so an omission here removes
// the surface from the page.
public sealed class ManifestSurfaceTests
{
    private static readonly string[] Slots =
    [
        "studio-detail-actions",
        "studios-list-toolbar-end",
        "studio-card-footer",
        "studios-list-row",
        "videos-list-toolbar-end",
        "video-card-content",
        "videos-list-row",
        "videos-detail-list-toolbar-end",
        "videos-detail-list-row",
        "groupitems-detail-list-toolbar-end",
        "groupitems-detail-list-row",
        "performer-detail-actions",
        "performers-list-toolbar-end",
        "performer-card-footer",
        "performers-list-row",
    ];

    // The whole tuple, so a count route or a glyph added to the registration is reported here.
    private static readonly string[] Tabs =
    [
        "performer|whisparr-missing|Missing|WhisparrMissingTab|150|"
            + "/api/extensions/com.alextomas955.whisparrsync/entity/performer/{entityId}/missing/count"
            + "|no glyph",
        "studio|whisparr-missing|Missing|WhisparrMissingTab|150|"
            + "/api/extensions/com.alextomas955.whisparrsync/entity/studio/{entityId}/missing/count"
            + "|no glyph",
        "video|whisparr-scene|Whisparr|WhisparrSceneTab|150|no count route|no glyph",
    ];

    // The entity type is the spelling the host's selection bar passes: singular for a video
    // selection, plural for a studio or performer one. The wrong number makes the button not
    // appear, with no error anywhere. The job of each says in Cove's job list how it ended, so an alert
    // would say it twice.
    private static readonly string[] Actions =
    [
        "whisparr-monitor-selected-performers|bulk|performers|whisparrMonitorSelected|no endpoint|100|extensions.configure|no alert",
        "whisparr-monitor-selected-studios|bulk|studios|whisparrMonitorSelected|no endpoint|100|extensions.configure|no alert",
        "whisparr-scene-batch|bulk|video|whisparrSceneBatch|no endpoint|100|extensions.configure|no alert",
    ];

    // The host hides a widget from a person missing its permission, and draws one whose presentation
    // it does not declare as unavailable.
    private static readonly string[] Widgets =
    [
        "whisparr-status|Whisparr Sync|WhisparrDashboardWidget|Flow|Flow|videos.read|one per dashboard",
    ];

    // Equality rather than containment, so a second registration is reported as well as an absent
    // one.
    [Fact]
    public void EveryLibrarySurfaceIsRegistered()
    {
        var manifest = WhisparrSyncFixture.Create().GetUIManifest();

        Assert.Equal(Slots.Order(), manifest.Slots.Select(slot => slot.Slot).Order());
        Assert.Equal(Tabs.Order(), TabsOf(manifest).Order());
        Assert.Equal(Actions.Order(), ActionsOf(manifest).Order());
        Assert.Equal(Widgets, WidgetsOf(manifest));
    }

    // A row registered where no badge is counts nothing, and a page of badges with no row leaves
    // every glyph on it unnamed.
    [Fact]
    public void EveryPageWithCardBadgesCarriesTheFullWidthRow()
    {
        var slots = WhisparrSyncFixture.Create().GetUIManifest().Slots.Select(slot => slot.Slot).ToList();
        var pagesWithBadges = slots
            .Where(slot => slot.EndsWith("-card-footer", StringComparison.Ordinal)
                || slot.EndsWith("-card-content", StringComparison.Ordinal))
            .Select(slot => slot.Split('-')[0])
            .Order();
        var pagesWithARow = slots
            .Where(slot => slot.EndsWith("-list-row", StringComparison.Ordinal)
                && !slot.EndsWith("-detail-list-row", StringComparison.Ordinal))
            .Select(slot => slot.Split('-')[0].TrimEnd('s'))
            .Order();

        Assert.Equal(pagesWithBadges, pagesWithARow);
    }

    // The page type leads, because it tells apart a tab registered on one page type from another.
    // The count route and the glyph are carried so their absence is asserted rather than assumed.
    private static IEnumerable<string> TabsOf(global::Cove.Plugins.UIManifest manifest)
        => manifest.Tabs.Select(tab => string.Join(
            '|',
            tab.PageType,
            tab.Key,
            tab.Label,
            tab.ComponentName,
            tab.Order.ToString(CultureInfo.InvariantCulture),
            tab.CountEndpoint ?? "no count route",
            tab.Icon ?? "no glyph"));

    private static IEnumerable<string> ActionsOf(global::Cove.Plugins.UIManifest manifest)
        => manifest.Actions.Select(action => string.Join(
            '|',
            action.Id,
            action.ActionType,
            string.Join(',', action.EntityTypes),
            action.HandlerName ?? "no handler",
            action.ApiEndpoint ?? "no endpoint",
            action.Order.ToString(CultureInfo.InvariantCulture),
            action.RequiredPermission ?? "no permission",
            action.SuppressSuccessAlert ? "no alert" : "an alert"));

    private static IEnumerable<string> WidgetsOf(global::Cove.Plugins.UIManifest manifest)
        => manifest.DashboardWidgets.Select(widget => string.Join(
            '|',
            widget.Id,
            widget.Label,
            widget.ComponentName,
            string.Join(',', widget.SupportedPresentations),
            widget.DefaultPresentation,
            widget.RequiredPermission ?? "no permission",
            widget.AllowMultiple ? "many per dashboard" : "one per dashboard"));
}
