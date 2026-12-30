using Cove.Core.Auth;
using WhisparrSync.Api;
using WhisparrSync.Contracts;
using WhisparrSync.Tests.TestSupport;

namespace WhisparrSync.Tests.Api;

public sealed class AccessRouteTests
{
    // Cove shows an extension's settings tab only to an account that may change Cove's own settings.
    [Theory]
    [InlineData(null, false, false, false, false)]
    [InlineData(RoutePermissions.UseKey, true, false, false, false)]
    [InlineData(Permissions.ExtensionsConfigure, false, true, false, false)]
    [InlineData(Permissions.SystemSettingsWrite, false, false, true, false)]
    [InlineData(Permissions.VideosWrite, false, false, false, true)]
    public async Task APageLearnsWhatItsReaderMayDo(
        string? alsoHeld, bool canChangeWhisparr, bool canConfigure, bool canOpenSettings, bool canEditVideos)
    {
        await using var host = await WhisparrSyncHost.StartAsync(connected: false);
        host.Caller = WhisparrSyncHost.CallerHolding(
            [Permissions.VideosRead, .. alsoHeld is null ? [] : new[] { alsoHeld }]);

        Assert.Equal(
            new AccessView(canChangeWhisparr, canConfigure, canOpenSettings, canEditVideos),
            await host.GetAsync<AccessView>("access"));
    }

    // Cove refuses a key outside the extension's own namespace with only a log line, and then no
    // administrator can give the permission to a role.
    [Fact]
    public void CoveTakesThePermissionThisExtensionAdds()
    {
        var extension = new global::WhisparrSync.WhisparrSync();
        var registry = new PermissionRegistry();

        Assert.Empty(registry.RegisterExtensionPermissions("com.alextomas955.whisparrsync", extension.ContributePermissions()));
        Assert.True(registry.IsKnown(RoutePermissions.UseKey));
    }
}
