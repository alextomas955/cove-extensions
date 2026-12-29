using Cove.Core.Auth;
using Cove.Core.Interfaces;
using Cove.Extensions.Shared;

namespace Renamer.Api;

// Cove leaves paths out for an account without files.read. So a route that answers with a path, or that tells
// the caller which files a path rule matches, asks for files.read too.
internal static class RoutePermissions
{
    internal static readonly string[] AnyRead =
        [.. RenamableKinds.All.Select(k => EntityAccessGuard.PermissionsFor(k).Read)];

    internal static readonly string[] AnyWrite =
        [.. RenamableKinds.All.Select(k => EntityAccessGuard.PermissionsFor(k).Write)];

    /// <summary>The refusal, or null when the caller has <paramref name="permission"/>.</summary>
    /// <remarks>
    /// Cove enforces what a route declares with <c>RequireCovePermission</c> before the handler runs, so a
    /// handler does not repeat it. Check here only a permission that depends on the request body or on stored
    /// data.
    /// </remarks>
    internal static ForbiddenProblem? Forbidden(ICurrentPrincipalAccessor principal, string permission)
        => principal.Current is null || !principal.Current.Has(permission)
            ? new ForbiddenProblem()
            : null;

    internal static RenamerFileKind[] HeldKinds(ICurrentPrincipalAccessor principal, bool write) =>
        [.. RenamableKinds.All.Where(k => principal.Current is { } current
            && current.Has(write ? EntityAccessGuard.PermissionsFor(k).Write : EntityAccessGuard.PermissionsFor(k).Read))];

    // Null for a caller Cove gives no owner, such as everyone while authentication is off. All of these are one
    // identity, and null never means "any owner".
    internal static string? OwnerKeyOf(ICurrentPrincipalAccessor principal)
        => JobOwner.FromPrincipal(principal.Current)?.Key;
}
