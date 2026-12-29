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

    // For what the settings page and the ordinary pages both read.
    internal static readonly string[] UseOrConfigure = [UseKey, Permissions.ExtensionsConfigure];

    internal static readonly PermissionDefinition UseDefinition = new(
        Key: UseKey,
        Category: "Whisparr Sync",
        Description: "Use Whisparr Sync: add, monitor and search for scenes, studios and performers in Whisparr, exclude scenes, and link files.",
        Dangerous: true,
        GrantToAdminsByDefault: true);
}
