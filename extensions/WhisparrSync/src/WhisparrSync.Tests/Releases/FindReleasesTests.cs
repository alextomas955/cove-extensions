using System.Net;
using System.Text.Json.Nodes;
using Cove.Core.Auth;
using Cove.Core.Entities;
using Cove.Core.Interfaces;
using WhisparrSync.Api;
using WhisparrSync.Contracts;
using WhisparrSync.Tests.TestSupport;

namespace WhisparrSync.Tests.Releases;

public sealed class FindReleasesTests
{
    private const string OfTheScene = "scene/1/";

    private const string OfTheMissing = $"entity/studio/1/missing/{ExampleLibrary.OtherScene}/";

    private const string NoEntry = "Unknown Movie. Unable to match to correct movie using release title.";

    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    [Theory]
    [InlineData(OfTheScene, "Owned Scene")]
    [InlineData(OfTheMissing, "Other Scene")]
    public async Task WhatWhisparrFoundIsShownWithTheBestMatchesFirstAndNothingIsDownloaded(string on, string title)
    {
        await using var host = await WhisparrSyncHost.StartReadyAsync(held: true, monitored: false);
        host.Whisparr.Offers("Glass Kites 1080p", refusedFor: NoEntry);
        host.Whisparr.Offers($"Example Studio - {title} [02.08.2018]", null, NoEntry, "Not enough seeders: 0");
        host.Whisparr.Offers($"Example Studio - {title} [2020-01-01]");

        Assert.Equal(ReleaseSearchStage.None, (await ReadAsync(host, on)).Stage);
        Assert.Equal(RefusalKind.None, await FindAsync(host, on));
        var waiting = await ReadAsync(host, on);
        await host.RunJobsAsync();
        var found = await ReadAsync(host, on);

        Assert.Equal((ReleaseSearchStage.Waiting, title), (waiting.Stage, waiting.Scene?.Title));
        Assert.Equal(ReleaseSearchStage.Found, found.Stage);
        Assert.Equivalent(
            new FoundRelease(
                2,
                $"Example Studio - {title} [2020-01-01]",
                "Example indexer",
                1_500_000_000,
                new DateTimeOffset(2024, 3, 13, 8, 0, 0, TimeSpan.Zero),
                "WEBDL-1080p",
                12,
                3,
                FromUsenet: false,
                ReleaseMatch.Likely,
                [ReleaseFact.Title, ReleaseFact.Studio, ReleaseFact.Date],
                OtherDate: null,
                MatchedToAnotherScene: false,
                Rejections: [],
                ReleaseSending.NotSent,
                PageUrl: null,
                DownloadedAt: null,
                DownloadFailed: false),
            found.Releases[0],
            strict: true);
        Assert.Equal(
            [(ReleaseMatch.Possible, "02.08.2018", 2), (ReleaseMatch.Other, null, 1)],
            found.Releases.Skip(1).Select(release => (release.Match, release.OtherDate, release.Rejections.Count)));
        Assert.Equal(
            (title, "Example Studio", new DateOnly(2020, 1, 1), false),
            (found.Scene!.Title, found.Scene.Studio, found.Scene.ReleasedOn, found.Scene.HasFile));
        Assert.Single(host.Whisparr.Requests, AsksTheIndexers);
        Assert.Empty(host.Whisparr.Writes);
    }

    [Fact]
    public async Task AReleaseOfUsenetSaysSoAndHasNoSeeders()
    {
        await using var host = await WhisparrSyncHost.StartReadyAsync(held: true);
        var release = host.Whisparr.Offers("Example Studio - Owned Scene");
        release["protocol"] = "usenet";
        release.Remove("seeders");
        release.Remove("leechers");
        await FindAsync(host, OfTheScene);
        await host.RunJobsAsync();

        var shown = Assert.Single((await ReadAsync(host, OfTheScene)).Releases);

        Assert.Equal((true, null, null), (shown.FromUsenet, shown.Seeders, shown.Leechers));
    }

