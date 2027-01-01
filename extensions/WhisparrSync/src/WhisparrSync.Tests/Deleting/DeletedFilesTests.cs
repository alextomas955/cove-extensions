using Cove.Core.Entities;
using Cove.Core.Interfaces;
using Cove.Plugins;
using Microsoft.EntityFrameworkCore;
using WhisparrSync.Connection;
using WhisparrSync.Contracts;
using WhisparrSync.Options;
using WhisparrSync.Tests.TestSupport;

namespace WhisparrSync.Tests.Deleting;

// The sync that gave Whisparr the file of each scene, and monitored it, ran before.
public sealed class DeletedFilesTests
{
    private const string Unmonitored = "1 scene unmonitored because you deleted its file.";

    private const string Excluded = "1 scene excluded because you deleted its file.";

    private const string NothingToChange = "No scene or movie had to change.";

    private const string TriesAgain = " The next Cove scan or library sync tries again.";

    [Theory]
    [InlineData(DeletedFileBehavior.Unmonitor, false, false, Unmonitored)]
    [InlineData(DeletedFileBehavior.Exclude, false, true, Excluded)]
    [InlineData(DeletedFileBehavior.KeepMonitored, true, false, NothingToChange)]
    public async Task ADeletedSceneIsToldToWhisparrAsTheSettingSays(
        DeletedFileBehavior behavior, bool monitored, bool excluded, string said)
    {
        await using var host = await StartAsync(behavior);
        await OwnAsync(host, "b");
        var video = await OwnAsync(host, "a");
        var others = host.Whisparr.SceneRow("b").ToJsonString();

        await DeleteAsync(host, video);

        Assert.Equal(said, await RunAsync(host));
        Assert.Equal(monitored, IsMonitored(host, "a"));
        Assert.Equal(excluded ? ["Example Scene"] : [], ExcludedTitles(host));
        Assert.Equal(others, host.Whisparr.SceneRow("b").ToJsonString());
        if (behavior is DeletedFileBehavior.KeepMonitored)
        {
            Assert.Empty(host.Whisparr.Writes);
        }
    }

    [Fact]
    public async Task ADeleteRightAfterAShortSyncIsHandledAtOnce()
    {
        var clock = new WaitingClock { Ahead = TimeSpan.FromHours(2) };
        await using var host = await StartAsync(clock: clock);
        var video = await OwnAsync(host, "a");
        clock.PassingAtEachRead = TimeSpan.FromMilliseconds(100);
        await host.SyncLibraryAsync();
        clock.PassingAtEachRead = TimeSpan.Zero;

        await DeleteAsync(host, video);

        Assert.Single(CleanUps(host));
        Assert.Equal(Unmonitored, await RunAsync(host));
    }

    // The Missing tab holds the list it read last for a short time.
    [Fact]
    public async Task TheMissingTabShowsTheSceneOfADeletedFileAsUnmonitoredAtOnce()
    {
        await using var host = await StartAsync();
        await host.Library.StudioAsync(ExampleLibrary.Studio);
        host.Whisparr.HoldsStudio(ExampleLibrary.Studio);
        var video = await OwnAsync(host, "a", studio: ExampleLibrary.Studio);
        Assert.Empty((await host.MissingPageAsync()).Cards);
        await DeleteAsync(host, video);
        Assert.Equal(WhisparrEntityState.Monitored, Assert.Single((await host.MissingPageAsync()).Cards).State);

        Assert.Equal(Unmonitored, await RunAsync(host));

        Assert.Equal(WhisparrEntityState.Unmonitored, Assert.Single((await host.MissingPageAsync()).Cards).State);
    }

    [Theory]
    [InlineData(DeletedFileBehavior.Unmonitor)]
    [InlineData(DeletedFileBehavior.Exclude)]
    public async Task ASceneThatIsSoAlreadyNeedsNoChange(DeletedFileBehavior behavior)
    {
        await using var host = await StartAsync(behavior);
        var video = await OwnAsync(host, "a", monitored: false);
        if (behavior is DeletedFileBehavior.Exclude)
        {
            host.Whisparr.Excludes("a");
        }

        await DeleteAsync(host, video);

        Assert.Equal(NothingToChange, await RunAsync(host));
        Assert.Empty(host.Whisparr.Writes);
    }

