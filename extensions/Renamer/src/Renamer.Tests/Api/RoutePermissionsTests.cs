using Renamer.Api;

namespace Renamer.Tests.Api;

public sealed class RoutePermissionsTests
{
    private const string Required = "videos.write";

    [Fact]
    public void APrincipalHoldingThePermission_IsLetThrough()
    {
        var accessor = FakePrincipalAccessor.WithPermissions(Required);

        Assert.Null(RoutePermissions.Forbidden(accessor, Required));
    }

    [Fact]
    public void APrincipalHoldingADifferentPermission_IsRefused()
    {
        var accessor = FakePrincipalAccessor.WithPermissions("videos.read");

        Assert.NotNull(RoutePermissions.Forbidden(accessor, Required));
    }

    [Fact]
    public void TheAnonymousPrincipal_IsRefused()
    {
        Assert.NotNull(RoutePermissions.Forbidden(FakePrincipalAccessor.None(), Required));
    }

    [Fact]
    public void NoPrincipalAtAll_IsRefused_RatherThanTreatedAsUnrestricted()
    {
        var accessor = new FakePrincipalAccessor();
        Assert.Null(accessor.Current);

        Assert.NotNull(RoutePermissions.Forbidden(accessor, Required));
    }

    [Fact]
    public void TheRefusal_IsTheExtensionsOwnForbiddenProblem()
    {
        var refused = RoutePermissions.Forbidden(FakePrincipalAccessor.None(), Required);

        Assert.NotNull(refused);
        Assert.Equal(403, refused!.Problem.Status);
        Assert.Equal("FORBIDDEN", refused.Problem.Code);
    }
}