    [Fact]
    public async Task ASceneIsShownWithItsPictureLengthPageAndFile()
    {
        await using var host = await WhisparrSyncHost.StartReadyAsync(held: true);
        var scene = host.Whisparr.SceneRow(ExampleLibrary.OwnedScene);
        host.Whisparr.HoldsFile(scene, scene["path"] + "/scene.mp4", size: 1_200_000_000);
        scene["movieFile"]!["quality"]!["quality"]!["name"] = "WEBDL-720p";
        scene["runtime"] = 34;
        scene["images"] = new JsonArray(new JsonObject
        {
            ["coverType"] = "screenshot",
            ["url"] = "/MediaCover/1/screenshot.jpg",
            ["remoteUrl"] = "https://pictures.example/owned.jpg",
        });
        await FindAsync(host, OfTheScene);

        var shown = (await ReadAsync(host, OfTheScene)).Scene!;

        Assert.Equal(
            (true, "WEBDL-720p", 1_200_000_000L, "https://pictures.example/owned.jpg", 34),
            (shown.HasFile, shown.FileQuality, shown.FileSizeBytes, shown.CoverUrl, shown.Minutes));
        Assert.Equal(
            ($"https://stashdb.org/scenes/{ExampleLibrary.OwnedScene}", "StashDB"), (shown.Url, shown.SourceName));
    }

    // Whisparr gives a length of 0 for a scene whose length is not known.
    [Fact]
    public async Task ASceneWithoutTheseFactsHasNoneOfThem()
    {
        await using var host = await WhisparrSyncHost.StartReadyAsync(held: true);
        var scene = host.Whisparr.SceneRow(ExampleLibrary.OtherScene);
        scene["runtime"] = 0;
        scene["images"] = new JsonArray();
        await FindAsync(host, OfTheMissing);

        var shown = (await ReadAsync(host, OfTheMissing)).Scene!;

        Assert.Equal(
            (false, null, null, null, null),
            (shown.HasFile, shown.FileQuality, shown.FileSizeBytes, shown.CoverUrl, shown.Minutes));
    }

    [Theory]
    [InlineData("https://tracker.example/forum/viewtopic.php?t=12", true)]
    [InlineData("http://tracker.example/torrent/12", true)]
    [InlineData("https://tracker.example/details?id=12&passkey=abc", false)]
    [InlineData("https://tracker.example/details?id=12&ApiKey=abc", false)]
    [InlineData("https://usenet.example/getnzb/12.nzb?i=4&r=abc", false)]
    [InlineData("https://user:word@tracker.example/torrent/12", false)]
    [InlineData("magnet:?xt=urn:btih:abc", false)]
    [InlineData("javascript:alert(1)", false)]
    [InlineData("/torrent/12", false)]
    [InlineData("", false)]
    public async Task APageIsLinkedOnlyWhereItsAddressIsSafeToShow(string address, bool isShown)
    {
        await using var host = await WhisparrSyncHost.StartReadyAsync(held: true);
        host.Whisparr.Offers("Example Studio - Owned Scene")["infoUrl"] = address;
        await FindAsync(host, OfTheScene);
        await host.RunJobsAsync();

        var shown = Assert.Single((await ReadAsync(host, OfTheScene)).Releases);

        Assert.Equal(isShown ? address : null, shown.PageUrl);
    }

    [Theory]
    [InlineData(null, false)]
    [InlineData("2024-03-20T10:00:00Z", true)]
    public async Task AReleaseThatWasDownloadedBeforeSaysWhenAndWhetherItFailed(string? failed, bool hasFailed)
    {
        await using var host = await WhisparrSyncHost.StartReadyAsync(held: true);
        host.Whisparr.Offers("Example Studio - Owned Scene")["history"] = new JsonObject
        {
            ["grabbed"] = "2024-03-20T09:00:00Z",
            ["failed"] = failed,
        };
        await FindAsync(host, OfTheScene);
        await host.RunJobsAsync();

        var shown = Assert.Single((await ReadAsync(host, OfTheScene)).Releases);

        Assert.Equal(
            (new DateTimeOffset(2024, 3, 20, 9, 0, 0, TimeSpan.Zero), hasFailed),
            (shown.DownloadedAt, shown.DownloadFailed));
    }

