using System.Net;
using System.Text;
using Microsoft.Extensions.DependencyInjection;
using WhisparrSync.Contracts;
using WhisparrSync.Setup;
using WhisparrSync.Tests.TestSupport;
using WhisparrSync.Whisparr;

namespace WhisparrSync.Tests.Setup;

public sealed class SetupReadingHoldTests : IDisposable
{
    private const string StoredAddress = "http://whisparr:6969/";

    private static readonly SetupCheckView Reading = new(true, DateTimeOffset.UnixEpoch, [], MonitorHost.NoRenaming, 1000, 100);

    private static readonly SetupCheckView Unreached = ConnectionFailed(SetupFailureReason.Unreachable);

    private SetupCheckView _answering = Reading;

    private readonly ExtensionTables _stored = new ExtensionTables().Holding(StoredAddress, "key");

    private readonly ExtensionTables _moved = new ExtensionTables().Holding("http://elsewhere:6969/", "key");

    private readonly MovableClock _clock = new(DateTimeOffset.UnixEpoch);

    private ExtensionTables _current;

    private int _checks;

    public SetupReadingHoldTests() => _current = _stored;

    private static CancellationToken TestCt => TestContext.Current.CancellationToken;

    public void Dispose()
    {
        _stored.Dispose();
        _moved.Dispose();
    }

    [Fact]
    public async Task AReadingIsServedFromTheHoldForAMinuteAndTakenAgainAfter()
    {
        var (hold, scopes) = Holding();

        await hold.ReadAsync(scopes, TestCt);
        _clock.Advance(TimeSpan.FromSeconds(59));
        await hold.ReadAsync(scopes, TestCt);
        Assert.Equal(1, _checks);

        _clock.Advance(TimeSpan.FromSeconds(2));
        await hold.ReadAsync(scopes, TestCt);
        Assert.Equal(2, _checks);
    }

    // Nothing drops a reading when the instance comes back, so a failed connection is read again
    // well inside the minute an answered one is held for.
    [Fact]
    public async Task AReadingWhoseConnectionFailedIsHeldForTenSeconds()
    {
        _answering = Unreached;
        var (hold, scopes) = Holding();

        await hold.ReadAsync(scopes, TestCt);
        _clock.Advance(TimeSpan.FromSeconds(9));
        await hold.ReadAsync(scopes, TestCt);
        Assert.Equal(1, _checks);

        _clock.Advance(TimeSpan.FromSeconds(2));
        await hold.ReadAsync(scopes, TestCt);
        Assert.Equal(2, _checks);
    }

    [Fact]
    public async Task AHeldFailedConnectionIsReportedForItsOwnAddressWhileItIsHeld()
    {
        _answering = Unreached;
        var (hold, scopes) = Holding();
        await hold.ReadAsync(scopes, TestCt);

        Assert.True(hold.UnreachableAt(StoredAddress));
        Assert.False(hold.UnreachableAt("http://elsewhere:6969/"));

        _clock.Advance(TimeSpan.FromSeconds(11));
        Assert.False(hold.UnreachableAt(StoredAddress));
    }

    // The instance answered, so only a saved setting changes the reading, and every save drops it.
    [Fact]
    public async Task AReadingWhoseKeyWasTurnedDownIsHeldForAMinuteAndIsNotUnreachable()
    {
        _answering = ConnectionFailed(SetupFailureReason.KeyRejected);
        var (hold, scopes) = Holding();

        await hold.ReadAsync(scopes, TestCt);
        _clock.Advance(TimeSpan.FromSeconds(30));
        await hold.ReadAsync(scopes, TestCt);

        Assert.Equal(1, _checks);
        Assert.False(hold.UnreachableAt(StoredAddress));
    }

    [Fact]
    public async Task AHeldReadingWhoseConnectionPassedReportsNoFailedConnection()
    {
        var (hold, scopes) = Holding();
        await hold.ReadAsync(scopes, TestCt);

        Assert.False(hold.UnreachableAt(StoredAddress));
    }

    // A saved address misses the held reading at once rather than after its lifetime, so a reading
    // of one instance is never served as the state of another.
    [Fact]
    public async Task AReadingTakenAtAnotherAddressIsNotServed()
    {
        var (hold, scopes) = Holding();
        await hold.ReadAsync(scopes, TestCt);

        _current = _moved;
        await hold.ReadAsync(scopes, TestCt);

        Assert.Equal(2, _checks);
    }

    [Fact]
    public async Task ADroppedReadingIsTakenAgain()
    {
        var (hold, scopes) = Holding();
        await hold.ReadAsync(scopes, TestCt);

        hold.Drop();
        await hold.ReadAsync(scopes, TestCt);

        Assert.Equal(2, _checks);
    }

    [Fact]
    public async Task AFreshReadingIsTakenWhileOneIsHeldAndThenHeldInItsPlace()
    {
        var (hold, scopes) = Holding();
        await hold.ReadAsync(scopes, TestCt);

        await hold.FreshAsync(scopes, TestCt);
        await hold.ReadAsync(scopes, TestCt);

        Assert.Equal(2, _checks);
    }

    // The instance coming back writes no setting, so only a request to read again replaces a
    // reading that found it unreachable.
    [Fact]
    public async Task ReadingAgainReplacesAHeldReadingWhoseConnectionFailed()
    {
        _answering = Unreached;
        var (hold, scopes) = Holding();
        await hold.ReadAsync(scopes, TestCt);

        _answering = Reading;
        var again = await hold.ReadAgainAsync(scopes, TestCt);

        Assert.Same(Reading, again.View);
        Assert.False(hold.UnreachableAt(StoredAddress));
        Assert.Equal(2, _checks);
    }

