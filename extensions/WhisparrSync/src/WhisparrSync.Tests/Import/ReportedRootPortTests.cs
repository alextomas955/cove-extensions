using Microsoft.Extensions.Logging.Abstractions;
using WhisparrSync.Import;
using WhisparrSync.Tests.TestSupport;
using WhisparrSync.Whisparr;

namespace WhisparrSync.Tests.Import;

public sealed class ReportedRootPortTests : IDisposable
{
    private const string StoredAddress = "http://whisparr:6969";
    private const string StoredKey = "7c7c7c7c7c7c7c7c7c7c7c7c7c7c7c7c";

    private const int Burst = 10;

    private static readonly DateTimeOffset Midnight = new(2026, 8, 31, 0, 0, 0, TimeSpan.Zero);

    private readonly ExtensionTables _tables = new();

    public void Dispose() => _tables.Dispose();

    // A read that reaches the client re-pays the client's timeout and retry inside the inbound
    // request pipeline, so an uncached burst during an outage is a burst of stalls.
    [Fact]
    public async Task ABurstAgainstAnUnreachableInstanceProbesItOnce()
    {
        var unreachable = new RecordingWhisparrClient();
        unreachable.Unreachable.Add(nameof(IWhisparrClient.ReadRootFoldersAsync));
        _tables.Holding(StoredAddress, StoredKey);
        var roots = RootPortOver(unreachable, new MovableClock(Midnight));

        for (var delivery = 0; delivery < Burst; delivery++)
        {
            Assert.Null(await roots.ReadAsync(TestCt));
        }

        Assert.Single(unreachable.Notifications);
    }

    [Fact]
    public async Task ABurstAgainstAnUnconfiguredConnectionSendsNothing()
    {
        var client = new RecordingWhisparrClient().Answering(
            nameof(IWhisparrClient.ReadRootFoldersAsync), RecordingWhisparrClient.Json(200, "[]"));
        var unconfigured = RootPortOver(client, new MovableClock(Midnight));

        for (var delivery = 0; delivery < Burst; delivery++)
        {
            Assert.Null(await unconfigured.ReadAsync(TestCt));
        }

        Assert.Empty(client.Notifications);

        _tables.Holding(StoredAddress, StoredKey);
        var configured = RootPortOver(client, new MovableClock(Midnight));
        await configured.ReadAsync(TestCt);
        Assert.Single(client.Notifications);
    }

    // The control for the burst case above: without this, that assertion would pass against a
    // reading held for ever, which is a recovered instance nothing notices.
    [Fact]
    public async Task AnUnreachableInstanceIsAskedAgainOnceTheHeldReadingRunsOut()
    {
        var unreachable = new RecordingWhisparrClient();
        unreachable.Unreachable.Add(nameof(IWhisparrClient.ReadRootFoldersAsync));
        var clock = new MovableClock(Midnight);
        _tables.Holding(StoredAddress, StoredKey);
        var roots = RootPortOver(unreachable, clock);

        await roots.ReadAsync(TestCt);
        await roots.ReadAsync(TestCt);
        Assert.Single(unreachable.Notifications);

        clock.Advance(ReportedRootCache.NothingToReadLifetime);
        await roots.ReadAsync(TestCt);

        Assert.Equal(2, unreachable.Notifications.Count);
    }

    // The cross-root guard can be applied to an instance that declares none, and cannot be applied
    // to a list nobody read. Collapsing the two lets an outage read as a settled fact about the
    // instance, and an import made on it copies the bytes in full.
    [Fact]
    public async Task AnInstanceDeclaringNoRootAnswersAnEmptyList()
    {
        var declaring = new RecordingWhisparrClient().Answering(
            nameof(IWhisparrClient.ReadRootFoldersAsync), RecordingWhisparrClient.Json(200, "[]"));
        _tables.Holding(StoredAddress, StoredKey);
        var roots = RootPortOver(declaring, new MovableClock(Midnight));

        Assert.Empty((await roots.ReadAsync(TestCt))!);
    }

    private static CancellationToken TestCt => TestContext.Current.CancellationToken;

    // The whole runtime the reported-root read runs through, with the client at the seam every
    // request would leave by.
    private ReportedRootPort RootPortOver(IWhisparrClient client, TimeProvider clock)
        => new(
            TestWhisparrClient.SourceOf(client),
            _tables.Credentials,
            new ReportedRootCache(clock),
            NullLogger<ReportedRootPort>.Instance);
}
