using System.Net;
using Cove.Core.Auth;
using Cove.Core.Entities;
using Cove.Core.Interfaces;
using WhisparrSync.Api;
using WhisparrSync.Contracts;
using WhisparrSync.Tests.TestSupport;

namespace WhisparrSync.Tests.Missing;

// Cove counts a scene as owned by the identifier on its video. A video without one is found by the
// hash of its file, so Whisparr does not download it again.
public sealed class OwnedCopyTests
{
    private const string Scene = ExampleLibrary.OtherScene;

    private const string Hash = "00c5e1a2b3d4f607";

    private const string WithoutZeros = "c5e1a2b3d4f607";

    private const string Skipped = "1 skipped because you may already have it. To see the video, select";

    private const string NotSent = "against your library, because StashDB did not send the file fingerprints.";

    [Theory]
    [InlineData("monitor")]
    [InlineData("search")]
    public async Task APressForASceneWhoseFileIsInTheLibraryStopsAndNamesTheVideo(string verb)
    {
        await using var host = await StartAsync("OSHASH", Hash);
        var video = await host.Library.SceneAsync();
        await host.Library.HashedFileAsync(video, "oshash", Hash);

        var result = await ActAsync(host, verb);

        Assert.Equal(
            Stopped with { OwnedCopy = new MissingOwnedCopy(video, await TitleAsync(host, video)) }, result);
        Assert.Empty(host.Whisparr.Writes);
    }

    [Theory]
    [InlineData("monitor", WhisparrEntityState.Monitored)]
    [InlineData("search", WhisparrEntityState.Unmonitored)]
    public async Task ThePressGoesOnWhereTheUserSaysSo(string verb, WhisparrEntityState state)
    {
        await using var host = await StartAsync("OSHASH", Hash);
        await host.Library.HashedFileAsync(await host.Library.SceneAsync(), "oshash", Hash);

        var result = await ActAsync(host, verb + "?anyway=true");

        Assert.Equal((state, RefusalKind.None), (result.State, result.Refusal.Kind));
        Assert.Single(host.Whisparr.Writes);
    }

    // A library that came from Stash can hold a hash without its leading zeros. A picture hash is also
    // on other cuts of the scene, so it counts only for a file about as long.
    [Theory]
    [InlineData("OSHASH", Hash, null, "oshash", Hash, 0, true)]
    [InlineData("OSHASH", Hash, 1800, "oshash", WithoutZeros, 60, true)]
    [InlineData("OSHASH", WithoutZeros, 1800, "oshash", Hash, 1800, true)]
    [InlineData("OSHASH", "00C5E1A2B3D4F607", 1800, "oshash", Hash, 1800, true)]
    [InlineData("PHASH", Hash, 1800, "phash", Hash, 1860, true)]
    [InlineData("PHASH", Hash, 1800, "phash", WithoutZeros, 1740, true)]
    [InlineData("PHASH", Hash, 1800, "phash", Hash, 1861, false)]
    [InlineData("PHASH", Hash, 1800, "phash", Hash, 0, false)]
    [InlineData("PHASH", Hash, null, "phash", Hash, 1800, false)]
    [InlineData("PHASH", Hash, 1800, "phash", "00c5e1a2b3d4f606", 1800, false)]
    [InlineData("PHASH", Hash, 1800, "oshash", Hash, 1800, false)]
    [InlineData("MD5", Hash, 1800, "md5", Hash, 1800, false)]
    [InlineData("PHASH", "0000000000000000", 1800, "phash", "0000000000000000", 1800, false)]
    public async Task OnlyTheSameFileOrTheSamePictureAtTheSameLengthIsAMatch(
        string algorithm, string stated, int? length, string type, string stored, double duration, bool matches)
    {
        await using var host = await StartAsync(algorithm, stated, length);
        await host.Library.HashedFileAsync(await host.Library.SceneAsync(), type, stored, duration);

        var result = await ActAsync(host, "monitor");

        Assert.Equal(matches ? RefusalKind.LibraryMayHaveScene : RefusalKind.None, result.Refusal.Kind);
    }

