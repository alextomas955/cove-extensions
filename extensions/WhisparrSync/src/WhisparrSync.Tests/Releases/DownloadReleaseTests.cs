using System.Net;
using System.Text.Json.Nodes;
using Cove.Core.Auth;
using WhisparrSync.Api;
using WhisparrSync.Contracts;
using WhisparrSync.Tests.TestSupport;

namespace WhisparrSync.Tests.Releases;

public sealed class DownloadReleaseTests
{
    private const string OfTheScene = "scene/1/";

    private const string OfTheMissing = $"entity/studio/1/missing/{ExampleLibrary.OtherScene}/";

    private const string Wanted = "Example Studio - Example release";

    // Whisparr matched it to another scene, and would download it for that one without the override.
    [Theory]
    [InlineData(OfTheScene, ExampleLibrary.OwnedScene, ExampleLibrary.OtherScene)]
    [InlineData(OfTheMissing, ExampleLibrary.OtherScene, ExampleLibrary.OwnedScene)]
    public async Task TheReleaseIsDownloadedForTheSceneOfThePageAndForNoOther(string on, string scene, string matched)
    {
        await using var host = await WhisparrSyncHost.StartReadyAsync(held: true, monitored: false);
        host.Whisparr.Offers("Another release");
        var offered = host.Whisparr.Offers(Wanted, IdOf(host, matched), "Existing file on disk meets cutoff");
        var list = await FoundAsync(host, on);

        var result = await DownloadAsync(host, on, list, Wanted);

        Assert.Equal(new ReleaseDownloadResult(ReleaseDownloadOutcome.Sent, RefusalKind.None, null), result);
        Assert.Equal((Wanted, IdOf(host, scene)), Assert.Single(host.Whisparr.Downloaded));
        var body = Assert.Single(host.Whisparr.Writes).Json!;
        Assert.True(JsonNode.DeepEquals(offered["quality"], body["quality"]));
        Assert.True(JsonNode.DeepEquals(offered["languages"], body["languages"]));
        Assert.Equal(
            [(Wanted, ReleaseSending.Sent), ("Another release", ReleaseSending.NotSent)],
            (await ReadAsync(host, on)).Releases.Select(one => (one.Title, one.Sending)).OrderByDescending(one => one.Sending));

        // A browser with the old page can press once more.
        Assert.Equal(ReleaseDownloadOutcome.AlreadySent, (await DownloadAsync(host, on, list, Wanted)).Outcome);
        Assert.Single(host.Whisparr.Downloaded);
    }

    [Fact]
    public async Task TwoPressesAtOnceSendTheReleaseOnce()
    {
        await using var host = await WhisparrSyncHost.StartReadyAsync(held: true);
        host.Whisparr.Offers(Wanted);
        var list = await FoundAsync(host, OfTheScene);
        var taking = host.Whisparr.HoldBack(HttpMethod.Post, "release");

        var first = DownloadAsync(host, OfTheScene, list, Wanted);
        await taking.Asked;
        var second = await DownloadAsync(host, OfTheScene, list, Wanted);
        var meanwhile = (await ReadAsync(host, OfTheScene)).Releases[0].Sending;
        taking.Release();

        Assert.Equal((ReleaseDownloadOutcome.AlreadySent, ReleaseSending.Sending), (second.Outcome, meanwhile));
        Assert.Equal(ReleaseDownloadOutcome.Sent, (await first).Outcome);
        Assert.Single(host.Whisparr.Downloaded);
    }

    // The answer is kept with the list, so a new list would offer a release that is on its way.
    [Fact]
    public async Task ANewSearchWaitsForADownloadThatIsBeingSent()
    {
        await using var host = await WhisparrSyncHost.StartReadyAsync(held: true);
        host.Whisparr.Offers(Wanted);
        var list = await FoundAsync(host, OfTheScene);
        var taking = host.Whisparr.HoldBack(HttpMethod.Post, "release");
        var pressed = DownloadAsync(host, OfTheScene, list, Wanted);
        await taking.Asked;

        var meanwhile = await FoundAsync(host, OfTheScene);
        taking.Release();
        await pressed;

        Assert.Equal((list.SearchId, ReleaseSending.Sending), (meanwhile.SearchId, meanwhile.Releases[0].Sending));
        Assert.Equal(ReleaseSending.Sent, (await ReadAsync(host, OfTheScene)).Releases[0].Sending);
        Assert.NotEqual(list.SearchId, (await FoundAsync(host, OfTheScene)).SearchId);
    }