    [Theory]
    [InlineData(DeletedFileBehavior.Unmonitor)]
    [InlineData(DeletedFileBehavior.Exclude)]
    public async Task NothingIsSentForASceneWhisparrDoesNotHave(DeletedFileBehavior behavior)
    {
        await using var host = await StartAsync(behavior);
        var video = await OwnAsync(host, "a");
        host.Whisparr.Scenes.Clear();

        await DeleteAsync(host, video);

        Assert.Equal(NothingToChange, await RunAsync(host));
        Assert.Empty(host.Whisparr.Writes);
    }

    // Without a file, Whisparr would download the scene again.
    [Fact]
    public async Task WhereAnotherVideoHasTheSceneWhisparrGetsTheFileOfThatOne()
    {
        await using var host = await StartAsync();
        var first = await OwnAsync(host, "a");
        await host.AddFileAsync(host.LibraryFolder + "/other/second.mp4", await host.Library.SceneAsync("a"));

        await DeleteAsync(host, first);
        await host.RunJobsAsync();

        Assert.True(IsMonitored(host, "a"));
        Assert.Equal([WhisparrDouble.RootFolder + "/other/second.mp4"], Recorded(host));

        // An import can fail after Whisparr accepted it, so the next scan looks at how it ended.
        await host.EndLibraryScanAsync();
        await host.RunJobsAsync();
        await host.EndLibraryScanAsync();
        Assert.DoesNotContain(host.Jobs.GetAllJobs(), job => job.Status is JobStatus.Pending);
    }

    [Fact]
    public async Task WhereTwoOtherVideosHaveTheSceneWhisparrGetsAFileOfThem()
    {
        await using var host = await StartAsync();
        var first = await OwnAsync(host, "a");
        await host.AddFileAsync(host.LibraryFolder + "/other/second.mp4", await host.Library.SceneAsync("a"));
        await host.AddFileAsync(host.LibraryFolder + "/other/third.mp4", await host.Library.SceneAsync("a"));

        await DeleteAsync(host, first);
        await host.RunJobsAsync();

        Assert.True(IsMonitored(host, "a"));
        Assert.StartsWith(WhisparrDouble.RootFolder + "/other/", Assert.Single(Recorded(host)), StringComparison.Ordinal);
    }

    [Fact]
    public async Task WhereTheVideoHasAnotherFileWhisparrGetsThatOne()
    {
        await using var host = await StartAsync();
        var video = await OwnAsync(host, "a");
        await host.AddFileAsync(host.LibraryFolder + "/a/second.mp4", video);
        await host.SyncLibraryAsync();
        Assert.Equal([WhisparrDouble.RootFolder + "/a/scene.mp4"], Recorded(host));

        await host.Library.ForgetFileAsync(host.LibraryFolder + "/a/scene.mp4");
        File.Delete(host.LibraryFolder + "/a/scene.mp4");
        await host.Extension.OnEventAsync(new ExtensionEvent("video.updated", "video", video), Ct);
        await host.RunJobsAsync();

        Assert.True(IsMonitored(host, "a"));
        Assert.Equal([WhisparrDouble.RootFolder + "/a/second.mp4"], Recorded(host));
    }

    // Cove finds a library path in Whisparr by a file in it, and holds the answer only for a time.
    [Fact]
    public async Task TheLastVideoOfALibraryPathIsHandledToo()
    {
        var clock = new WaitingClock { Ahead = TimeSpan.FromHours(2) };
        await using var host = await StartAsync(clock: clock);
        host.Whisparr.HoldsRootFolder("/config/second");
        var second = host.AddLibraryFolder("/config/second");
        host.Whisparr.Knows("a");
        var video = await host.Library.SceneAsync("a");
        var file = await host.AddFileAsync(second + "/a/scene.mp4", video);
        await host.HoldSetupAsync();
        await host.SyncLibraryAsync(alsoMonitor: true);
        clock.Ahead += TimeSpan.FromHours(1);

        await ForgetAsync(host, video);
        File.Delete(file);
        await ReportDeletedAsync(host, video);

        Assert.Equal(Unmonitored, await RunAsync(host));
    }

    [Theory]
    [InlineData(DeletedFileBehavior.Unmonitor)]
    [InlineData(DeletedFileBehavior.Exclude)]
    public async Task ADeleteWhileWhisparrIsStoppedIsToldAfterTheNextScan(DeletedFileBehavior behavior)
    {
        await using var host = await StartAsync(behavior);
        var video = await OwnAsync(host, "a");
        host.Whisparr.Unreachable = true;

        await DeleteAsync(host, video);
        Assert.StartsWith("Nothing was changed.", await RunAsync(host), StringComparison.Ordinal);

        host.Whisparr.Unreachable = false;
        await host.EndLibraryScanAsync();

        Assert.EndsWith("because you deleted its file.", await RunAsync(host), StringComparison.Ordinal);
        Assert.False(IsMonitored(host, "a"));
        await host.EndLibraryScanAsync();
        Assert.Equal(2, CleanUps(host).Count);
    }

