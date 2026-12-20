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

        Assert.Equal(new AccessView(CanChangeWhisparr: false, CanOpenSettings: false), ValueOf<AccessView>(answer));
    }

    [Fact]
    public void AReaderHoldingTheConfigureTierIsToldItCanChangeWhisparr()
    {
        var answer = global::WhisparrSync.WhisparrSync.ReadAccess(
            FakePrincipalAccessor.WithPermissions(Permissions.VideosRead, Permissions.ExtensionsConfigure));

        Assert.Equal(new AccessView(CanChangeWhisparr: true, CanOpenSettings: false), ValueOf<AccessView>(answer));
    }

    // Cove shows an extension's settings tab only to an account that may change Cove's own settings.
    [Fact]
    public void AReaderWhoMayChangeCoveSettingsIsToldItCanOpenTheSettingsTab()
    {
        var answer = global::WhisparrSync.WhisparrSync.ReadAccess(
            FakePrincipalAccessor.WithPermissions(Permissions.VideosRead, Permissions.SystemSettingsWrite));

        Assert.Equal(new AccessView(CanChangeWhisparr: false, CanOpenSettings: true), ValueOf<AccessView>(answer));
    }

    [Fact]
    public void ACallerWithoutTheReadTierIsRefused()
    {
        var answer = global::WhisparrSync.WhisparrSync.ReadAccess(
            FakePrincipalAccessor.WithPermissions(Permissions.ExtensionsConfigure));

        Assert.Equal(403, StatusOf(answer));
    }
}