    // Cove matches a video with an identifier by that, so its hash says nothing new. One from the other
    // source does not help this Whisparr.
    [Theory]
    [InlineData(LibrarySeed.StashDb, false)]
    [InlineData("https://theporndb.net/graphql", true)]
    public async Task AVideoWithAnIdOfTheSourceIsNotAMatch(string endpoint, bool matches)
    {
        await using var host = await StartAsync("OSHASH", Hash);
        await host.Library.HashedFileAsync(
            await host.Library.SceneAsync("another-scene", endpoint: endpoint), "oshash", Hash);

        var result = await ActAsync(host, "monitor");

        Assert.Equal(matches ? RefusalKind.LibraryMayHaveScene : RefusalKind.None, result.Refusal.Kind);
    }

    [Fact]
    public async Task AVideoWithoutATitleIsNamedAfterItsFile()
    {
        await using var host = await StartAsync("OSHASH", Hash);
        await host.Library.HashedFileAsync(
            await host.Library.UntitledSceneAsync(), "oshash", Hash, path: "/hashed/road camp.mp4");

        Assert.Equal("road camp.mp4", (await ActAsync(host, "monitor")).OwnedCopy?.Title);
    }

    // The caller is told of the match without the name, because the press would download the scene again.
    [Theory]
    [InlineData(1, 1)]
    [InlineData(2, null)]
    public async Task OnlyAVideoTheCallerMaySeeIsNamed(int hidden, int? named)
    {
        await using var host = await StartAsync("OSHASH", Hash);
        int[] videos = [await host.Library.SceneAsync(), await host.Library.SceneAsync()];
        await host.Library.HashedFileAsync(videos[0], "oshash", Hash, path: "/hashed/one.mp4");
        await host.Library.HashedFileAsync(videos[1], "oshash", Hash, path: "/hashed/two.mp4");
        foreach (var video in videos.Take(hidden))
        {
            host.Authorization.Denied.Add((EntityKinds.Video, video));
        }

        host.Caller = WhisparrSyncHost.CallerHolding(
            Permissions.StudiosRead, Permissions.VideosRead, RoutePermissions.UseKey);

        var result = await ActAsync(host, "monitor");

        Assert.Equal(RefusalKind.LibraryMayHaveScene, result.Refusal.Kind);
        Assert.Equal(named is { } at ? videos[at] : null, result.OwnedCopy?.VideoId);
        Assert.Empty(host.Whisparr.Writes);
    }

    // Read in parts, because nothing bounds how many videos share a hash. All but the last have an ID.
    [Fact]
    public async Task TheOneVideoWithoutAnIdIsFoundBehindAPageOfVideosWithOne()
    {
        await using var host = await StartAsync("OSHASH", Hash);
        var last = 0;
        for (var video = 0; video <= 100; video++)
        {
            last = await host.Library.SceneAsync(video < 100 ? $"id-{video}" : null);
            await host.Library.HashedFileAsync(last, "oshash", Hash, path: $"/hashed/{video}.mp4");
        }

        Assert.Equal(last, (await ActAsync(host, "monitor")).OwnedCopy?.VideoId);
    }

