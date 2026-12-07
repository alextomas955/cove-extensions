using System.Net;
using System.Text;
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
public sealed class RefusalBeforeRequestTests
{
    private const string StatusFixture = "whisparr-v5-5.0.0.320-system-status.json";
    private const string StoredAddress = "http://whisparr:6969";
    private const string StoredKey = "7c7c7c7c7c7c7c7c7c7c7c7c7c7c7c7c";

    private const int Burst = 10;

    private static readonly DateTimeOffset Midnight = new(2026, 8, 31, 0, 0, 0, TimeSpan.Zero);

    // The control the other cases rest on: the recorder reports the address and key it sent, not
    // merely that something was sent.
    [Fact]
    public async Task APathThatDoesSendRecordsTheAddressAndKeyItSent()
    {
        var sent = new StatusRecordingHandler(StatusFixture);
        var runner = await RunnerOverAsync(sent, StoredAddress, StoredKey);

        var view = await runner.TestStoredAsync(TestCt);

        Assert.Equal(ConnectionFailureKind.Connected, view.Kind);
        var call = Assert.Single(sent.Calls);
        Assert.Equal(new Uri(StoredAddress + "/api/v5/system/status"), call.Target);
        Assert.Equal(StoredKey, call.ApiKey);
    }

    [Theory]
    [InlineData("", null, ConnectionSetting.Address)]
    [InlineData("", StoredKey, ConnectionSetting.Address)]
    [InlineData(StoredAddress, null, ConnectionSetting.ApiKey)]
    public async Task ARefusalTakenBeforeAnythingWasConfiguredSendsNothing(
        string address, string? apiKey, ConnectionSetting missing)
    {
        var sent = new StatusRecordingHandler(StatusFixture);
        var runner = await RunnerOverAsync(sent, address, apiKey);

        var view = await runner.TestStoredAsync(TestCt);

        Assert.Empty(sent.Calls);
        Assert.Equal(ConnectionFailureKind.NotConfigured, view.Kind);
        Assert.Equal(missing, view.MissingSetting);
    }

    [Fact]
    public async Task ATransientTestOfAnUnconfiguredPairSendsNothing()
    {
        var sent = new StatusRecordingHandler(StatusFixture);
        var runner = await RunnerOverAsync(sent, StoredAddress, StoredKey);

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
        var unreachable = new UnreachableRootFolders(new RecordingWhisparrClient());
        var roots = RootPortOver(unreachable, StoredAddress, StoredKey, new MovableClock(Midnight));

        for (var delivery = 0; delivery < Burst; delivery++)
        {
            Assert.Null(await roots.ReadAsync(TestCt));
        }

        Assert.Equal(1, unreachable.Attempts);
    }

    [Fact]
    public async Task ABurstAgainstAnUnconfiguredConnectionSendsNothing()
    {
        var client = new RecordingWhisparrClient().Answering(
            nameof(IWhisparrClient.ReadRootFoldersAsync), RecordingWhisparrClient.Json(200, "[]"));
        var unconfigured = RootPortOver(client, "", null, new MovableClock(Midnight));

        for (var delivery = 0; delivery < Burst; delivery++)
        {
            Assert.Null(await unconfigured.ReadAsync(TestCt));
        }

        Assert.Empty(client.Notifications);

        var configured = RootPortOver(
            client, StoredAddress, StoredKey, new MovableClock(Midnight));
        await configured.ReadAsync(TestCt);
        Assert.Single(client.Notifications);
    }

    // The control for the burst case above: without this, that assertion would pass against a
    // reading held for ever, which is a recovered instance nothing notices.
    [Fact]
    public async Task AnUnreachableInstanceIsAskedAgainOnceTheHeldReadingRunsOut()
    {
        var unreachable = new UnreachableRootFolders(new RecordingWhisparrClient());
        var clock = new MovableClock(Midnight);
        var roots = RootPortOver(unreachable, StoredAddress, StoredKey, clock);

        await roots.ReadAsync(TestCt);
        await roots.ReadAsync(TestCt);
        Assert.Equal(1, unreachable.Attempts);

        clock.Advance(ReportedRootCache.NothingToReadLifetime);
        await roots.ReadAsync(TestCt);

        Assert.Equal(2, unreachable.Attempts);
    }