    // A new list would offer the first one again while it is on its way.
    [Fact]
    public async Task AReleaseThatWhisparrNoLongerHasDoesNotHideAnotherThatIsBeingSent()
    {
        await using var host = await WhisparrSyncHost.StartReadyAsync(held: true);
        host.Whisparr.Offers(Wanted);
        host.Whisparr.Offers("Another release");
        var list = await FoundAsync(host, OfTheScene);
        var taking = host.Whisparr.HoldBack(HttpMethod.Post, "release");
        var first = DownloadAsync(host, OfTheScene, list, Wanted);
        await taking.Asked;
        host.Whisparr.Answering = sent => sent.Is(HttpMethod.Post, "release")
            ? WhisparrDouble.Json(HttpStatusCode.NotFound, "{}")
            : null;

        var second = await DownloadAsync(host, OfTheScene, list, "Another release");
        var meanwhile = await FoundAsync(host, OfTheScene);
        taking.Release();
        await first;

        Assert.Equal(ReleaseDownloadOutcome.ListIsTooOld, second.Outcome);
        Assert.Equal(ReleaseSending.Sending, meanwhile.Releases.Single(one => one.Title == Wanted).Sending);
        Assert.Equal(
            ReleaseSending.Sent,
            (await ReadAsync(host, OfTheScene)).Releases.Single(one => one.Title == Wanted).Sending);
    }

    // A release of the old list would be sent with nothing in the new one to say so.
    [Fact]
    public async Task ADownloadThatANewSearchOvertakesIsNotSent()
    {
        await using var host = await WhisparrSyncHost.StartReadyAsync(held: true);
        host.Whisparr.Offers(Wanted);
        var list = await FoundAsync(host, OfTheScene);
        var checking = host.Whisparr.HoldBack(HttpMethod.Get, "exclusions");
        var pressed = DownloadAsync(host, OfTheScene, list, Wanted);
        await checking.Asked;

        var renewed = await FoundAsync(host, OfTheScene);
        checking.Release();

        Assert.NotEqual(list.SearchId, renewed.SearchId);
        Assert.Equal(ReleaseDownloadOutcome.ListIsTooOld, (await pressed).Outcome);
        Assert.Empty(host.Whisparr.Downloaded);
    }

    // The browser can leave while Whisparr gets the release. What was sent must be known to the next page.
    [Fact]
    public async Task ABrowserThatLeavesDoesNotHideThatTheReleaseWasSent()
    {
        await using var host = await WhisparrSyncHost.StartReadyAsync(held: true);
        host.Whisparr.Offers(Wanted);
        var list = await FoundAsync(host, OfTheScene);
        using var left = new CancellationTokenSource();
        var taking = host.Whisparr.HoldBack(HttpMethod.Post, "release");

        var pressed = host.RunRouteAsync(
            "scene/{coveId}/download-release",
            new { coveId = "1" },
            new { searchId = list.SearchId, releaseId = list.Releases[0].Id },
            left.Token);
        await taking.Asked;
        await left.CancelAsync();
        taking.Release();
        await pressed;

        Assert.Equal(ReleaseSending.Sent, (await ReadAsync(host, OfTheScene)).Releases[0].Sending);
    }

    [Theory]
    [InlineData(404, ReleaseDownloadOutcome.ListIsTooOld, RefusalKind.None, null)]
    [InlineData(409, ReleaseDownloadOutcome.CouldNotBeSent, RefusalKind.None, "No client at /data")]
    [InlineData(500, ReleaseDownloadOutcome.DownloadClientDidNotTakeIt, RefusalKind.None, "No client at /data")]
    [InlineData(400, ReleaseDownloadOutcome.Refused, RefusalKind.InstanceRefused, "No client at /data")]
    public async Task AReleaseThatWhisparrDidNotTakeCanBeChosenAgain(
        int status, ReleaseDownloadOutcome outcome, RefusalKind refusal, string? reason)
    {
        await using var host = await WhisparrSyncHost.StartReadyAsync(held: true);
        host.Whisparr.Offers(Wanted);
        var list = await FoundAsync(host, OfTheScene);
        host.Whisparr.Answering = sent => sent.Is(HttpMethod.Post, "release")
            ? WhisparrDouble.Said((HttpStatusCode)status, "No client at /data")
            : null;

        Assert.Equal(
            new ReleaseDownloadResult(outcome, refusal, reason), await DownloadAsync(host, OfTheScene, list, Wanted));

        var after = await ReadAsync(host, OfTheScene);
        Assert.Equal(
            outcome is ReleaseDownloadOutcome.ListIsTooOld
                ? (ReleaseSearchStage.None, null)
                : (ReleaseSearchStage.Found, ReleaseSending.NotSent),
            (after.Stage, after.Releases.Count == 0 ? (ReleaseSending?)null : after.Releases[0].Sending));
    }

    // Whisparr can name a folder of its own in the sentence.
    [Fact]
    public async Task WhisparrsSentenceIsOnlyForAnAccountThatMayReadFiles()
    {
        await using var host = await WhisparrSyncHost.StartReadyAsync(held: true);
        host.Whisparr.Offers(Wanted);
        var list = await FoundAsync(host, OfTheScene);
        host.Whisparr.Answering = sent => sent.Is(HttpMethod.Post, "release")
            ? WhisparrDouble.Said(HttpStatusCode.InternalServerError, "No client at /data")
            : null;
        host.Caller = WhisparrSyncHost.CallerHolding(Permissions.VideosRead, RoutePermissions.UseKey);

        Assert.Equal(
            new ReleaseDownloadResult(ReleaseDownloadOutcome.DownloadClientDidNotTakeIt, RefusalKind.None, null),
            await DownloadAsync(host, OfTheScene, list, Wanted));
    }

