using Cove.Core.Auth;
using WhisparrSync.Contracts;
using static Cove.Extensions.Shared.Testing.HttpResultUnwrap;

namespace WhisparrSync.Tests.Api;

public sealed class AccessRouteTests
{
    [Fact]
    public void AReaderWithoutTheConfigureTierIsToldItCannotChangeWhisparr()
    {
        var answer = global::WhisparrSync.WhisparrSync.ReadAccess(
            FakePrincipalAccessor.WithPermissions(Permissions.VideosRead));

        Assert.Equal(new AccessView(CanChangeWhisparr: false), ValueOf<AccessView>(answer));
    }

    [Fact]
    public void AReaderHoldingTheConfigureTierIsToldItCanChangeWhisparr()
    {
        var answer = global::WhisparrSync.WhisparrSync.ReadAccess(
            FakePrincipalAccessor.WithPermissions(Permissions.VideosRead, Permissions.ExtensionsConfigure));

        Assert.Equal(new AccessView(CanChangeWhisparr: true), ValueOf<AccessView>(answer));
    }

    [Fact]
    public void ACallerWithoutTheReadTierIsRefused()
    {
        var answer = global::WhisparrSync.WhisparrSync.ReadAccess(
            FakePrincipalAccessor.WithPermissions(Permissions.ExtensionsConfigure));

        Assert.Equal(403, StatusOf(answer));
    }
}
