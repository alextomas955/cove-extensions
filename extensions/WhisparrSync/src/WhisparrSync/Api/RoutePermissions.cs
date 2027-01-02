using Cove.Core.Auth;

namespace WhisparrSync.Api;

/// <summary>
/// The read tier only reports what the library, Whisparr or the source already holds. The use tier
/// changes scenes, studios and performers in Whisparr, and spends the user's traffic and disk. The
/// configure tier sends the stored API key to an address, writes settings, or works on the whole
/// library.
/// </summary>
/// <remarks>
/// No default Viewer or Member role holds the last two. A role that holds only the use tier cannot
/// aim the connection test at an internal address.
/// </remarks>
internal static class RoutePermissions
{
    // Cove refuses a key that does not start with the extension's id.
    internal const string UseKey = "com.alextomas955.whisparrsync.use";

    internal static readonly string[] Read = [Permissions.VideosRead];

    internal static readonly string[] Use = [UseKey];

    internal static readonly string[] Configure = [Permissions.ExtensionsConfigure];

    // Every one of them is needed. Whisparr has the download client delete the data, also of a download that
    // the user added there himself, and Cove has a permission of its own for deleting files from disk.
    internal static readonly string[] RemoveDownloads = [UseKey, Permissions.FilesDelete];

    // Every one of them is needed.
    internal static readonly string[] ReadAndConfigure = [Permissions.VideosRead, Permissions.ExtensionsConfigure];

    // These two are for what the settings page and the ordinary pages both read.
    internal static readonly string[] UseOrConfigure = [UseKey, Permissions.ExtensionsConfigure];

    internal static readonly string[] ReadOrConfigure = [Permissions.VideosRead, Permissions.ExtensionsConfigure];

    internal static bool MayRemoveDownloads(CovePrincipal? caller)
        => caller is not null && RemoveDownloads.All(caller.Has);

    internal static readonly PermissionDefinition UseDefinition = new(
        Key: UseKey,
        Category: "Whisparr Sync",
        Description: "Add, monitor and search for scenes, studios and performers in Whisparr, which can then download scenes. Exclude scenes, link files and import downloads.",
        Dangerous: true,
        GrantToAdminsByDefault: true);
}