    [Fact]
    public async Task ASearchThatEndsWhileItIsReadShowsWhatItFound()
    {
        await using var host = await WhisparrSyncHost.StartReadyAsync(held: true);
        host.Whisparr.Offers("Example Studio - Owned Scene");
        await FindAsync(host, OfTheScene);

        host.Jobs.EndsAsItIsRead = true;

        Assert.Equal(ReleaseSearchStage.Found, (await ReadAsync(host, OfTheScene)).Stage);
    }

    // The guid that Whisparr gives can be a download address with the key of the indexer in it.
    [Fact]
    public async Task TheKeyOfAnIndexerDoesNotReachTheBrowser()
    {
        await using var host = await StartFoundAsync();

        var answer = await host.Http.GetStringAsync(host.Route(OfTheScene + "releases"), Ct);

        Assert.Contains("Example Studio - Owned Scene", answer, StringComparison.Ordinal);
        Assert.DoesNotContain(WhisparrDouble.IndexerKey, answer, StringComparison.Ordinal);
        Assert.DoesNotContain("indexer.example", answer, StringComparison.Ordinal);
    }

    // Each search asks every indexer, and an indexer can lock out an account that asks often.
    [Fact]
    public async Task ASecondPressWhileTheSearchWaitsStartsNoSecondSearch()
    {
        await using var host = await WhisparrSyncHost.StartReadyAsync(held: true);

        await FindAsync(host, OfTheScene);
        await FindAsync(host, OfTheScene);
        await FindAsync(host, OfTheMissing);

        Assert.Equal(2, host.Jobs.Enqueued.Count);
        Assert.All(host.Jobs.Enqueued, job => Assert.False(job.Exclusive));
    }

    [Fact]
    public async Task ANewSearchDropsTheListOfTheLastOne()
    {
        await using var host = await StartFoundAsync();
        var first = await ReadAsync(host, OfTheScene);

        await FindAsync(host, OfTheScene);
        var waiting = await ReadAsync(host, OfTheScene);
        await host.RunJobsAsync();
        var second = await ReadAsync(host, OfTheScene);

        Assert.Equal((ReleaseSearchStage.Waiting, 0), (waiting.Stage, waiting.Releases.Count));
        Assert.Equal(ReleaseSearchStage.Found, second.Stage);
        Assert.NotEqual(first.SearchId, second.SearchId);
    }

    [Theory]
    [InlineData(OfTheScene, ExampleLibrary.OwnedScene)]
    [InlineData(OfTheMissing, ExampleLibrary.OtherScene)]
    public async Task AnExcludedSceneIsNotSearchedFor(string on, string scene)
    {
        await using var host = await WhisparrSyncHost.StartReadyAsync(held: true, monitored: false);
        host.Whisparr.Excludes(scene);

        Assert.Equal(RefusalKind.SceneIsExcluded, await FindAsync(host, on));
        Assert.Empty(host.Jobs.Enqueued);
    }

    [Fact]
    public async Task NothingIsSearchedWhileDownloadsArePaused()
    {
        await using var host = await WhisparrSyncHost.StartReadyAsync(held: true);
        await FindAsync(host, OfTheScene);
        await host.PostAsync<DownloadsPauseResult>("downloads/pause");

        Assert.Equal(RefusalKind.DownloadsPaused, await FindAsync(host, OfTheMissing));

        // The search that waits stops too.
        await host.RunJobsAsync();
        host.AssertFailed(
            "Downloads are paused, so nothing was searched. Resume them in Settings → Extensions → Whisparr Sync.");
        var view = await ReadAsync(host, OfTheScene);
        Assert.Equal((ReleaseSearchStage.Failed, RefusalKind.DownloadsPaused), (view.Stage, view.Refusal));
        Assert.DoesNotContain(host.Whisparr.Requests, AsksTheIndexers);
    }

