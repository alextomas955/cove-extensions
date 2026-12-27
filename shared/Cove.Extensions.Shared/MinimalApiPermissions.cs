using Cove.Core.Auth;

namespace Cove.Extensions.Shared;

/// <summary>The check a handler makes for a permission its route cannot declare.</summary>
/// <remarks>
/// A route declares its requirement with the SDK's <c>RequireCovePermission</c>, and Cove refuses the
/// request before the handler runs, so a handler does not repeat it. The declaration is fixed at
/// registration. It cannot name a permission chosen from the request body or from stored data, such as
/// the read permission for the kind a caller posted, and only that is checked here.
/// <para>
/// The <see cref="ForbiddenProblem"/> return arm also publishes the schema of this refusal in the emitted
/// wire document. Cove's own denial body is a different shape.
/// </para>
/// </remarks>
public static class MinimalApiPermissions
{
    /// <summary>
    /// Returns a <c>403 FORBIDDEN</c> result when the principal is null or lacks
    /// <paramref name="permission"/>, otherwise <c>null</c> (proceed).
    /// </summary>
    public static ForbiddenProblem? Forbidden(ICurrentPrincipalAccessor principal, string permission)
        => principal.Current is null || !principal.Current.Has(permission)
            ? new ForbiddenProblem()
            : null;
}
