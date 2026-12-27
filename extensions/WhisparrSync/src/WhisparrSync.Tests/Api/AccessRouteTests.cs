using Cove.Core.Auth;
using WhisparrSync.Contracts;
using WhisparrSync.Tests.TestSupport;

namespace WhisparrSync.Tests.Api;

public sealed class AccessRouteTests
{
    // Cove shows an extension's settings tab only to an account that may change Cove's own settings.
    [Theory]
    [InlineData(null, false, false)]
    [InlineData(Permissions.ExtensionsConfigure, true, false)]
    [InlineData(Permissions.SystemSettingsWrite, false, true)]
    public async Task APageLearnsWhatItsReaderMayDo(string? alsoHeld, bool canChangeWhisparr, bool canOpenSettings)
    {
        await using var host = await WhisparrSyncHost.StartAsync(connected: false);
        host.Caller = WhisparrSyncHost.CallerHolding(
            [Permissions.VideosRead, .. alsoHeld is null ? [] : new[] { alsoHeld }]);

        Assert.Equal(new AccessView(canChangeWhisparr, canOpenSettings), await host.GetAsync<AccessView>("access"));
    }
}
