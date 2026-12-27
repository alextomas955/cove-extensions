using Cove.Core.Auth;
using Cove.Plugins;
using Renamer.Tests.TestSupport;

namespace Renamer.Tests;

public sealed class UIManifestTests
{
    private static UIManifest Manifest() => RenamerFixture.Create().GetUIManifest();

    [Fact]
    public void GetUIManifest_ContributesPerKindBulkActions_EachWithItsMatchingPermission()
    {
        var manifest = Manifest();

        // Once for each kind, because an action in Cove has only one required permission.
        Assert.Equal(3, manifest.Actions.Count);

        var video = Assert.Single(manifest.Actions, a => a.Id == "renamer-selected-video");
        Assert.Equal("Rename selected", video.Label);
        Assert.Equal("com.alextomas955.renamer", video.ExtensionId);
        Assert.Equal("bulk", video.ActionType);
        Assert.Equal(["video"], video.EntityTypes);
        // The handler shows the preview and asks first. With an ApiEndpoint Cove would post directly.
        Assert.Equal("renamerSelected", video.HandlerName);
        Assert.Null(video.ApiEndpoint);
        Assert.Equal(Permissions.VideosWrite, video.RequiredPermission);

        var image = Assert.Single(manifest.Actions, a => a.Id == "renamer-selected-image");
        Assert.Equal("Rename selected", image.Label);
        Assert.Equal(["image"], image.EntityTypes);
        Assert.Equal("renamerSelected", image.HandlerName);
        Assert.Null(image.ApiEndpoint);
        Assert.Equal(Permissions.ImagesWrite, image.RequiredPermission);

        var text = Assert.Single(manifest.Actions, a => a.Id == "renamer-selected-text");
        Assert.Equal("Rename selected", text.Label);
        // Cove makes only "videos" and "images" singular before it matches, so a list of texts passes the plural.
        Assert.Equal(["text", "texts"], text.EntityTypes);
        Assert.Equal("renamerSelected", text.HandlerName);
        Assert.Null(text.ApiEndpoint);
        Assert.Equal(Permissions.TextsWrite, text.RequiredPermission);
    }

    // Cove's job drawer shows the rename already.
    [Fact]
    public void GetUIManifest_EveryBulkAction_SuppressesTheHostsSuccessAlert()
    {
        Assert.All(Manifest().Actions, action => Assert.True(action.SuppressSuccessAlert, action.Id));
    }

    [Fact]
    public void Jobs_RegistersNone_SoOnlyTheCheckedEndpointsCanStartARename()
    {
        Assert.Empty(((IJobExtension)RenamerFixture.Create()).Jobs);
    }

    [Fact]
    public void GetUIManifest_DeclaresJsBundleUrl_ForTheHostToLoadThePanel()
    {
        Assert.Equal("index.mjs", Manifest().JsBundleUrl);
    }

    [Fact]
    public void GetUIManifest_DeclaresADedicatedRenamerSettingsTab_RenderedAsAPage()
    {
        var tab = Assert.Single(Manifest().SettingsTabs);
        Assert.Equal("renamer", tab.Key);
        Assert.Equal("Renamer", tab.Label);
        Assert.Equal("com.alextomas955.renamer", tab.ExtensionId);
        Assert.Equal(SettingsTabLayout.Page, tab.Layout);
    }

    [Fact]
    public void GetUIManifest_RendersRenamerPageInsideTheRenamerTab()
    {
        var panel = Assert.Single(Manifest().SettingsPanels);
        Assert.Equal("renamer", panel.TargetTab);
        // Must match the key in the bundle's components map. Otherwise Cove mounts nothing and reports nothing.
        Assert.Equal("RenamerPage", panel.ComponentName);
    }

    [Fact]
    public void GetUIManifest_HasNoTopNavPage_HomeIsTheSettingsTab()
    {
        Assert.Empty(Manifest().Pages);
    }
}
