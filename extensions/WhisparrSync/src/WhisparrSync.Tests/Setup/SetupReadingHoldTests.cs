using System.Net;
using System.Text;
using WhisparrSync.Contracts;
using WhisparrSync.Tests.TestSupport;

namespace WhisparrSync.Tests.Setup;

// Each check starts by asking for the system status, so those requests count the readings taken.
public sealed class SetupReadingHoldTests
{
    // The transport sends a read that reached nothing a second time.
    private const int Unreached = 2;

    private readonly MovableClock _clock = new(DateTimeOffset.UnixEpoch);

    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    [Fact]
    public async Task AReadingIsServedFromTheHoldForAMinuteAndTakenAgainAfter()
    {
        await using var host = await FinishedAsync();

        await ReadAsync(host);
        _clock.Advance(TimeSpan.FromSeconds(59));
        await ReadAsync(host);
        Assert.Equal(1, Checks(host));

        _clock.Advance(TimeSpan.FromSeconds(2));
        await ReadAsync(host);
        Assert.Equal(2, Checks(host));
    }

    // Nothing drops a reading when the instance comes back, so a failed connection is read again
    // well inside the minute an answered one is held for.
    [Fact]
    public async Task AReadingWhoseConnectionFailedIsHeldForTenSeconds()
    {
        await using var host = await FinishedAsync();
        host.Whisparr.Unreachable = true;

        await ReadAsync(host);
        _clock.Advance(TimeSpan.FromSeconds(9));
        await ReadAsync(host);
        Assert.Equal(Unreached, Checks(host));

        _clock.Advance(TimeSpan.FromSeconds(2));
        await ReadAsync(host);
        Assert.Equal(2 * Unreached, Checks(host));
    }

    // An open page asks on load, and each request to an instance that is down waits out the bound.
    [Fact]
    public async Task APageAsksNothingOfTheAddressAHeldReadingFoundUnreachableWhileItIsHeld()
    {
        await using var host = await FinishedAsync();
        host.Whisparr.Unreachable = true;
        await ReadAsync(host);

        Assert.False(await APageAsksWhisparrAsync(host));
        _clock.Advance(TimeSpan.FromSeconds(11));
        Assert.True(await APageAsksWhisparrAsync(host));

        await ReadAsync(host);
        await host.MoveConnectionAsync("http://elsewhere:6969");
        Assert.True(await APageAsksWhisparrAsync(host));
    }

    // The instance answered, so only a saved setting changes the reading, and every save drops it.
    [Fact]
    public async Task AReadingWhoseKeyWasTurnedDownIsHeldForAMinuteAndIsNotUnreachable()
    {
        await using var host = await FinishedAsync();
        host.Whisparr.Answering = _ => new HttpResponseMessage(HttpStatusCode.Unauthorized);

        await ReadAsync(host);
        _clock.Advance(TimeSpan.FromSeconds(30));
        await ReadAsync(host);

        Assert.Equal(1, Checks(host));
        Assert.True(await APageAsksWhisparrAsync(host));
    }

    [Fact]
    public async Task APageAsksWhisparrWhileAHeldReadingPassed()
    {
        await using var host = await FinishedAsync();
        await ReadAsync(host);

        Assert.True(await APageAsksWhisparrAsync(host));
    }

    // A reading of one instance is never served as the state of another.
    [Fact]
    public async Task AReadingTakenAtAnotherAddressIsNotServed()
    {
        await using var host = await FinishedAsync();
        await ReadAsync(host);

        await host.MoveConnectionAsync("http://elsewhere:6969");
        await ReadAsync(host);

        Assert.Equal(2, Checks(host));
    }

    [Fact]
    public async Task ACheckAskedForTakesAFreshReadingWhichIsThenHeldInItsPlace()
    {
        await using var host = await FinishedAsync();
        await ReadAsync(host);

        await host.PostAsync<SetupCheckView>("setup/check");
        await ReadAsync(host);

        Assert.Equal(2, Checks(host));
    }

    // The instance coming back writes no setting, so only a request to read again replaces a
    // reading that found it unreachable.
    [Fact]
    public async Task ReadingAgainReplacesAHeldReadingWhoseConnectionFailed()
    {
        await using var host = await FinishedAsync();
        host.Whisparr.Unreachable = true;
        await ReadAsync(host);
        host.Whisparr.Unreachable = false;

        Assert.True((await ReadAgainAsync(host)).Ready);
        Assert.Equal(Unreached + 1, Checks(host));
        Assert.True(await APageAsksWhisparrAsync(host));
    }

    // The read-again route is open to every reader, so repeating it must not send a check each time.
    [Fact]
    public async Task ReadingAgainServesTheReadingAnEarlierReadAgainTookUntilItExpires()
    {
        await using var host = await FinishedAsync();
        host.Whisparr.Unreachable = true;
        await ReadAsync(host);

        await ReadAgainAsync(host);
        _clock.Advance(TimeSpan.FromSeconds(9));
        await ReadAgainAsync(host);
        Assert.Equal(2 * Unreached, Checks(host));

        _clock.Advance(TimeSpan.FromSeconds(2));
        await ReadAgainAsync(host);
        Assert.Equal(3 * Unreached, Checks(host));
    }