    // The account that pressed may not be the one that pauses while the search waits.
    [Theory]
    [InlineData(OfTheScene)]
    [InlineData(OfTheMissing)]
    public async Task AnAccountThatCannotResumeTheDownloadsIsToldToAsk(string on)
    {
        await using var host = await WhisparrSyncHost.StartReadyAsync(held: true);
        var whoPauses = host.Caller;
        host.Caller = WhisparrSyncHost.CallerHolding(
            Permissions.StudiosRead, Permissions.VideosRead, RoutePermissions.UseKey);
        await FindAsync(host, on);
        host.Caller = whoPauses;
        await host.PostAsync<DownloadsPauseResult>("downloads/pause");

        await host.RunJobsAsync();

        host.AssertFailed(
            "Downloads are paused, so nothing was searched. Ask someone who can change the Whisparr Sync settings to "
                + "resume them.");
    }

    [Theory]
    [InlineData("Owned Scene", "[Whisparr Sync] Find releases: \"Owned Scene\"")]
    [InlineData("", "[Whisparr Sync] Find releases for a scene")]
    public async Task TheJobIsNamedForTheSceneWhereItHasATitle(string title, string named)
    {
        await using var host = await WhisparrSyncHost.StartReadyAsync(held: true);
        host.Whisparr.SceneRow(ExampleLibrary.OwnedScene)["title"] = title;

        await FindAsync(host, OfTheScene);

        Assert.Equal(named, Assert.Single(host.Jobs.Enqueued).Description);
    }

    // The studio, the title and the date make a release likely. Another date leaves it possible.
    [Theory]
    [InlineData(2, 1, 2, "5 releases found: 2 likely, 1 possible.")]
    [InlineData(1, 0, 0, "1 release found: 1 likely.")]
    [InlineData(0, 2, 1, "3 releases found: 2 possible.")]
    [InlineData(0, 0, 3, "3 releases found, but no match for this scene.")]
    [InlineData(0, 0, 1, "1 release found, but no match for this scene.")]
    [InlineData(0, 0, 0, "No releases found.")]
    public async Task TheJobSaysHowManyOfTheReleasesFit(int likely, int possible, int others, string said)
    {
        await using var host = await WhisparrSyncHost.StartReadyAsync(held: true);
        string[] titles =
        [
            .. Enumerable.Repeat("Example Studio - Owned Scene [2020-01-01]", likely),
            .. Enumerable.Repeat("Example Studio - Owned Scene [02.08.2018]", possible),
            .. Enumerable.Repeat("Glass Kites 1080p", others),
        ];
        foreach (var title in titles)
        {
            host.Whisparr.Offers(title);
        }

        await FindAsync(host, OfTheScene);

        Assert.Equal(said, Assert.Single((await host.RunJobsAsync()).Summaries));
    }

    [Fact]
    public async Task ASceneThatWhisparrDoesNotHaveIsAddedUnmonitoredOnlyWhereTheUserSaysSo()
    {
        await using var host = await WhisparrSyncHost.StartReadyAsync(held: false);
        host.Whisparr.Offers("Example Studio - Other Scene");

        Assert.Equal(RefusalKind.WhisparrHasNoEntryForScene, await FindAsync(host, OfTheMissing));
        Assert.Empty(host.Whisparr.Writes);
        Assert.Empty(host.Jobs.Enqueued);

        Assert.Equal(RefusalKind.None, await FindAsync(host, OfTheMissing, "?add=true"));
        await host.RunJobsAsync();

        Assert.Equal("POST movie", Assert.Single(host.Whisparr.Writes).ToString());
        Assert.False(host.Whisparr.SceneRow(ExampleLibrary.OtherScene)["monitored"]!.GetValue<bool>());
        Assert.Equal(ReleaseMatch.Likely, Assert.Single((await ReadAsync(host, OfTheMissing)).Releases).Match);
    }