    // The first request that gets no answer is the last one of the run.
    [Theory]
    [InlineData("POST movie/list", 0)]
    [InlineData("PATCH movie/", 1)]
    public async Task OnceWhisparrStopsAnsweringTheOtherScenesWaitForTheNextRun(string request, int writes)
    {
        await using var host = await StartAsync();
        var first = await OwnAsync(host, "a");
        var second = await OwnAsync(host, "b");
        await DeleteAsync(host, first);
        await DeleteAsync(host, second, folder: "b");
        host.Whisparr.Answering = sent => sent.ToString().StartsWith(request, StringComparison.Ordinal)
            ? WhisparrDouble.Lost()
            : null;

        Assert.Equal("Whisparr did not change 2 scenes whose files you deleted." + TriesAgain, await RunAsync(host));

        Assert.Equal(writes, host.Whisparr.Writes.Count);
        host.Whisparr.Answering = null;
        await host.EndLibraryScanAsync();
        Assert.Equal(
            "2 scenes unmonitored because you deleted their files.", await RunAsync(host));
    }

    [Fact]
    public async Task ASceneWhisparrRefusesDoesNotHoldUpTheOther()
    {
        await using var host = await StartAsync();
        var first = await OwnAsync(host, "a");
        var second = await OwnAsync(host, "b");
        await DeleteAsync(host, first);
        await DeleteAsync(host, second, folder: "b");
        var refused = "movie/" + host.Whisparr.SceneRow("a")["id"];
        host.Whisparr.Answering = sent => sent.Is(HttpMethod.Patch, refused) ? WhisparrDouble.Error() : null;
        host.Whisparr.Forget();

        var ran = await host.RunJobsAsync();

        Assert.Equal(
            Unmonitored + " Whisparr did not change 1 more." + TriesAgain,
            ran.Summaries[^1]);
        Assert.Equal(JobUnitOutcome.Failed, Assert.Single(ran.Units).Outcome);
        Assert.Equal((true, false), (IsMonitored(host, "a"), IsMonitored(host, "b")));
    }

    [Fact]
    public async Task ASceneUnmonitoredButNotExcludedIsExcludedByTheNextRun()
    {
        await using var host = await StartAsync(DeletedFileBehavior.Exclude);
        await DeleteAsync(host, await OwnAsync(host, "a"));
        host.Whisparr.Answering = sent => sent.Is(HttpMethod.Post, "exclusions") ? WhisparrDouble.Error() : null;

        Assert.Equal("Whisparr did not change 1 scene whose file you deleted." + TriesAgain, await RunAsync(host));
        Assert.False(IsMonitored(host, "a"));

        host.Whisparr.Answering = null;
        await host.EndLibraryScanAsync();
        Assert.Equal(Excluded, await RunAsync(host));
        Assert.Equal(["Example Scene"], ExcludedTitles(host));
    }

    // Cove reports the delete first and deletes the file after it.
    [Fact]
    public async Task TheJobWaitsForCoveToDeleteTheFile()
    {
        var clock = new WaitingClock { Ahead = TimeSpan.FromHours(2) };
        await using var host = await StartAsync(clock: clock);
        var video = await OwnAsync(host, "a");
        var file = host.LibraryFolder + "/a/scene.mp4";
        await ForgetAsync(host, video);
        await StillToDeleteAsync(host, file, attempts: 0);
        await ReportDeletedAsync(host);
        clock.OnWait = async () =>
        {
            File.Delete(file);
            await using var db = host.NewContext();
            await db.Set<PendingPhysicalFileDeletion>().ExecuteDeleteAsync(Ct);
        };

        Assert.Equal(Unmonitored, await RunAsync(host));
        Assert.Null(clock.OnWait);
    }

    [Fact]
    public async Task ManyDeletesStartOneJobWhichRunsAlone()
    {
        await using var host = await StartAsync();
        var first = await OwnAsync(host, "a");
        var second = await OwnAsync(host, "b");

        await DeleteAsync(host, first);
        await DeleteAsync(host, second, folder: "b");
        await host.EndLibraryScanAsync();

        Assert.True(Assert.Single(CleanUps(host)).Exclusive);
        Assert.Equal(
            "2 scenes unmonitored because you deleted their files.", await RunAsync(host));
    }

