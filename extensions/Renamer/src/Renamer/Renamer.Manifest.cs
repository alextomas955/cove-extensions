using Cove.Core.Auth;
using Cove.Plugins;

namespace Renamer;

public sealed partial class Renamer
{
    // One action per kind, because Cove allows an action one RequiredPermission: a shared one that needs
    // videos.write would be hidden from a user who may only write images. RequiredPermission only hides the
    // button; the endpoints check the kind's permission. With no apiEndpoint Cove calls the bundle's
    // handler, which previews and asks before a file moves. Audio has no selection action.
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
                // The rename shows in Cove's job drawer, so its success alert would say it twice.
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
            // Both spellings: Cove makes only "videos" and "images" singular before it matches.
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
            // componentName must equal the key in the bundle's components map.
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
