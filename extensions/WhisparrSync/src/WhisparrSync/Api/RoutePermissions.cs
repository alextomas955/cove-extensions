using Cove.Core.Auth;

namespace WhisparrSync.Api;

/// <summary>
/// The read tier only reports what the library, Whisparr or the source already holds. The configure
/// tier sends the stored API key, writes settings, or spends the user's traffic and disk. No
/// default Viewer or Member role holds it, so such an account cannot aim the connection test at an
/// internal address.
/// </summary>
internal static class RoutePermissions
{
    internal static readonly string[] Read = [Permissions.VideosRead];

    internal static readonly string[] Configure = [Permissions.ExtensionsConfigure];
}
