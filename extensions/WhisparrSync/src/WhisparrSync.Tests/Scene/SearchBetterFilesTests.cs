using System.Net;
using System.Text.Json.Nodes;
using Cove.Core.Auth;
using Cove.Core.Entities;
using Cove.Core.Interfaces;
using WhisparrSync.Api;
using WhisparrSync.Contracts;
using WhisparrSync.Tests.TestSupport;

namespace WhisparrSync.Tests.Scene;

// Whisparr takes the search for any scene it has, so what must not be searched is left out here.
public sealed class SearchBetterFilesTests
{
    private const string WhyRefused = " The reason is in Whisparr's System → Log Files.";

    [Fact]
    public async Task EachSceneIsCountedOnceAndOnlyTheOneThatCanGetBetterIsSearched()
    {
        await using var host = await StartAsync();
        var improvable = await BelowTheCutoffAsync(host, 1);
        var done = await HeldAsync(host, 2, belowTheCutoff: false);
        var noFile = await HeldAsync(host, 3, belowTheCutoff: null);
        var notHeld = await host.Library.SceneAsync(SceneId(4));
        var noUpgrades = await BelowTheCutoffAsync(host, 5);
        host.Whisparr.SceneRow(SceneId(5))["qualityProfileId"] = ProfileWithoutUpgrades(host);
        var excluded = await BelowTheCutoffAsync(host, 6);
        host.Whisparr.Excludes(SceneId(6));
        var unnamed = await host.Library.SceneAsync();
        var hidden = await BelowTheCutoffAsync(host, 7);
        host.Caller = WhisparrSyncHost.CallerHolding(RoutePermissions.UseKey, Permissions.VideosRead);
        host.Authorization.Denied.Add((EntityKinds.Video, hidden));

        var (ran, _) = await RunAsync(
            host, [improvable, done, noFile, notHeld, noUpgrades, excluded, unnamed, hidden, improvable]);

        var search = Assert.Single(host.Whisparr.Writes);
        Assert.Equal(
            ("POST command", "MoviesSearch", $"[{host.Whisparr.SceneRow(SceneId(1))["id"]}]"),
            (search.ToString(), search.Json!["name"]!.GetValue<string>(), search.Json["movieIds"]!.ToJsonString()));
        Assert.False(host.Whisparr.SceneRow(SceneId(1))["monitored"]!.GetValue<bool>());
        Assert.Equal(
            "Whisparr is searching for 1 scene. 1 already at the wanted quality, 6 skipped (1 with a quality profile "
                + "that allows no upgrades, 1 in Whisparr without a file, 1 excluded, 1 not in Whisparr, "
                + "1 with no StashDB ID, 1 with no access for your Cove account).",
            Assert.Single(ran.Summaries));
        Assert.Equal(
            [
                WhisparrSyncHost.Unit(improvable, JobUnitOutcome.Succeeded),
                WhisparrSyncHost.Unit(done, JobUnitOutcome.Succeeded, RefusalKind.FileIsAtTheWantedQuality),
                WhisparrSyncHost.Unit(noFile, JobUnitOutcome.Skipped, RefusalKind.WhisparrHasNoFileForScene),
                WhisparrSyncHost.Unit(notHeld, JobUnitOutcome.Skipped, RefusalKind.WhisparrHasNoEntryForScene),
                WhisparrSyncHost.Unit(noUpgrades, JobUnitOutcome.Skipped, RefusalKind.QualityProfileAllowsNoUpgrades),
                WhisparrSyncHost.Unit(excluded, JobUnitOutcome.Skipped, RefusalKind.SceneIsExcluded),
                WhisparrSyncHost.Unit(unnamed, JobUnitOutcome.Skipped, RefusalKind.NoIdentityInThisNamespace),
                WhisparrSyncHost.Unit(hidden, JobUnitOutcome.Skipped, RefusalKind.CallerMayNotReachThisEntity),
            ],
            ran.Units);
    }