    [Theory]
    [InlineData("lost")]
    [InlineData("error")]
    [InlineData("key")]
    [InlineData("query")]
    [InlineData("unknown")]
    public async Task ASourceThatGivesNoFingerprintsDoesNotStopThePress(string failure)
    {
        await using var host = await StartAsync("OSHASH", Hash);
        await host.Library.HashedFileAsync(await host.Library.SceneAsync(), "oshash", Hash);
        host.Whisparr.Answering = sent => (IsAsked(sent), failure) switch
        {
            (true, "lost") => WhisparrDouble.Lost(),
            (true, "error") => WhisparrDouble.Error(),
            (true, "key") => WhisparrDouble.Json(HttpStatusCode.OK, """{"errors":[{"message":"not authorized"}],"data":null}"""),
            (true, "query") => WhisparrDouble.Json(HttpStatusCode.OK, """{"errors":[{"message":"Cannot query field"}],"data":null}"""),
            (true, "unknown") => WhisparrDouble.Json(HttpStatusCode.OK, """{"data":{"s0":null}}"""),
            _ => null,
        };

        Assert.Equal(RefusalKind.None, (await ActAsync(host, "monitor")).Refusal.Kind);
        Assert.Contains(host.Whisparr.Requests, IsAsked);
    }

    [Fact]
    public async Task ThePressDoesNotWaitForASourceThatNeverAnswers()
    {
        await using var host = await WhisparrSyncHost.StartReadyAsync(
            held: true, monitored: false, clock: new WakesAtOnce());
        host.Whisparr.HoldBack(HttpMethod.Post, "/graphql");

        var result = await ActAsync(host, "monitor").WaitAsync(WhisparrSyncHost.Budget, TestContext.Current.CancellationToken);

        Assert.Equal(WhisparrEntityState.Monitored, result.State);
    }

    // Whisparr takes a change and a search of an excluded scene, and would download it.
    [Theory]
    [InlineData("monitor")]
    [InlineData("search")]
    public async Task APressIsRefusedForASceneExcludedWhileTheSourceIsAsked(string verb)
    {
        await using var host = await WhisparrSyncHost.StartReadyAsync(held: true, monitored: false);
        var fingerprints = host.Whisparr.HoldBack(HttpMethod.Post, "/graphql");

        var pressed = ActAsync(host, verb);
        await fingerprints.Asked;
        host.Whisparr.Excludes(Scene);
        fingerprints.Release();

        Assert.Equal(RefusalKind.SceneIsExcluded, (await pressed).Refusal.Kind);
        Assert.Empty(host.Whisparr.Writes);
    }

    [Theory]
    [InlineData(MissingJobs.Ticked, "monitor", "1 scene monitored, 1 excluded in Whisparr.")]
    [InlineData(MissingJobs.MonitorAll, "monitor", "1 scene monitored, 1 excluded in Whisparr.")]
    [InlineData(MissingJobs.Ticked, "search", "Whisparr is searching for 1 scene. 1 skipped because it is excluded in Whisparr.")]
    public async Task ARunLeavesOutASceneExcludedWhileTheSourceIsAsked(string route, string verb, string line)
    {
        await using var host = await MissingJobs.StartAsync("a", "changed-mind");
        await MissingJobs.QueueAsync(host, route, verb, "a", "changed-mind");
        var fingerprints = host.Whisparr.HoldBack(HttpMethod.Post, "/graphql");

        var running = host.RunJobsAsync();
        await fingerprints.Asked;
        host.Whisparr.Excludes("changed-mind");
        fingerprints.Release();

        Assert.Equal(line, Assert.Single((await running).Summaries));
        var written = Assert.Single(host.Whisparr.Writes);
        if (verb == "search")
        {
            Assert.Equal(MissingJobs.NumberOf(host, "a"), Assert.Single(written.Json!["movieIds"]!.AsArray())!.GetValue<int>());
        }
        else
        {
            Assert.False(MissingJobs.IsMonitored(host, "changed-mind"));
        }
    }

