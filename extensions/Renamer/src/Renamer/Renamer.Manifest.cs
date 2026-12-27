using Cove.Core.Auth;
using Cove.Plugins;

namespace Renamer;

public sealed partial class Renamer
{
    // The "Rename selected" bulk action, registered once per entity kind so each carries its own
    // RequiredPermission. The host allows one RequiredPermission per action and filters visibility by
    // both entity-type context and that permission, so a single video-and-image action gated on
    // videos.write would hide the button from an images-only writer viewing images. Audio stays
    // reachable through the job and API but is not surfaced as a button.
    //
    // Each action declares a handler name and no ApiEndpoint, so the host dispatches the JS handler
    // the bundle registers, which previews and confirms before anything touches disk.
    // RequiredPermission is a UI affordance; the endpoints re-check the request kind's permission
    // server-side.
    public override UIManifest GetUIManifest()
        => ManifestBuilder()
            .AddAction(
                id: "renamer-selected-video",
                label: "Rename selected",
                actionType: "bulk",
                entityTypes: ["video"],
                icon: "pencil",
                apiEndpoint: null,
                handlerName: "renamerSelected",
                order: 100,
                requiredPermission: Permissions.VideosWrite,
                // The rename reports into the host's job drawer, so its queued-success alert is
                // suppressed. The before-disk confirm gate stays.
                suppressSuccessAlert: true)
            .AddAction(
                id: "renamer-selected-image",
                label: "Rename selected",
                actionType: "bulk",
                entityTypes: ["image"],
                icon: "pencil",
                apiEndpoint: null,
                handlerName: "renamerSelected",
                order: 100,
                requiredPermission: Permissions.ImagesWrite,
                suppressSuccessAlert: true)
            // Both spellings, because the host's selection-action normalizer singularizes only "videos"
            // and "images": a texts list hands its extension actions the plural "texts".
            .AddAction(
                id: "renamer-selected-text",
                label: "Rename selected",
                actionType: "bulk",
                entityTypes: ["text", "texts"],
                icon: "pencil",
                apiEndpoint: null,
                handlerName: "renamerSelected",
                order: 100,
                requiredPermission: Permissions.TextsWrite,
                suppressSuccessAlert: true)
            // Page layout makes the host render the panel full-width with no card chrome. A page
            // sources its content from the panels targeting it, so "RenamerPage" is contributed as a
            // section, and its componentName has to equal the key in the bundle entry's
            // components map. Needs the host's page-layout settings support; see minCoveVersion.
            .AddSettingsTab(
                key: "renamer",
                label: "Renamer",
                description: "Build a filename from each item's metadata. Preview before anything touches disk.",
                order: 100,
                layout: SettingsTabLayout.Page)
            .AddSettingsSection(targetTab: "renamer", label: "Renamer", componentName: "RenamerPage")
            .WithJsBundle("index.mjs")
            .Build();
}