    [Fact]
    public async Task AVideoDeletedWhileTheJobRunsIsHandledToo()
    {
        await using var host = await StartAsync();
        var first = await OwnAsync(host, "a");
        var second = await OwnAsync(host, "b");
        await DeleteAsync(host, first);
        host.Whisparr.Arriving = async sent =>
        {
            if (sent.Method == HttpMethod.Patch)
            {
                host.Whisparr.Arriving = _ => Task.CompletedTask;
                await DeleteAsync(host, second, folder: "b");
            }
        };

        await host.RunJobsAsync();
        await host.RunJobsAsync();
        Assert.False(IsMonitored(host, "a"));
        Assert.False(IsMonitored(host, "b"));
    }

    // The job reads the scenes of many videos at once, so a sync can monitor one after that read.
    [Fact]
    public async Task ASceneThatASyncMonitorsWhileTheJobRunsIsUnmonitored()
    {
        await using var host = await StartAsync();
        var owned = await OwnAsync(host, "a");
        var scene = host.Whisparr.SceneRow("a");
        scene["monitored"] = false;
        await DeleteAsync(host, owned);
        host.Whisparr.AnsweringAfter = sent =>
        {
            if (sent.Is(HttpMethod.Post, "movie/list"))
            {
                host.Whisparr.AnsweringAfter = null;
                scene["monitored"] = true;
            }

            return null;
        };

        Assert.Equal(Unmonitored, await RunAsync(host));

        Assert.False(IsMonitored(host, "a"));
    }