    // An answer that is no list says nothing about what Whisparr has, so nothing is added.
    [Theory]
    [InlineData("error", RefusalKind.InstanceRefused)]
    [InlineData("lost", RefusalKind.DidNotReachWhisparr)]
    [InlineData("page", RefusalKind.InstanceRefused)]
    public async Task ASceneThatCannotBeReadIsNotAdded(string answer, RefusalKind refusal)
    {
        await using var host = await WhisparrSyncHost.StartReadyAsync(held: false);
        host.Whisparr.Answering = sent => (sent.Is(HttpMethod.Get, "movie"), answer) switch
        {
            (true, "error") => WhisparrDouble.Error(),
            (true, "lost") => WhisparrDouble.Lost(),
            (true, _) => WhisparrDouble.Json(HttpStatusCode.OK, "<html></html>"),
            _ => null,
        };

        Assert.Equal(refusal, await FindAsync(host, OfTheMissing, "?add=true"));
        Assert.Empty(host.Whisparr.Writes);
    }

    [Theory]
    [InlineData("error", RefusalKind.InstanceRefused, "Nothing was searched. Whisparr refused the request.")]
    [InlineData("lost", RefusalKind.DidNotReachWhisparr, "Nothing was searched. Cove could not reach Whisparr.")]
    public async Task ASearchThatWhisparrDidNotAnswerSaysSoAndIsNotSentAgain(
        string answer, RefusalKind refusal, string said)
    {
        await using var host = await WhisparrSyncHost.StartReadyAsync(held: true);
        host.Whisparr.Answering = sent => (AsksTheIndexers(sent), answer) switch
        {
            (true, "lost") => WhisparrDouble.Lost(),
            (true, _) => WhisparrDouble.Error(),
            _ => null,
        };

        await FindAsync(host, OfTheScene);
        await host.RunJobsAsync();

        var view = await ReadAsync(host, OfTheScene);
        Assert.Equal((ReleaseSearchStage.Failed, refusal), (view.Stage, view.Refusal));
        Assert.Equal("Owned Scene", view.Scene?.Title);
        Assert.StartsWith(said, host.LastJob.Error, StringComparison.Ordinal);
        Assert.Single(host.Whisparr.Requests, AsksTheIndexers);
    }

    // The setup is checked again as the job starts, and the job then ends before it searches.
    [Fact]
    public async Task AJobThatEndsBeforeItSearchesHasFailedAndWasNotStopped()
    {
        await using var host = await WhisparrSyncHost.StartReadyAsync(held: true);
        await FindAsync(host, OfTheScene);

        host.Jobs.Holds(host.LastJob with { Status = JobStatus.Failed });

        var view = await ReadAsync(host, OfTheScene);
        Assert.Equal((ReleaseSearchStage.Failed, RefusalKind.None), (view.Stage, view.Refusal));
    }

