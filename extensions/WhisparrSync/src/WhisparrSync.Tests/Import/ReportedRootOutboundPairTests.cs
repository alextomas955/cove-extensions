using Microsoft.Extensions.Logging.Abstractions;
using WhisparrSync.Connection;
using WhisparrSync.Import;
using WhisparrSync.Tests.TestSupport;
using WhisparrSync.Whisparr;

namespace WhisparrSync.Tests.Import;

// The address and the key are one row, and that row is the only place either is stored. A root read
// binds to the pair it holds, so it cannot present one instance's key to another.
public sealed class ReportedRootOutboundPairTests
{
    private const string MovedAddress = "http://whisparr-elsewhere:6969";
    private const string MovedKey = "2a4a2a4a2a4a2a4a2a4a2a4a2a4a2a4a";

    private static CancellationToken TestCt => TestContext.Current.CancellationToken;

    [Fact]
    public async Task TheRootReadBindsToTheAddressHeldBesideTheKeyItSends()
    {
        var instances = Recording();
        var credentials = new RecordingCredentialPort()
            .Holding(MovedAddress, MovedKey);

        await ReadRootsAsync(credentials, instances);

        var binding = Assert.Single(instances.Bindings);
        Assert.True(ConnectionTester.IsSameAddress(MovedAddress, binding.BaseAddress.ToString()));
        Assert.Equal(MovedKey, binding.ApiKey);
    }

    // The row is the only source of the address, so a row carrying none names no instance to bind.
    [Fact]
    public async Task ARowCarryingNoAddressReachesNothing()
    {
        var instances = Recording();
        var credentials = new RecordingCredentialPort().Holding(MovedKey);

        await ReadRootsAsync(credentials, instances);

        Assert.Empty(instances.Bindings);
    }

    private static RecordingClientSource Recording()
        => new(new RecordingWhisparrClient().Answering(
            nameof(IWhisparrClient.ReadRootFoldersAsync), RecordingWhisparrClient.Json(200, "[]")));

    private static async Task ReadRootsAsync(
        ICredentialPort credentials, RecordingClientSource instances)
    {
        await new ReportedRootPort(
                instances.Bound,
                credentials,
                new ReportedRootCache(TimeProvider.System),
                NullLogger<ReportedRootPort>.Instance)
            .ReadAsync(TestCt);
    }
}