    // The cross-root guard can be applied to an instance that declares none, and cannot be applied
    // to a list nobody read. Collapsing the two lets an outage read as a settled fact about the
    // instance, and an import made on it copies the bytes in full.
    [Fact]
    public async Task AnInstanceDeclaringNoRootIsHeldApartFromOneThatCouldNotBeRead()
    {
        var declaring = new RecordingWhisparrClient().Answering(
            nameof(IWhisparrClient.ReadRootFoldersAsync), RecordingWhisparrClient.Json(200, "[]"));
        var roots = RootPortOver(
            declaring, StoredAddress, StoredKey, new MovableClock(Midnight));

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
    private static ReportedRootPort RootPortOver(
        IWhisparrClient client, string address, string? apiKey, TimeProvider clock)
    {
        var credentials = new RecordingCredentialPort();
        if (apiKey is null)
        {
            credentials.HoldingAddressOnly(address);
        }
        else
        {
            credentials.Holding(address, apiKey);
        }

        return new ReportedRootPort(
            new FixedInstanceFactory(client),
            credentials,
            new ReportedRootCache(clock),
            NullLogger.Instance);
    }

    private sealed class UnreachableRootFolders(IWhisparrClient inner)
        : DelegatingWhisparrClient(inner)
    {
        public int Attempts { get; private set; }

        public override Task<WhisparrResponse> ReadRootFoldersAsync(CancellationToken ct)
        {
            Attempts++;
            throw new HttpRequestException("the instance answered nothing");
        }
    }

    private sealed class MovableClock(DateTimeOffset start) : TimeProvider
    {
        private DateTimeOffset _now = start;

        public override DateTimeOffset GetUtcNow() => _now;

        public void Advance(TimeSpan by) => _now += by;
    }

    // The whole runtime the outbound path runs through, with the recording client at the seam every
    // request would leave by. The status read is composed by the generated client and sent through
    // the transport, so what a case reads back is the request that left rather than a call log.
    private sealed class StatusRecordingHandler(string statusFixture) : HttpMessageHandler
    {
        public List<(Uri? Target, string? ApiKey)> Calls { get; } = [];

        protected override Task<HttpResponseMessage> SendAsync(
            HttpRequestMessage request, CancellationToken cancellationToken)
        {
            Calls.Add((
                request.RequestUri,
                request.Headers.TryGetValues(WhisparrTransport.ApiKeyHeader, out var keys)
                    ? keys.FirstOrDefault()
                    : null));

            return Task.FromResult(new HttpResponseMessage(HttpStatusCode.OK)
            {
                Content = new StringContent(
                    ProbeFixtures.Read(statusFixture), Encoding.UTF8, "application/json"),
            });
        }
    }

    private static async Task<ConnectionTestRunner> RunnerOverAsync(
        StatusRecordingHandler sent,
        string address,
        string? apiKey)
    {
        var options = new OptionsStore(new FakeStore());
        await options.SaveAsync(
            new WhisparrSyncOptions { Connection = new WhisparrSyncConnection() }, TestCt);

        var credentials = new RecordingCredentialPort();
        if (apiKey is null)
        {
            credentials.HoldingAddressOnly(address);
        }
        else
        {
            credentials.Holding(address, apiKey);
        }

        var http = new HttpClient(sent);
        WhisparrTransport.Configure(http);

        return new ConnectionTestRunner(
            new ConnectionTester(
                TestWhisparrClient.TransportOver(http, sent),
                NullLogger<ConnectionTester>.Instance),
            options,
            new OptionsWriteGate(),
            credentials,
            ReadingNotificationPort.Answering(RegistrationStatus.Registered),
            TimeProvider.System,
            NullLogger<ConnectionTestRunner>.Instance);
    }
}
