using Cove.Core.Auth;

namespace Cove.Extensions.Shared.Testing;

/// <summary>
/// Cove's own check of a route's declared permission does not run in a test that uses this. Only the checks
/// in the handler do.
/// </summary>
public sealed class FakePrincipalAccessor : ICurrentPrincipalAccessor
{
    public CovePrincipal? Current { get; private set; }

    public void Set(CovePrincipal? principal) => Current = principal;

    public static FakePrincipalAccessor WithPermissions(params string[] permissions)
    {
        var accessor = new FakePrincipalAccessor();
        accessor.Set(new CovePrincipal
        {
            UserId = 1,
            Username = "test-user",
            Kind = PrincipalKind.User,
            Roles = new HashSet<string>(),
            Permissions = new HashSet<string>(permissions),
        });
        return accessor;
    }

    /// <summary>The anonymous principal, which holds no permission.</summary>
    public static FakePrincipalAccessor None()
    {
        var accessor = new FakePrincipalAccessor();
        accessor.Set(CovePrincipal.Anonymous());
        return accessor;
    }

    /// <summary>No principal at all.</summary>
    public static FakePrincipalAccessor NullPrincipal() => new();
}
