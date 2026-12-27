using Cove.Core.Auth;
using Cove.Core.Interfaces;

namespace Renamer.Api;

/// <summary>The permissions a route of this extension asks for, and what a caller holds of them.</summary>
internal static class RoutePermissions
{
    internal static readonly string[] AnyRead =
        [.. RenamableKinds.All.Select(k => EntityAccessGuard.PermissionsFor(k).Read)];

    internal static readonly string[] AnyWrite =
        [.. RenamableKinds.All.Select(k => EntityAccessGuard.PermissionsFor(k).Write)];

    internal static RenamerFileKind[] HeldKinds(ICurrentPrincipalAccessor principal, bool write) =>
        [.. RenamableKinds.All.Where(k => principal.Current is { } current
            && current.Has(write ? EntityAccessGuard.PermissionsFor(k).Write : EntityAccessGuard.PermissionsFor(k).Read))];

    // Who a stored whole-library result belongs to, in the host's own spelling: "user:{id}" or
    // "token:{id}". The host answers null for an anonymous or System principal, and for a user it can
    // name neither way. Null is one identity rather than a wildcard: on an instance with
    // authentication off every caller is that identity, and there is only one user to confuse.
    internal static string? OwnerKeyOf(ICurrentPrincipalAccessor principal)
        => JobOwner.FromPrincipal(principal.Current)?.Key;
}