    // Cove tells no extension about a video deleted while the extension was turned off.
    [Fact]
    public async Task TheFirstScanAfterAStartHandlesTheDeletesNoOneReported()
    {
        await using var host = await StartAsync();
        await ForgetAsync(host, await OwnAsync(host, "a"));
        File.Delete(host.LibraryFolder + "/a/scene.mp4");
        await host.RestartAsync();
        await host.HoldSetupAsync();

        await host.EndLibraryScanAsync();
        Assert.Equal(Unmonitored, await RunAsync(host));

        await host.EndLibraryScanAsync();
        Assert.Single(CleanUps(host));
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public async Task ADeleteStartsNoJobBeforeTheSetupIsFinishedOrWhereWhisparrHadNoFile(bool linked)
    {
        await using var host = await StartAsync();
        if (linked)
        {
            await OwnAsync(host, "a");
            host.Whisparr.Notifications.Clear();
            Assert.False((await host.PostAsync<SetupCheckView>("setup/check")).Ready);
        }

        await ReportDeletedAsync(host);

        Assert.Empty(CleanUps(host));
    }

    [Fact]
    public async Task ADeleteStartsNoJobWhereNoWhisparrIsConnected()
    {
        await using var host = await StartAsync();
        await OwnAsync(host, "a");
        await using (var db = host.NewContext())
        {
            await db.Set<WhisparrCredentialEntity>().ExecuteDeleteAsync(Ct);
        }

        await ReportDeletedAsync(host);

        Assert.Empty(CleanUps(host));
    }

    [Fact]
    public async Task ALibrarySyncSaysHowManyScenesItUnmonitoredAndFailsItsLinkingWhereWhisparrRefused()
    {
        await using var host = await StartAsync();
        await OwnAsync(host, "b");
        await ForgetAsync(host, await OwnAsync(host, "a"));
        File.Delete(host.LibraryFolder + "/a/scene.mp4");
        host.Whisparr.Answering = sent => sent.Method == HttpMethod.Patch ? WhisparrDouble.Error() : null;

        var refused = await host.SyncLibraryAsync();

        Assert.EndsWith(
            " Whisparr did not change 1 scene whose file you deleted. The next sync tries again.",
            refused.Summaries[^1],
            StringComparison.Ordinal);
        Assert.Equal(JobUnitOutcome.Failed, refused.Units[^1].Outcome);

        host.Whisparr.Answering = null;
        var ran = await host.SyncLibraryAsync();

        Assert.EndsWith(" " + Unmonitored, ran.Summaries[^1], StringComparison.Ordinal);
        Assert.Equal(JobUnitOutcome.Succeeded, ran.Units[^1].Outcome);
        Assert.False(IsMonitored(host, "a"));
        Assert.True(IsMonitored(host, "b"));
    }

    [Fact]
    public async Task AJobCancelledPartWaySaysWhatItDidAndTheNextOneTakesTheRest()
    {
        await using var host = await StartAsync();
        var first = await OwnAsync(host, "a");
        var second = await OwnAsync(host, "b");
        await DeleteAsync(host, first);
        await DeleteAsync(host, second, folder: "b");
        using var stopping = new CancellationTokenSource();
        var patches = 0;
        host.Whisparr.Arriving = sent => sent.Method == HttpMethod.Patch && ++patches == 2
            ? stopping.CancelAsync()
            : Task.CompletedTask;
        host.Whisparr.Forget();

        var ran = await host.RunJobsAsync(stopping);

        Assert.Equal(
            Unmonitored + " The job was cancelled.", ran.Summaries[^1]);
        Assert.Equal(JobStatus.Cancelled, host.LastJob.Status);
        await host.EndLibraryScanAsync();
        await RunAsync(host);
        Assert.False(IsMonitored(host, "a") || IsMonitored(host, "b"));
    }

    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    private static async Task<WhisparrSyncHost> StartAsync(
        DeletedFileBehavior behavior = DeletedFileBehavior.Unmonitor, WaitingClock? clock = null)
    {
        var host = await WhisparrSyncHost.StartSetUpAsync(
            clock ?? new WaitingClock { Ahead = TimeSpan.FromHours(2) });
        await host.StoreOptionsAsync(await host.StoredOptionsAsync() with { DeletedFileBehavior = behavior });
        await host.HoldSetupAsync();
        return host;
    }

    private static async Task<int> OwnAsync(
        WhisparrSyncHost host,
        string remoteId,
        string name = "scene.mp4",
        bool monitored = true,
        string? studio = null)
    {
        host.Whisparr.Knows(remoteId, studio);
        var video = await host.Library.SceneAsync(remoteId);
        await host.AddFileAsync($"{host.LibraryFolder}/{remoteId}/{name}", video);
        await host.SyncLibraryAsync(alsoMonitor: monitored);
        Assert.Equal(monitored, IsMonitored(host, remoteId));
        host.Whisparr.Forget();
        return video;
    }

    private static async Task DeleteAsync(
        WhisparrSyncHost host, int video, string name = "scene.mp4", string folder = "a")
    {
        await ForgetAsync(host, video);
        File.Delete($"{host.LibraryFolder}/{folder}/{name}");
        await ReportDeletedAsync(host, video);
    }

    private static async Task ForgetAsync(WhisparrSyncHost host, int video)
    {
        await using var db = host.NewContext();
        await db.VideoFiles.Where(file => file.VideoId == video).ExecuteDeleteAsync(Ct);
        await db.Set<VideoRemoteId>().Where(row => row.VideoId == video).ExecuteDeleteAsync(Ct);
        Assert.Equal(1, await db.Videos.Where(row => row.Id == video).ExecuteDeleteAsync(Ct));
    }

    private static async Task StillToDeleteAsync(WhisparrSyncHost host, string file, int attempts)
    {
        await using var db = host.NewContext();
        db.Add(new PendingPhysicalFileDeletion { Path = file, AttemptCount = attempts });
        await db.SaveChangesAsync(Ct);
    }

    private static Task ReportDeletedAsync(WhisparrSyncHost host, int video = 1)
        => host.Extension.OnEventAsync(new ExtensionEvent("video.deleted", "video", video), Ct);

    private static async Task<string> RunAsync(WhisparrSyncHost host)
    {
        host.Whisparr.Forget();
        return (await host.RunJobsAsync()).Summaries[^1];
    }

    private static List<EnqueuedJob> CleanUps(WhisparrSyncHost host)
        => [.. host.Jobs.Enqueued.Where(job => job.Type == $"ext:{host.Extension.Id}:clean-up-deleted-files")];

    private static bool IsMonitored(WhisparrSyncHost host, string remoteId)
        => host.Whisparr.SceneRow(remoteId)["monitored"]!.GetValue<bool>();

    private static IEnumerable<string> ExcludedTitles(WhisparrSyncHost host)
        => host.Whisparr.Exclusions.Select(row => row["movieTitle"]!.GetValue<string>());

    private static IEnumerable<string> Recorded(WhisparrSyncHost host)
        => host.Whisparr.SceneFiles.Select(file => file["path"]!.GetValue<string>());
}