    // Whisparr can have sent it, and only the user can see that in its queue. So the user may press again.
    [Theory]
    [InlineData(0)]
    [InlineData(502)]
    [InlineData(504)]
    public async Task AReleaseWithNoAnswerIsNotConfirmedAndCanBeSentAgain(int status)
    {
        await using var host = await WhisparrSyncHost.StartReadyAsync(held: true);
        host.Whisparr.Offers(Wanted);
        var list = await FoundAsync(host, OfTheScene);
        host.Whisparr.Answering = sent => (sent.Is(HttpMethod.Post, "release"), status) switch
        {
            (true, 0) => WhisparrDouble.Lost(),
            (true, _) => WhisparrDouble.Json((HttpStatusCode)status, "{}"),
            _ => null,
        };

        Assert.Equal(ReleaseDownloadOutcome.NotConfirmed, (await DownloadAsync(host, OfTheScene, list, Wanted)).Outcome);
        Assert.Equal(ReleaseSending.NotConfirmed, (await ReadAsync(host, OfTheScene)).Releases[0].Sending);
        Assert.Single(host.Whisparr.Writes);

        host.Whisparr.Answering = null;
        Assert.Equal(ReleaseDownloadOutcome.Sent, (await DownloadAsync(host, OfTheScene, list, Wanted)).Outcome);
    }

    // The ids of a list count from the same number each time, so an old page would name another release.
    [Theory]
    [InlineData("anotherSearch")]
    [InlineData("noSearch")]
    [InlineData("noRelease")]
    [InlineData("expired")]
    public async Task AReleaseOfNoListIsNotSent(string named)
    {
        var clock = new MovableClock(DateTimeOffset.UtcNow);
        await using var host = await WhisparrSyncHost.StartReadyAsync(held: true, clock: clock);
        host.Whisparr.Offers(Wanted);
        var list = await FoundAsync(host, OfTheScene);
        if (named == "expired")
        {
            clock.Advance(TimeSpan.FromMinutes(25));
        }

        object body = named switch
        {
            "anotherSearch" => new { searchId = "another", releaseId = 0 },
            "noSearch" => new { },
            "noRelease" => new { searchId = list.SearchId, releaseId = 5 },
            _ => new { searchId = list.SearchId, releaseId = 0 },
        };
        var result = await host.PostAsync<ReleaseDownloadResult>(OfTheScene + "download-release", body);

        Assert.Equal(ReleaseDownloadOutcome.ListIsTooOld, result.Outcome);
        Assert.Empty(host.Whisparr.Writes);
    }

    // The user can do either while the list is open.
    [Theory]
    [InlineData(true, RefusalKind.DownloadsPaused)]
    [InlineData(false, RefusalKind.SceneIsExcluded)]
    public async Task NothingIsSentForAnExcludedSceneOrWhileDownloadsArePaused(bool paused, RefusalKind refusal)
    {
        await using var host = await WhisparrSyncHost.StartReadyAsync(held: true, monitored: false);
        host.Whisparr.Offers(Wanted);
        var list = await FoundAsync(host, OfTheScene);
        if (paused)
        {
            await host.PostAsync<DownloadsPauseResult>("downloads/pause");
        }
        else
        {
            host.Whisparr.Excludes(ExampleLibrary.OwnedScene);
        }

        Assert.Equal(
            new ReleaseDownloadResult(ReleaseDownloadOutcome.Refused, refusal, null),
            await DownloadAsync(host, OfTheScene, list, Wanted));
        Assert.Empty(host.Whisparr.Downloaded);
    }

    private static int IdOf(WhisparrSyncHost host, string scene)
        => host.Whisparr.SceneRow(scene)["id"]!.GetValue<int>();

    private static async Task<FoundReleasesView> FoundAsync(WhisparrSyncHost host, string on)
    {
        await host.PostAsync<ReleaseSearchStarted>(on + "find-releases");
        await host.RunJobsAsync();
        return await ReadAsync(host, on);
    }

    private static Task<FoundReleasesView> ReadAsync(WhisparrSyncHost host, string on)
        => host.GetAsync<FoundReleasesView>(on + "releases");

    private static Task<ReleaseDownloadResult> DownloadAsync(
        WhisparrSyncHost host, string on, FoundReleasesView list, string title)
        => host.PostAsync<ReleaseDownloadResult>(
            on + "download-release",
            new { searchId = list.SearchId, releaseId = list.Releases.Single(one => one.Title == title).Id });
}