    [Theory]
    [InlineData(MissingJobs.Ticked, "monitor", "1 scene monitored, 1 already monitored. " + Skipped + " Monitor on the card.")]
    [InlineData(MissingJobs.MonitorAll, "monitor", "1 scene monitored, 1 already monitored. " + Skipped + " Monitor on the card.")]
    [InlineData(MissingJobs.Ticked, "search", "Whisparr is searching for 2 scenes. " + Skipped + " Search on the card.")]
    [InlineData(MissingJobs.UnmonitorAll, "unmonitor", "1 scene unmonitored, 2 already unmonitored.")]
    public async Task ARunLeavesOutTheScenesThatTheLibraryMayHave(string route, string verb, string line)
    {
        await using var host = await MissingJobs.StartAsync("a", "copy");
        MissingJobs.Holds(host, "loud", monitored: true);
        await CopyAsync(host, "copy");
        await CopyAsync(host, "loud", owned: verb == "monitor");

        var progress = await MissingJobs.RunAsync(host, route, verb, "a", "copy", "loud");

        Assert.False(MissingJobs.IsMonitored(host, "copy"));
        Assert.Equal(line, Assert.Single(progress.Summaries));
        Assert.Equal(JobStatus.Completed, Assert.Single(host.Jobs.GetAllJobs()).Status);
        Assert.Equal(JobUnitOutcome.Skipped, progress.Units.Single(unit => unit.UnitId == "copy").Outcome);
        if (verb == "search")
        {
            Assert.Equal(
                [MissingJobs.NumberOf(host, "a"), MissingJobs.NumberOf(host, "loud")],
                Assert.Single(host.Whisparr.Writes).Json!["movieIds"]!.AsArray().Select(id => id!.GetValue<int>()));
        }
    }

    [Theory]
    [InlineData("monitor", "Nothing was monitored. 2 skipped because you may already have them. To see the video, select Monitor on the card.")]
    [InlineData("search", "Nothing was searched. 2 skipped because you may already have them. To see the video, select Search on the card.")]
    public async Task ARunThatLeavesOutEverySceneSaysWhy(string verb, string line)
    {
        await using var host = await MissingJobs.StartAsync("copy", "copy-2");
        await CopyAsync(host, "copy");
        await CopyAsync(host, "copy-2");

        var progress = await MissingJobs.RunAsync(host, MissingJobs.Ticked, verb, "copy", "copy-2");

        Assert.Empty(host.Whisparr.Writes);
        Assert.Equal(line, Assert.Single(progress.Summaries));
        Assert.Equal(JobStatus.Completed, Assert.Single(host.Jobs.GetAllJobs()).Status);
    }

    // Each request counts against the user's allowance at the source. The user is told of the scenes that
    // the run went on with, because Whisparr can download one again.
    [Theory]
    [InlineData(3, 3, null, "98 scenes monitored, 1 already monitored. " + Skipped + " Monitor on the card.")]
    [InlineData(1, 2, "not authorized", "98 scenes monitored, 1 already monitored. " + Skipped + " Monitor on the card. Cove could not check 59 scenes " + NotSent)]
    [InlineData(1, 2, "database is locked", "98 scenes monitored, 1 already monitored. " + Skipped + " Monitor on the card. Cove could not check 59 scenes " + NotSent)]
    [InlineData(0, 1, "not authorized", "99 scenes monitored, 1 already monitored. Cove could not check 99 scenes " + NotSent)]
    public async Task ALongListIsAskedAboutInBatchesUntilTheSourceStopsAnswering(
        int answered, int requests, string? error, string line)
    {
        string[] scenes = [.. Enumerable.Range(0, 99).Select(at => $"scene-{at:D3}")];
        await using var host = await MissingJobs.StartAsync(scenes);
        MissingJobs.Holds(host, "watched", monitored: true);
        await CopyAsync(host, scenes[0]);
        var asked = 0;
        host.Whisparr.Answering = sent => IsAsked(sent) && ++asked > answered
            ? WhisparrDouble.Json(HttpStatusCode.OK, $$"""{"errors":[{"message":"{{error}}"}],"data":null}""")
            : null;

        var progress = await MissingJobs.RunAsync(host, MissingJobs.MonitorAll, "monitor");

        Assert.Equal(requests, host.Whisparr.Requests.Count(IsAsked));
        Assert.Equal(line, Assert.Single(progress.Summaries));
        Assert.Equal(
            answered == requests ? JobUnitOutcome.Succeeded : JobUnitOutcome.Skipped, progress.Units[^1].Outcome);
    }