    // The read-again route is open to every reader, so repeating it must not send a check each time.
    [Fact]
    public async Task ReadingAgainServesTheReadingAnEarlierReadAgainTookUntilItExpires()
    {
        _answering = Unreached;
        var (hold, scopes) = Holding();
        await hold.ReadAsync(scopes, TestCt);

        await hold.ReadAgainAsync(scopes, TestCt);
        _clock.Advance(TimeSpan.FromSeconds(9));
        await hold.ReadAgainAsync(scopes, TestCt);
        Assert.Equal(2, _checks);
        Assert.True(hold.UnreachableAt(StoredAddress));

        _clock.Advance(TimeSpan.FromSeconds(2));
        await hold.ReadAgainAsync(scopes, TestCt);
        Assert.Equal(3, _checks);
    }

    [Fact]
    public async Task WhileAReadAgainIsInFlightTheUnreachableReadingStaysHeldAndIsServedToTheNext()
    {
        _answering = Unreached;
        var entered = new TaskCompletionSource();
        var release = new TaskCompletionSource();
        var (hold, scopes) = Holding(async () =>
        {
            if (_checks == 2)
            {
                entered.SetResult();
                await release.Task;
            }
        });
        await hold.ReadAsync(scopes, TestCt);

        _answering = Reading;
        var inFlight = hold.ReadAgainAsync(scopes, TestCt);
        await entered.Task;

        Assert.True(hold.UnreachableAt(StoredAddress));
        var second = await hold.ReadAgainAsync(scopes, TestCt);
        Assert.Same(Unreached, second.View);
        Assert.Equal(2, _checks);

        release.SetResult();
        Assert.Same(Reading, (await inFlight).View);
        Assert.False(hold.UnreachableAt(StoredAddress));
    }

    // Only a saved setting changes a reading the instance answered, and every save drops it.
    [Fact]
    public async Task ReadingAgainServesAHeldReadingTheInstanceAnswered()
    {
        var (hold, scopes) = Holding();
        await hold.ReadAsync(scopes, TestCt);

        await hold.ReadAgainAsync(scopes, TestCt);

        Assert.Equal(1, _checks);
    }

    // The reading in flight may describe the settings from before the write that dropped it.
    [Fact]
    public async Task AReadingInFlightWhenTheHoldIsDroppedIsAnsweredButNotHeld()
    {
        var entered = new TaskCompletionSource();
        var release = new TaskCompletionSource();
        var (hold, scopes) = Holding(async () =>
        {
            if (_checks == 1)
            {
                entered.SetResult();
                await release.Task;
            }
        });

        var inFlight = hold.ReadAsync(scopes, TestCt);
        await entered.Task;
        hold.Drop();
        release.SetResult();

        Assert.Same(Reading, (await inFlight).View);
        await hold.ReadAsync(scopes, TestCt);
        Assert.Equal(2, _checks);
    }

    // Each route writing a setting a check reads. Cove refuses a caller without the configure tier
    // before the drop filter runs, and this host does not, so each case drives a request the
    // handler answers.
    [Theory]
    [InlineData("PUT", "/settings", "{}")]
    [InlineData("PUT", "/addressing/folder-mappings", """{"coveRoot":"/library","instancePath":"/data"}""")]
    [InlineData("POST", "/callback/register", """{"callbackAddress":null}""")]
    [InlineData("POST", "/connection/test", """{"address":null,"apiKey":null}""")]
    public async Task ARouteWritingASettingACheckReadsDropsTheHeldReading(
        string method, string tail, string body)
    {
        await using var host = await MonitorHost.CreateAsync();
        // An instance declaring no Webhook connection ends a registration at its first read.
        host.Client.Answering(
            nameof(IWhisparrClient.ReadNotificationSchemaAsync), RecordingWhisparrClient.Json(200, "[]"));
        await host.Http.GetAsync(host.SetupRoute, TestCt);

        using var request = new HttpRequestMessage(new HttpMethod(method), host.RouteUnder(tail))
        {
            Content = new StringContent(body, Encoding.UTF8, "application/json"),
        };
        var answered = await host.Http.SendAsync(request, TestCt);
        await host.Http.GetAsync(host.SetupRoute, TestCt);

        Assert.Equal(HttpStatusCode.OK, answered.StatusCode);
        Assert.Equal(2, host.SetupReadings);
    }

    private (SetupReadingHold Hold, IServiceScopeFactory Scopes) Holding(Func<Task>? during = null)
    {
        var services = new ServiceCollection()
            .AddScoped(_ => _current.NewCredentials())
            .BuildServiceProvider();
        var hold = new SetupReadingHold(
            async (_, _) =>
            {
                _checks++;
                if (during is not null)
                {
                    await during();
                }

                return new SetupReading(StoredAddress, _answering);
            },
            _clock);
        return (hold, services.GetRequiredService<IServiceScopeFactory>());
    }

    private static SetupCheckView ConnectionFailed(SetupFailureReason reason)
        => new(
            false,
            DateTimeOffset.UnixEpoch,
            [new SetupCheckItem(SetupCheckKind.Connection, SetupCheckState.Failed, null, reason, null)],
            MonitorHost.NoRenaming,
            1000,
            100);
}