    [Fact]
    public async Task WhileAReadAgainIsInFlightTheUnreachableReadingStaysHeldAndIsServedToTheNext()
    {
        await using var host = await FinishedAsync();
        host.Whisparr.Unreachable = true;
        await ReadAsync(host);
        host.Whisparr.Unreachable = false;
        var (entered, release) = StoppingTheNext(host, "system/status");

        var inFlight = ReadAgainAsync(host);
        await entered;

        Assert.False((await ReadAgainAsync(host)).Ready);
        Assert.Equal(Unreached + 1, Checks(host));
        Assert.False(await APageAsksWhisparrAsync(host));

        release();
        Assert.True((await inFlight).Ready);
        Assert.True(await APageAsksWhisparrAsync(host));
    }

    // Only a saved setting changes a reading the instance answered, and every save drops it.
    [Fact]
    public async Task ReadingAgainServesAHeldReadingTheInstanceAnswered()
    {
        await using var host = await FinishedAsync();
        await ReadAsync(host);

        await ReadAgainAsync(host);

        Assert.Equal(1, Checks(host));
    }

    // The reading in flight may describe the settings from before the save that dropped it.
    [Fact]
    public async Task AReadingInFlightWhileASettingIsSavedIsAnsweredButNotHeld()
    {
        await using var host = await FinishedAsync();
        var (entered, release) = StoppingTheNext(host, "config/host");

        var inFlight = ReadAsync(host);
        await entered;
        await host.PutAsync<WhisparrSyncSettingsSaveResult>("settings", new { linkAfterScan = true });
        release();

        Assert.True((await inFlight).Ready);
        await ReadAsync(host);
        Assert.Equal(2, Checks(host));
    }

    // Each route writing a setting a check reads, or the record of renaming the reading states.
    [Theory]
    [InlineData("PUT", "settings", "{}")]
    [InlineData("PUT", "addressing/folder-mappings", """{"coveRoot":"/library","instancePath":"/data"}""")]
    [InlineData("POST", "callback/register", """{"callbackAddress":null}""")]
    [InlineData("POST", "connection/test", """{"address":null,"apiKey":null}""")]
    [InlineData("POST", "setup/setting", """{"setting":"hardLinks"}""")]
    [InlineData("POST", "setup/renaming", """{"action":"leaveOff"}""")]
    public async Task ARouteWritingWhatAReadingStatesDropsTheHeldReading(
        string method, string below, string body)
    {
        await using var host = await FinishedAsync();
        await ReadAsync(host);
        host.Whisparr.Forget();

        using var request = new HttpRequestMessage(new HttpMethod(method), host.Route(below))
        {
            Content = new StringContent(body, Encoding.UTF8, "application/json"),
        };
        var answered = await host.Http.SendAsync(request, Ct);
        Assert.Equal(HttpStatusCode.OK, answered.StatusCode);
        await ReadAsync(host);

        // A route may ask for the system status itself. Only a check asks for the host settings.
        Assert.Single(host.Whisparr.Requests, sent => sent.Is(HttpMethod.Get, "config/host"));
    }

    private async Task<WhisparrSyncHost> FinishedAsync()
    {
        var host = await WhisparrSyncHost.StartAsync(clock: _clock);
        await host.FinishSetupAsync();
        await host.Library.StudioAsync(ExampleLibrary.Studio);
        host.Whisparr.Forget();
        return host;
    }

    private static Task<SetupCheckView> ReadAsync(WhisparrSyncHost host) => host.GetAsync<SetupCheckView>("setup");

    private static Task<SetupCheckView> ReadAgainAsync(WhisparrSyncHost host)
        => host.PostAsync<SetupCheckView>("setup/read-again");

    private static int Checks(WhisparrSyncHost host)
        => host.Whisparr.Requests.Count(sent => sent.Is(HttpMethod.Get, "system/status"));

    private static async Task<bool> APageAsksWhisparrAsync(WhisparrSyncHost host)
    {
        var before = host.Whisparr.Requests.Count;
        await host.Http.GetAsync(host.Route("entity/studio/1/monitoring"), Ct);
        return host.Whisparr.Requests.Count > before;
    }

    private static (Task Entered, Action Release) StoppingTheNext(WhisparrSyncHost host, string route)
    {
        var entered = new TaskCompletionSource();
        var release = new TaskCompletionSource();
        host.Whisparr.Arriving = async sent =>
        {
            if (sent.Is(HttpMethod.Get, route) && entered.TrySetResult())
            {
                await release.Task;
            }
        };
        return (entered.Task.WaitAsync(TimeSpan.FromSeconds(10), Ct), release.SetResult);
    }
}