    [Fact]
    public async Task ASearchThatIsCancelledInTheJobListIsStopped()
    {
        await using var host = await WhisparrSyncHost.StartReadyAsync(held: true);
        await FindAsync(host, OfTheScene);

        host.Jobs.Cancel(host.LastJob.Id);

        Assert.Equal(ReleaseSearchStage.Stopped, (await ReadAsync(host, OfTheScene)).Stage);
        await FindAsync(host, OfTheScene);
        Assert.Equal(ReleaseSearchStage.Waiting, (await ReadAsync(host, OfTheScene)).Stage);
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public async Task AnEmptyListSaysWhetherAnyIndexerCouldBeAsked(bool mayBeAsked)
    {
        await using var host = await WhisparrSyncHost.StartReadyAsync(held: true);
        host.Whisparr.HoldsIndexer("Example indexer")["enableInteractiveSearch"] = mayBeAsked;
        await FindAsync(host, OfTheScene);
        await host.RunJobsAsync();

        var view = await ReadAsync(host, OfTheScene);

        Assert.Equal((ReleaseSearchStage.Found, 0), (view.Stage, view.Releases.Count));
        Assert.NotNull(view.SearchedAt);
        Assert.Equal(!mayBeAsked, view.NoIndexerToAsk);
    }

    // Another job can run for hours.
    [Fact]
    public async Task ASearchThatWaitsLongerThanAListIsKeptStillRuns()
    {
        var clock = new MovableClock(DateTimeOffset.UtcNow);
        await using var host = await WhisparrSyncHost.StartReadyAsync(held: true, clock: clock);
        host.Whisparr.Offers("Example Studio - Owned Scene");
        await FindAsync(host, OfTheScene);

        clock.Advance(TimeSpan.FromHours(5));

        Assert.Equal(ReleaseSearchStage.Waiting, (await ReadAsync(host, OfTheScene)).Stage);
        await host.RunJobsAsync();
        Assert.Equal(ReleaseSearchStage.Found, (await ReadAsync(host, OfTheScene)).Stage);
    }

    [Fact]
    public async Task AListIsDroppedBeforeWhisparrForgetsItsOwn()
    {
        var clock = new MovableClock(DateTimeOffset.UtcNow);
        await using var host = await StartFoundAsync(clock);

        clock.Advance(TimeSpan.FromMinutes(24));
        Assert.Equal(ReleaseSearchStage.Found, (await ReadAsync(host, OfTheScene)).Stage);

        clock.Advance(TimeSpan.FromMinutes(1));
        Assert.Equal(ReleaseSearchStage.None, (await ReadAsync(host, OfTheScene)).Stage);
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public async Task AListOnTheMissingTabSaysThatTheLibraryMayHaveTheScene(bool maySeeTheVideo)
    {
        const string Hash = "00c5e1a2b3d4f607";
        await using var host = await WhisparrSyncHost.StartReadyAsync(held: true);
        host.Whisparr.SceneHashes[ExampleLibrary.OtherScene] = [("OSHASH", Hash, 1800)];
        var video = await host.Library.SceneAsync();
        await host.Library.HashedFileAsync(video, "oshash", Hash);
        await FindAsync(host, OfTheMissing);
        await host.RunJobsAsync();
        if (!maySeeTheVideo)
        {
            host.Authorization.Denied.Add((EntityKinds.Video, video));
            host.Caller = WhisparrSyncHost.CallerHolding(
                Permissions.StudiosRead, Permissions.VideosRead, RoutePermissions.UseKey);
        }

        var view = await ReadAsync(host, OfTheMissing);

        Assert.True(view.LibraryMayHaveScene);
        Assert.Equal(maySeeTheVideo ? video : null, view.OwnedCopy?.VideoId);
    }

    private static async Task<WhisparrSyncHost> StartFoundAsync(TimeProvider? clock = null)
    {
        var host = await WhisparrSyncHost.StartReadyAsync(held: true, clock: clock);
        host.Whisparr.Offers("Example Studio - Owned Scene");
        await FindAsync(host, OfTheScene);
        await host.RunJobsAsync();
        return host;
    }

    private static bool AsksTheIndexers(SentRequest sent) => sent.Is(HttpMethod.Get, "release");

    private static async Task<RefusalKind> FindAsync(WhisparrSyncHost host, string on, string query = "")
        => (await host.PostAsync<ReleaseSearchStarted>(on + "find-releases" + query)).Refusal.Kind;

    private static Task<FoundReleasesView> ReadAsync(WhisparrSyncHost host, string on)
        => host.GetAsync<FoundReleasesView>(on + "releases");
}
