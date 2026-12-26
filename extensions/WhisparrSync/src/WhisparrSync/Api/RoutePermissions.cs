using Cove.Core.Auth;

namespace WhisparrSync.Api;

/// <summary>The two tiers of permission a route of this extension asks for.</summary>
/// <remarks>
/// One array per tier, read by both the route declaration and the handler check: an endpoint
/// advertising one gate and enforcing another passes every test that drives the handler.
/// <para>
/// Read tier where a route only reports what the library, the instance or the source already holds.
/// Configure tier where it aims the stored credential outward, writes settings, or spends the reader's
/// traffic and disk; no default Viewer or Member role holds it, which keeps the connection test away
/// from a caller who could aim it at an internal address. Whether a route reaches one entity or a set
/// does not lower the tier.
/// </para>
/// </remarks>
internal static class RoutePermissions
{
    internal static readonly string[] Read = [Permissions.VideosRead];

    internal static readonly string[] Configure = [Permissions.ExtensionsConfigure];

    internal static bool MayRead(ICurrentPrincipalAccessor principal)
        => principal.Current is { } current && Array.Exists(Read, current.Has);

    internal static bool MayConfigure(ICurrentPrincipalAccessor principal)
        => principal.Current is { } current && Array.Exists(Configure, current.Has);
}
