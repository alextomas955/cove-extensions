using Cove.Core.Auth;

namespace Cove.Extensions.Shared;

/// <summary>The check for a permission a route cannot declare.</summary>
/// <remarks>
/// Cove enforces what a route declares with <c>RequireCovePermission</c> before the handler runs, so a
/// handler does not repeat it. Check here only a permission that depends on the request body or on stored
/// data.
/// </remarks>
public static class MinimalApiPermissions
{
    /// <summary>The refusal, or null when the caller has <paramref name="permission"/>.</summary>
    public static ForbiddenProblem? Forbidden(ICurrentPrincipalAccessor principal, string permission)
        => principal.Current is null || !principal.Current.Has(permission)
            ? new ForbiddenProblem()
            : null;
}
