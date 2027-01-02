using System.Net;
using System.Net.Http.Json;
using System.Text;
using Cove.Core.Interfaces;
using WhisparrSync.Contracts;
using WhisparrSync.Tests.TestSupport;

namespace WhisparrSync.Tests.Setup;

// Each check starts by asking for the system status, so those requests count the readings taken.
public sealed class SetupReadingHoldTests
{
    // A read that reached nothing is sent a second time.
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

    // The user changes these on Cove's own pages and comes back to see if the check passes.
    [Theory]
    [InlineData("path")]
    [InlineData("server")]
    [InlineData("key")]
    [InlineData("renamer")]
    public async Task AReadingIsTakenAgainOnceWhatItReadOfCoveChanged(string changed)
    {
        await using var host = await FinishedAsync();
        await ReadAsync(host);

        switch (changed)
        {
            case "path":
                host.Configuration.CovePaths.Add(new CovePath { Path = "/another" });
                break;
            case "server":
                host.Configuration.Scraping.MetadataServers.Clear();
                break;
            case "renamer":
                host.Renamer.Install();
                break;
            default:
                host.Configuration.Scraping.MetadataServers.Single().ApiKey = "";
                break;
        }

        await ReadAsync(host);
        await ReadAsync(host);

        Assert.Equal(2, Checks(host));
    }

    // Nothing drops a reading when Whisparr comes back, so a failed connection is read again
    // sooner.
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

    // An open page asks on load, and each request to a Whisparr that is down waits out its time
    // limit.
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

    // Whisparr answered, so only a saved setting changes the reading, and every save drops it.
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

    [Fact]
    public async Task AReadingTakenAtAnotherAddressIsNotServed()
    {
        await using var host = await FinishedAsync();
        await ReadAsync(host);

        await host.MoveConnectionAsync("http://elsewhere:6969");
        await ReadAsync(host);

        Assert.Equal(1 + Unreached, Checks(host));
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

    // Whisparr coming back writes no setting, so only a request to read again replaces the reading.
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

    // Every user can call this route, so repeating it must not send a check each time.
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
        var answer = host.Whisparr.HoldBack(HttpMethod.Get, "system/status");

        var inFlight = ReadAgainAsync(host);
        await answer.Asked;

        Assert.False((await ReadAgainAsync(host)).Ready);
        Assert.Equal(Unreached + 1, Checks(host));
        Assert.False(await APageAsksWhisparrAsync(host));

        answer.Release();
        Assert.True((await inFlight).Ready);
        Assert.True(await APageAsksWhisparrAsync(host));
    }

    // Only a saved setting changes a reading that Whisparr answered, and every save drops it.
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
        var answer = host.Whisparr.HoldBack(HttpMethod.Get, "config/host");

        var inFlight = ReadAsync(host);
        await answer.Asked;
        await host.PutAsync<WhisparrSyncSettingsSaveResult>("settings", new { newVideoBehavior = "link" });
        answer.Release();

        Assert.True((await inFlight).Ready);
        await ReadAsync(host);
        Assert.Equal(2, Checks(host));
    }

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

    // Whisparr has the webhook by then, and the reading says that it has none.
    [Fact]
    public async Task ARouteThatFailsAfterItsWriteDropsTheHeldReadingToo()
    {
        await using var host = await FinishedAsync();
        await ReadAsync(host);
        host.Whisparr.Forget();
        host.Whisparr.Arriving = _ => host.Whisparr.Writes.Any(sent => sent.Route.StartsWith("notification", StringComparison.Ordinal))
            ? throw new InvalidOperationException("Not a failure of a request.")
            : Task.CompletedTask;

        await Assert.ThrowsAsync<InvalidOperationException>(() => host.Http.PostAsJsonAsync(
            host.Route("callback/register"), new { callbackAddress = (string?)null }, Ct));
        host.Whisparr.Arriving = _ => Task.CompletedTask;
        await ReadAsync(host);

        Assert.Single(host.Whisparr.Requests, sent => sent.Is(HttpMethod.Get, "config/host"));
    }

    private async Task<WhisparrSyncHost> FinishedAsync()
    {
        var host = await WhisparrSyncHost.StartSetUpAsync(_clock);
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
}
