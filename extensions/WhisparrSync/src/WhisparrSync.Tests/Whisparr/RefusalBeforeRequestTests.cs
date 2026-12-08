using Microsoft.Extensions.Logging.Abstractions;
using WhisparrSync.Connection;
using WhisparrSync.Contracts;
using WhisparrSync.Import;
using WhisparrSync.Options;
using WhisparrSync.Tests.TestSupport;
using WhisparrSync.Whisparr;

namespace WhisparrSync.Tests.Whisparr;

// Each emptiness assertion is paired with a send taken through the same double, so an empty log
// is evidence rather than the only thing the case could report.
public sealed class RefusalBeforeRequestTests : IDisposable
{
    private const string StatusFixture = "whisparr-v5-5.0.0.320-system-status.json";
    private const string StoredAddress = "http://whisparr:6969";
    private const string StoredKey = "7c7c7c7c7c7c7c7c7c7c7c7c7c7c7c7c";

    private const int Burst = 10;

    private static readonly DateTimeOffset Midnight = new(2026, 8, 31, 0, 0, 0, TimeSpan.Zero);

    private readonly ExtensionTables _tables = new();

    public void Dispose() => _tables.Dispose();

    // The control the other cases rest on: the recorder reports the address and key it sent, not
    // merely that something was sent.
    [Fact]
    public async Task APathThatDoesSendRecordsTheAddressAndKeyItSent()
    {
        var sent = StatusRecordingHandler.AnsweringFixture(StatusFixture);
        _tables.Holding(StoredAddress, StoredKey);
        var runner = await RunnerOverAsync(sent);

        var view = await runner.TestStoredAsync(TestCt);

        Assert.Equal(ConnectionFailureKind.Connected, view.Kind);
        var call = Assert.Single(sent.Calls);
        Assert.Equal(new Uri(StoredAddress + "/api/v5/system/status"), call.Target);
        Assert.Equal(StoredKey, call.ApiKey);
    }

    // A row with an address and no key is not one a save writes: clearing the key deletes the row.
    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task ARefusalTakenBeforeAnythingWasConfiguredSendsNothing(bool keyHeldWithoutAddress)
    {
        if (keyHeldWithoutAddress)
        {
            _tables.Holding("", StoredKey);
        }

        var sent = StatusRecordingHandler.AnsweringFixture(StatusFixture);
        var runner = await RunnerOverAsync(sent);

        var view = await runner.TestStoredAsync(TestCt);

        Assert.Empty(sent.Calls);
        Assert.Equal(ConnectionFailureKind.NotConfigured, view.Kind);
        Assert.Equal(ConnectionSetting.Address, view.MissingSetting);
    }

    [Fact]
    public async Task ATransientTestOfAnUnconfiguredPairSendsNothing()
    {
        var sent = StatusRecordingHandler.AnsweringFixture(StatusFixture);
        _tables.Holding(StoredAddress, StoredKey);
        var runner = await RunnerOverAsync(sent);

        var view = await runner.TestTransientAsync(" ", " ", TestCt);

        Assert.Empty(sent.Calls);
        Assert.Equal(ConnectionFailureKind.NotConfigured, view.Kind);

        Assert.Equal(
            ConnectionFailureKind.Connected,
            (await runner.TestTransientAsync(StoredAddress, StoredKey, TestCt)).Kind);
        Assert.Single(sent.Calls);
    }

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
    public async Task AnInstanceDeclaringNoRootIsHeldApartFromOneThatCouldNotBeRead()
    {
        var declaring = new RecordingWhisparrClient().Answering(
            nameof(IWhisparrClient.ReadRootFoldersAsync), RecordingWhisparrClient.Json(200, "[]"));
        _tables.Holding(StoredAddress, StoredKey);
        var roots = RootPortOver(declaring, new MovableClock(Midnight));

        Assert.Empty((await roots.ReadAsync(TestCt))!);
    }

    // The trade the two constants make: how long an outage keeps a recovered instance invisible
    // against how often a burst re-probes one that is still down.
    [Fact]
    public void AReadingTheInstanceDidNotGiveIsHeldForLessTime()
        => Assert.True(ReportedRootCache.NothingToReadLifetime < ReportedRootCache.Lifetime);

    private static CancellationToken TestCt => TestContext.Current.CancellationToken;

    // The whole runtime the reported-root read runs through, with the client at the seam every
    // request would leave by.
    private ReportedRootPort RootPortOver(IWhisparrClient client, TimeProvider clock)
        => new(
            TestWhisparrClient.SourceOf(client),
            _tables.Credentials,
            new ReportedRootCache(clock),
            NullLogger<ReportedRootPort>.Instance);

    private sealed class MovableClock(DateTimeOffset start) : TimeProvider
    {
        private DateTimeOffset _now = start;

        public override DateTimeOffset GetUtcNow() => _now;

        public void Advance(TimeSpan by) => _now += by;
    }

    private async Task<ConnectionTestRunner> RunnerOverAsync(StatusRecordingHandler sent)
    {
        var options = new OptionsStore(new FakeStore(), NullLogger.Instance);
        await options.SaveAsync(
            new WhisparrSyncOptions { Connection = new WhisparrSyncConnection() }, TestCt);

        return new ConnectionTestRunner(
            sent.Tester(),
            options,
            new OptionsWriteGate(NullLogger<OptionsWriteGate>.Instance),
            _tables.Credentials,
            new NotificationPort(
                TestWhisparrClient.SourceOf(new RecordingWhisparrClient().Answering(
                    nameof(IWhisparrClient.ListNotificationsAsync),
                    RecordingWhisparrClient.Json(200, "[]"))),
                NullLogger<NotificationPort>.Instance),
            TimeProvider.System,
            NullLogger<ConnectionTestRunner>.Instance);
    }
}