    // The movie has the ID of a scene that Whisparr could search.
    [Fact]
    public async Task AMovieIsNotSearchedAndIsCountedAsAMovie()
    {
        await using var host = await StartAsync();
        var scene = await BelowTheCutoffAsync(host, 1);
        await BelowTheCutoffAsync(host, 2);
        var movie = await host.TakeMovieAsync(host.Whisparr.HoldsMovie());
        await host.GiveSceneIdAsync(movie, SceneId(2));

        var (ran, _) = await RunAsync(host, [scene, movie]);

        Assert.Equal(
            $"[{host.Whisparr.SceneRow(SceneId(1))["id"]}]",
            Assert.Single(host.Whisparr.Writes).Json!["movieIds"]!.ToJsonString());
        Assert.Equal("Whisparr is searching for 1 scene. 1 skipped (movie).", Assert.Single(ran.Summaries));
    }

    // Read as "at the wanted quality", the line would state what Whisparr did not say.
    [Theory]
    [InlineData("qualityCutoffNotMet")]
    [InlineData("hasFile")]
    [InlineData("upgradeAllowed")]
    [InlineData("qualityProfileId")]
    public async Task ASceneWhisparrDoesNotSayEnoughAboutIsNotSearchedAndHasNoAnswer(string missing)
    {
        await using var host = await StartAsync();
        var scene = await BelowTheCutoffAsync(host, 1);
        var row = host.Whisparr.SceneRow(SceneId(1));
        row["movieFile"]!.AsObject().Remove(missing);
        row.Remove(missing);
        foreach (var profile in host.Whisparr.QualityProfiles.OfType<JsonObject>())
        {
            profile.Remove(missing);
        }

        var (ran, status) = await RunAsync(host, [scene]);

        Assert.Empty(host.Whisparr.Writes);
        Assert.Equal("0 scenes searched, 1 not confirmed by Whisparr.", Assert.Single(ran.Summaries));
        Assert.Equal(BulkJobState.Failed, status.Status);
        Assert.Equal(
            WhisparrSyncHost.Unit(scene, JobUnitOutcome.Failed, RefusalKind.DidNotReachWhisparr), Assert.Single(ran.Units));
    }

    [Fact]
    public async Task AProfileListThatIsLostOnceIsReadAgainForTheNextScene()
    {
        await using var host = await StartAsync();
        int[] scenes = [await BelowTheCutoffAsync(host, 1), await BelowTheCutoffAsync(host, 2), await BelowTheCutoffAsync(host, 3)];
        var asked = 0;
        host.Whisparr.Answering = sent =>
            sent.Is(HttpMethod.Get, "qualityprofile") && asked++ == 0 ? WhisparrDouble.Error() : null;

        var (ran, _) = await RunAsync(host, scenes);

        Assert.Equal(2, asked);
        Assert.Equal(
            "Whisparr is searching for 2 scenes. 1 not confirmed by Whisparr.", Assert.Single(ran.Summaries));
        Assert.Single(host.Whisparr.Requests, sent => sent.Is(HttpMethod.Get, "exclusions"));
    }

    [Fact]
    public async Task ARunStopsWhereTheProfilesAreNeverRead()
    {
        await using var host = await StartAsync();
        var scenes = new List<int>();
        for (var number = 1; number <= 5; number++)
        {
            scenes.Add(await BelowTheCutoffAsync(host, number));
        }

        host.Whisparr.LosesTheConnectionOn(HttpMethod.Get, "qualityprofile");

        var (ran, status) = await RunAsync(host, [.. scenes]);

        Assert.Equal(3, ran.Units.Count(unit => unit.Outcome == JobUnitOutcome.Failed));
        Assert.Equal(
            "0 scenes searched, 3 not confirmed by Whisparr, then Whisparr stopped answering. Check that Whisparr is "
                + "running.",
            Assert.Single(ran.Summaries));
        Assert.Equal(BulkJobState.Failed, status.Status);
        Assert.DoesNotContain(host.Whisparr.Requests, sent => sent.Is(HttpMethod.Get, "exclusions"));
    }

