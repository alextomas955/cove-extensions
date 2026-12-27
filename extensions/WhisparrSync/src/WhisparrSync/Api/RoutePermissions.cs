using Cove.Core.Auth;

namespace WhisparrSync.Api;

/// <summary>The two tiers of permission a route of this extension asks for.</summary>
/// <remarks>
/// Read tier where a route only reports what the library, the instance or the source already holds.
/// Configure tier where it aims the stored credential outward, writes settings, or spends the reader's
/// traffic and disk; no default Viewer or Member role holds it, which keeps the connection test away
/// from a caller who could aim it at an internal address. Whether a route reaches one entity or a set
/// does not lower the tier.
/// </remarks>
internal static class RoutePermissions
{
    internal static readonly string[] Read = [Permissions.VideosRead];

    internal static readonly string[] Configure = [Permissions.ExtensionsConfigure];
}