    [Fact]
    public async Task ASearchSaysHowManyScenesItCouldNotCheck()
    {
        await using var host = await MissingJobs.StartAsync("a", "b", "kept-out");
        host.Whisparr.Excludes("kept-out");
        host.Whisparr.Answering = sent => IsAsked(sent) ? WhisparrDouble.Lost() : null;

        var progress = await MissingJobs.RunAsync(host, MissingJobs.Ticked, "search", "a", "b", "kept-out");

        Assert.Equal(
            "Whisparr is searching for 2 scenes. 1 skipped because it is excluded in Whisparr. "
                + "Cove could not check 2 scenes " + NotSent,
            Assert.Single(progress.Summaries));
    }

    [Theory]
    [InlineData(true, RefusalKind.LibraryMayHaveScene)]
    [InlineData(false, RefusalKind.None)]
    public async Task ThePornDbIsAskedForTheOneScene(bool knowsTheScene, RefusalKind refusal)
    {
        await using var host = await WhisparrSyncHost.StartAsync();
        host.TakeScenesFromThePornDb();
        await host.FinishSetupAsync();
        await host.Library.StudioAsync(ExampleLibrary.Studio, "theporndb.net/graphql");
        host.Whisparr.HoldsStudio(ExampleLibrary.Studio);
        host.Whisparr.Holds(host.Whisparr.Knows(Scene, ExampleLibrary.Studio), monitored: false);
        await host.Library.HashedFileAsync(await host.Library.SceneAsync("stashdb-id"), "phash", Hash, 1800);
        if (knowsTheScene)
        {
            host.Whisparr.SceneHashes[Scene] = [("PHASH", Hash, 1810)];
        }

        Assert.Equal(refusal, (await ActAsync(host, "monitor")).Refusal.Kind);
        Assert.Contains(host.Whisparr.Requests, sent => sent.Route.TrimStart('/') == "scenes/" + Scene);
    }

    private static MissingSceneActionResult Stopped { get; }
        = new(WhisparrEntityState.StatusUnknown, RefusalKind.LibraryMayHaveScene, SearchIsWithWhisparr: false);

    private static bool IsAsked(SentRequest sent)
        => sent.Json?["query"]?.GetValue<string>().Contains("MissingFingerprints", StringComparison.Ordinal) == true;

    private static async Task<WhisparrSyncHost> StartAsync(string algorithm, string hash, int? duration = 1800)
    {
        var host = await WhisparrSyncHost.StartReadyAsync(held: true, monitored: false);
        host.Whisparr.SceneHashes[Scene] = [(algorithm, hash, duration)];
        return host;
    }

    // Gives the scene a hash of its own at the source, and a video in the library with the same one.
    private static async Task CopyAsync(WhisparrSyncHost host, string scene, bool owned = true)
    {
        var hash = $"{scene.Sum(letter => letter * 7919):x16}";
        host.Whisparr.SceneHashes[scene] = [("OSHASH", hash, 1800)];
        if (owned)
        {
            await host.Library.HashedFileAsync(
                await host.Library.SceneAsync(), "oshash", hash, path: $"/hashed/{scene}.mp4");
        }
    }

    private static async Task<string> TitleAsync(WhisparrSyncHost host, int videoId)
    {
        await using var db = host.NewContext();
        return (await db.FindAsync<Video>([videoId], TestContext.Current.CancellationToken))!.Title!;
    }

    private static Task<MissingSceneActionResult> ActAsync(WhisparrSyncHost host, string verb)
        => host.PostAsync<MissingSceneActionResult>($"entity/studio/1/missing/{Scene}/{verb}");
}