    [Fact]
    public async Task APauseInTheMiddleOfARunSendsNoSearchAfterIt()
    {
        await using var host = await StartAsync();
        host.Whisparr.HoldsIndexer("Harbour Index");
        int[] scenes = [await BelowTheCutoffAsync(host, 1), await BelowTheCutoffAsync(host, 2), await BelowTheCutoffAsync(host, 3)];
        var paused = false;
        host.Whisparr.Arriving = async sent =>
        {
            if (!paused && sent.ToString() == "POST command")
            {
                paused = true;
                await host.PostAsync<DownloadsPauseResult>("downloads/pause");
            }
        };

        var (ran, _) = await RunAsync(host, scenes);

        Assert.Single(host.Whisparr.Writes, sent => sent.Is(HttpMethod.Post, "command"));
        Assert.Equal(
            "Whisparr is searching for 1 scene. 2 skipped (downloads are paused).", Assert.Single(ran.Summaries));
    }

    [Fact]
    public async Task ASelectionThatIsGoodEnoughIsDoneAndNotSkipped()
    {
        await using var host = await StartAsync();
        int[] scenes = [await HeldAsync(host, 1, belowTheCutoff: false), await HeldAsync(host, 2, belowTheCutoff: false)];

        var (ran, _) = await RunAsync(host, scenes);

        Assert.Equal("Nothing was searched. 2 scenes already at the wanted quality.", Assert.Single(ran.Summaries));
        Assert.All(ran.Units, unit => Assert.Equal(JobUnitOutcome.Succeeded, unit.Outcome));
    }

    [Fact]
    public async Task ASearchWhisparrRefusesIsCountedApart()
    {
        await using var host = await StartAsync();
        int[] scenes = [await BelowTheCutoffAsync(host, 1), await HeldAsync(host, 2, belowTheCutoff: false)];
        host.Whisparr.Answering = sent => sent.Is(HttpMethod.Post, "command")
            ? WhisparrDouble.Json(HttpStatusCode.BadRequest, "{}")
            : null;

        var (ran, _) = await RunAsync(host, scenes);

        Assert.Equal(
            "Nothing was searched. 1 scene already at the wanted quality, 1 refused by Whisparr." + WhyRefused,
            Assert.Single(ran.Summaries));
    }

    // Every profile takes a better file, and no scene of Whisparr is monitored.
    private static async Task<WhisparrSyncHost> StartAsync()
    {
        var host = await ExampleLibrary.StartAsync(held: false);
        host.Whisparr.TakesBetterFiles();
        return host;
    }

    private static int ProfileWithoutUpgrades(WhisparrSyncHost host)
    {
        var profile = host.Whisparr.HoldsQualityProfile("First one found");
        profile["upgradeAllowed"] = false;
        return profile["id"]!.GetValue<int>();
    }

    private static Task<int> BelowTheCutoffAsync(WhisparrSyncHost host, int number)
        => HeldAsync(host, number, belowTheCutoff: true);

    // Null is a scene without a file.
    private static Task<int> HeldAsync(WhisparrSyncHost host, int number, bool? belowTheCutoff)
    {
        var row = host.Whisparr.Holds(host.Whisparr.Knows(SceneId(number)), monitored: false);
        if (belowTheCutoff is { } below)
        {
            host.Whisparr.HoldsFileBelowTheCutoff(row, below);
        }

        return host.Library.SceneAsync(SceneId(number));
    }

    private static string SceneId(int number) => $"44444444-4444-4444-8444-44444444444{number}";

    private static async Task<(RecordingJobProgress Ran, BulkJobStatus Status)> RunAsync(
        WhisparrSyncHost host, int[] scenes)
    {
        var jobId = await PressAsync(host, "searchBetterFiles", scenes);
        host.Whisparr.Forget();
        var ran = await host.RunJobsAsync();
        return (ran, await StatusAsync(host, jobId));
    }

    private static async Task<string> PressAsync(WhisparrSyncHost host, string verb, int[] scenes)
        => (await host.PostAsync<JobEnqueued>("scenes/batch", new { entityType = "video", verb, coveIds = scenes })).JobId;

    private static Task<BulkJobStatus> StatusAsync(WhisparrSyncHost host, string jobId)
        => host.GetAsync<BulkJobStatus>("job-status/" + jobId);
}
