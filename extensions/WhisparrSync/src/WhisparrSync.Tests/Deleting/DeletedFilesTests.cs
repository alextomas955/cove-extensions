using Cove.Core.Entities;
using Cove.Core.Interfaces;
using Cove.Plugins;
using Microsoft.EntityFrameworkCore;
using WhisparrSync.Connection;
using WhisparrSync.Contracts;
using WhisparrSync.LinkTree;
using WhisparrSync.Options;
using WhisparrSync.Tests.TestSupport;

namespace WhisparrSync.Tests.Deleting;

// The sync that linked and monitored each scene ran before, and the clock stands past the settle
// window of every file here.
public sealed class DeletedFilesTests
{
    private const string Unmonitored = "1 link removed. 1 scene unmonitored because you deleted its file.";

    private const string Excluded = "1 link removed. 1 scene excluded because you deleted its file.";

    private const string TriesAgain = " The next Cove scan or library sync tries again.";

    [Theory]
    [InlineData(DeletedFileBehavior.Unmonitor, false, false, Unmonitored)]
    [InlineData(DeletedFileBehavior.Exclude, false, true, Excluded)]
    [InlineData(DeletedFileBehavior.KeepMonitored, true, false, "1 link removed.")]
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
        Assert.Contains("/b/", Assert.Single(Links(host)), StringComparison.Ordinal);
        if (behavior is DeletedFileBehavior.KeepMonitored)
        {
            Assert.Empty(host.Whisparr.Writes);
        }
    }

    // A sync reads the links at its end.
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

    // Cove turns off an extension whose start fails, and would do so again at each start.
    [Fact]
    public async Task TheExtensionStartsAlsoWhereTheDatabaseFailsWhileItNotesTheFilesInCove()
    {
        await using var host = await StartAsync();
        await using (var db = host.NewContext())
        {
            await db.Database.ExecuteSqlRawAsync("DROP TABLE whisparrsync_downloaded_files", Ct);
        }

        await host.RestartAsync();

        Assert.Contains(
            host.Log.Lines,
            line => line.Message.Contains("no such table", StringComparison.Ordinal)
                && line.Message.Contains("the next start tries again", StringComparison.Ordinal));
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
    public async Task ASceneThatIsSoAlreadyNeedsNoChangeAndItsLinkGoes(DeletedFileBehavior behavior)
    {
        await using var host = await StartAsync(behavior);
        var video = await OwnAsync(host, "a", monitored: false);
        if (behavior is DeletedFileBehavior.Exclude)
        {
            host.Whisparr.Excludes("a");
        }

        await DeleteAsync(host, video);

        Assert.Equal("1 link removed.", await RunAsync(host));
        Assert.Empty(host.Whisparr.Writes);
        Assert.Empty(Links(host));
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

        Assert.Equal("1 link removed.", await RunAsync(host));
        Assert.Empty(host.Whisparr.Writes);
    }

    // As a merge leaves it: the kept video has the id of the deleted one, and its own file is linked
    // in the same folder.
    [Fact]
    public async Task ASceneAnotherVideoHasIsNotToldAndOnlyTheLinkOfTheDeletedFileGoes()
    {
        await using var host = await StartAsync();
        await OwnAsync(host, "a");
        var second = await OwnAsync(host, "a", "second.mp4");
        Assert.Equal(2, Links(host).Count);

        await DeleteAsync(host, second, "second.mp4");

        Assert.Equal("1 link removed.", await RunAsync(host));
        Assert.Empty(host.Whisparr.Writes);
        Assert.Single(Links(host));
        Assert.True(IsMonitored(host, "a"));
    }

    // Removed now, the last link would leave Whisparr with a monitored scene that has no file, and
    // Whisparr would download it.
    [Fact]
    public async Task TheLastLinkOfASceneAnotherVideoHasStaysUntilASyncLinksTheOtherFile()
    {
        await using var host = await StartAsync();
        var first = await OwnAsync(host, "a");
        await host.AddFileAsync(host.LibraryFolder + "/a/second.mp4", await host.Library.SceneAsync("a"));
        var link = Assert.Single(Links(host));

        await DeleteAsync(host, first);

        Assert.Equal("1 waiting for a later job.", await RunAsync(host));
        Assert.Equal([link], Links(host));
        await host.EndLibraryScanAsync();
        Assert.Single(CleanUps(host));

        Assert.EndsWith("1 link removed.", (await host.SyncLibraryAsync()).Summaries[^1], StringComparison.Ordinal);
        Assert.NotEqual(link, Assert.Single(Links(host)));
        Assert.True(IsMonitored(host, "a"));
    }

    // The name of its folder cannot be read back as the id.
    [Fact]
    public async Task ASceneWhoseIdIsTooLongForAFolderNameIsNotTold()
    {
        await using var host = await StartAsync();
        var remoteId = new string('a', 80);
        var video = await OwnAsync(host, remoteId);

        await DeleteAsync(host, video, folder: remoteId);

        Assert.Equal("1 link removed.", await RunAsync(host));
        Assert.True(IsMonitored(host, remoteId));
    }

    [Fact]
    public async Task ASceneLinkedUnderTwoLibraryPathsIsToldOnce()
    {
        await using var host = await StartAsync();
        host.Whisparr.HoldsRootFolder("/config/second");
        var second = host.AddLibraryFolder("/config/second");
        await host.AddFileAsync(second + "/owned/another.mp4");
        var video = await OwnAsync(host, "a");
        await LeaveALinkAsync(second, "a");

        await DeleteAsync(host, video);

        Assert.Equal(
            "2 links removed. 1 scene unmonitored because you deleted its file.", await RunAsync(host));
        Assert.Single(host.Whisparr.Writes);
    }

    // Each way leaves a link to the same file in the scene's folder under both library paths.
    [Theory]
    [InlineData("no path in Whisparr", "2 links removed. 1 scene unmonitored because you deleted its file.")]
    [InlineData("the move is refused", "2 links removed. 1 scene unmonitored because you deleted its file.")]
    [InlineData("the scene is excluded", "2 links removed.")]
    public async Task BothLinksToAFileThatMovedBeforeItsDeleteGo(string why, string said)
    {
        await using var host = await StartAsync();
        var video = await OwnAsync(host, "a");
        var second = host.AddLibraryFolder("/config/second");
        if (why == "the move is refused")
        {
            host.Whisparr.HoldsRootFolder("/config/second");
            await host.AddFileAsync(second + "/owned/another.mp4");
            host.Whisparr.Answering = sent => sent.Method == HttpMethod.Put ? WhisparrDouble.Error() : null;
        }
        else if (why == "the scene is excluded")
        {
            host.Whisparr.Scenes.Clear();
            host.Whisparr.Excludes("a");
        }

        var moved = await MoveAsync(host, video, second + "/a/scene.mp4");
        await host.HoldSetupAsync();
        await host.SyncLibraryAsync();
        Assert.Single(Links(host));
        Assert.Single(WhisparrSyncHost.LinksIn(second));
        host.Whisparr.Answering = null;

        await ForgetAsync(host, video);
        File.Delete(moved);
        await ReportDeletedAsync(host, video);

        Assert.Equal(said, await RunAsync(host));
        Assert.Empty(Links(host));
        Assert.Empty(WhisparrSyncHost.LinksIn(second));
    }

    // A link keeps the extension its file had, so the file has a second one in the same folder.
    [Fact]
    public async Task BothLinksToAFileWhoseExtensionChangedBeforeItsDeleteGo()
    {
        await using var host = await StartAsync();
        var video = await OwnAsync(host, "a");
        await MoveAsync(host, video, host.LibraryFolder + "/a/scene.mkv");
        await host.SyncLibraryAsync();
        Assert.Equal(2, Links(host).Count);

        await DeleteAsync(host, video, "scene.mkv");
        host.Whisparr.Answering = sent => sent.Method == HttpMethod.Patch ? WhisparrDouble.Error() : null;
        Assert.Equal("Whisparr did not change 1 scene whose file you deleted." + TriesAgain, await RunAsync(host));
        Assert.Equal(2, Links(host).Count);

        host.Whisparr.Answering = null;
        await host.EndLibraryScanAsync();
        Assert.Equal(
            "2 links removed. 1 scene unmonitored because you deleted its file.", await RunAsync(host));
        Assert.Empty(Links(host));
    }

    // Whisparr can record the scene at one of the two links, and it still has to have a file.
    [Fact]
    public async Task BothLinksToADeletedFileStayWhereAnotherVideoHasTheScene()
    {
        await using var host = await StartAsync();
        var video = await OwnAsync(host, "a");
        await MoveAsync(host, video, host.LibraryFolder + "/a/scene.mkv");
        await host.SyncLibraryAsync();
        await host.AddFileAsync(host.LibraryFolder + "/a/second.mp4", await host.Library.SceneAsync("a"));

        await DeleteAsync(host, video, "scene.mkv");
        await RunAsync(host);

        Assert.Empty(host.Whisparr.Writes);
        Assert.Equal(2, Links(host).Count);
    }

    // Cove can delete a video and leave its file. The links in a library path that Cove has twice are as
    // many as the names of the file, if they are counted under each path to it.
    [Theory]
    [InlineData("neither")]
    [InlineData("the first")]
    [InlineData("the second")]
    public async Task TheLinksToAFileThatIsStillInTheLibraryStayWhereTheSceneHasTwo(string hasTwice)
    {
        await using var host = await StartAsync();
        var video = await OwnAsync(host, "a");
        var second = host.AddLibraryFolder("/config/second");
        var kept = await MoveAsync(host, video, second + "/a/scene.mp4");
        await host.HoldSetupAsync();
        await host.SyncLibraryAsync();
        if (hasTwice != "neither")
        {
            host.NameTwice(hasTwice == "the first" ? host.LibraryFolder : second);
        }

        await ForgetAsync(host, video);
        await ReportDeletedAsync(host, video);

        Assert.Equal("No link to a deleted file was found.", await RunAsync(host));
        Assert.Empty(host.Whisparr.Writes);
        Assert.True(File.Exists(kept));
        Assert.Single(Links(host));
        Assert.Single(WhisparrSyncHost.LinksIn(second));
    }

    [Fact]
    public async Task ASceneOfWhichOneFileIsStillInTheLibraryIsNotToldAndTheOtherLinkGoes()
    {
        await using var host = await StartAsync();
        var video = await OwnAsync(host, "a");
        await host.AddFileAsync(host.LibraryFolder + "/a/second.mp4", video);
        await host.SyncLibraryAsync();
        Assert.Equal(2, Links(host).Count);

        await DeleteAsync(host, video);

        Assert.Equal("1 link removed.", await RunAsync(host));
        Assert.Empty(host.Whisparr.Writes);
        Assert.Single(Links(host));
    }

    [Fact]
    public async Task ALinkCoveCannotReadStaysAndIsLookedAtAgainAfterTheNextScan()
    {
        await using var host = await StartAsync();
        var video = await OwnAsync(host, "a");
        var unread = WhisparrSyncHost.PutALinkCoveCannotRead(Path.GetDirectoryName(Assert.Single(Links(host)))!);
        await DeleteAsync(host, video);

        Assert.Equal(
            "1 link removed, 1 waiting for a later job. 1 scene unmonitored because you deleted its file.",
            await RunAsync(host));

        Assert.True(Path.Exists(unread) || new FileInfo(unread).LinkTarget is not null);
        await host.EndLibraryScanAsync();
        Assert.Equal(2, CleanUps(host).Count);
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
        Assert.Empty(WhisparrSyncHost.LinksIn(second));
    }

    // Its name does not say whether Cove has imported it.
    [Fact]
    public async Task ADownloadOfWhisparrsIsNoEvidenceOfADelete()
    {
        await using var host = await StartAsync();
        await OwnAsync(host, "b");
        host.Whisparr.Holds(host.Whisparr.Knows("a"));
        var download = $"{host.LibraryFolder}/{TreePathGuard.TreeFolder}/a/Studio.Name.2025.mp4";
        Directory.CreateDirectory(Path.GetDirectoryName(download)!);
        await File.WriteAllTextAsync(download, "an invented download", Ct);
        host.Whisparr.Forget();

        await ReportDeletedAsync(host);

        Assert.Equal("No link to a deleted file was found.", await RunAsync(host));
        Assert.Empty(host.Whisparr.Writes);
        Assert.True(IsMonitored(host, "a"));
        Assert.Contains(download, Links(host));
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
        Assert.Single(Links(host));

        host.Whisparr.Unreachable = false;
        await host.EndLibraryScanAsync();

        Assert.EndsWith("because you deleted its file.", await RunAsync(host), StringComparison.Ordinal);
        Assert.False(IsMonitored(host, "a"));
        Assert.Empty(Links(host));
        await host.EndLibraryScanAsync();
        Assert.Equal(2, CleanUps(host).Count);
    }

    // The first request that gets no answer is the last one of the run.
    [Theory]
    [InlineData("POST movie/list", 0)]
    [InlineData("PATCH movie/", 1)]
    public async Task OnceWhisparrStopsAnsweringEveryLinkLeftIsKeptForTheNextRun(string request, int writes)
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
        Assert.Equal(2, Links(host).Count);
        host.Whisparr.Answering = null;
        await host.EndLibraryScanAsync();
        Assert.Equal(
            "2 links removed. 2 scenes unmonitored because you deleted their files.", await RunAsync(host));
    }

    [Fact]
    public async Task ASceneWhisparrRefusesKeepsItsOwnLinkAlone()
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
        Assert.Contains("/a/", Assert.Single(Links(host)), StringComparison.Ordinal);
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

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public async Task ADeleteWithinAnHourOfTheFileIsHandledByALaterScanOrSync(bool scan)
    {
        var clock = new WaitingClock();
        await using var host = await StartAsync(clock: clock);
        await DeleteAsync(host, await OwnAsync(host, "a"));

        Assert.Equal("1 waiting for a later job.", await RunAsync(host));
        Assert.True(IsMonitored(host, "a"));

        clock.Ahead = TimeSpan.FromHours(2);
        await host.HoldSetupAsync();
        if (scan)
        {
            await host.EndLibraryScanAsync();
            Assert.Equal(Unmonitored, await RunAsync(host));
        }
        else
        {
            Assert.EndsWith(Unmonitored, (await host.SyncLibraryAsync()).Summaries[^1], StringComparison.Ordinal);
        }

        Assert.False(IsMonitored(host, "a"));
        Assert.Empty(Links(host));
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
    public async Task AFileCoveCouldNotDeleteIsHandledAfterALaterScan()
    {
        await using var host = await StartAsync();
        var video = await OwnAsync(host, "a");
        var file = host.LibraryFolder + "/a/scene.mp4";
        await ForgetAsync(host, video);
        await StillToDeleteAsync(host, file, attempts: 1);
        await ReportDeletedAsync(host);

        Assert.Equal("No link to a deleted file was found.", await RunAsync(host));
        Assert.True(IsMonitored(host, "a"));

        File.Delete(file);
        await host.EndLibraryScanAsync();
        Assert.Equal(Unmonitored, await RunAsync(host));
    }

    [Fact]
    public async Task ALinkThatCannotBeRemovedIsReportedAndGoesAfterTheNextScan()
    {
        await using var host = await StartAsync();
        await DeleteAsync(host, await OwnAsync(host, "a"));

        using (WhisparrSyncHost.KeptFromRemoval(Assert.Single(Links(host))))
        {
            Assert.Equal(
                "1 waiting for a later job. 1 scene unmonitored because you deleted its file.",
                await RunAsync(host));
        }

        await host.EndLibraryScanAsync();
        Assert.Equal("1 link removed.", await RunAsync(host));
        Assert.Empty(Links(host));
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
            "2 links removed. 2 scenes unmonitored because you deleted their files.", await RunAsync(host));
    }

    [Fact]
    public async Task AVideoDeletedWhileTheJobRunsIsHandledByTheNextOne()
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

        Assert.Equal(Unmonitored, await RunAsync(host));
        Assert.Equal(2, CleanUps(host).Count);
        Assert.False(IsMonitored(host, "b"));
    }

    // The job reads the scenes of many links at once, so a sync can monitor one after that read.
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

    // The clock moves on with each folder the job reads.
    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public async Task ADeleteSoonAfterALongJobIsLeftForTheNextScanOrALaterDelete(bool scan)
    {
        var clock = new WaitingClock { Ahead = TimeSpan.FromHours(2) };
        await using var host = await StartAsync(clock: clock);
        var first = await OwnAsync(host, "a");
        var second = await OwnAsync(host, "b");
        await OwnAsync(host, "c");
        await DeleteAsync(host, first);
        clock.PassingAtEachRead = TimeSpan.FromMinutes(1);
        await RunAsync(host);
        clock.PassingAtEachRead = TimeSpan.Zero;

        await DeleteAsync(host, second, folder: "b");
        clock.Ahead += TimeSpan.FromMinutes(15);
        await ReportDeletedAsync(host);
        Assert.Single(CleanUps(host));

        if (scan)
        {
            await host.EndLibraryScanAsync();
        }
        else
        {
            clock.Ahead += TimeSpan.FromMinutes(15);
            await ReportDeletedAsync(host);
        }

        Assert.Equal(Unmonitored, await RunAsync(host));
        Assert.False(IsMonitored(host, "b"));
    }

    // Cove tells no extension about a video deleted while the extension was turned off.
    [Fact]
    public async Task TheFirstScanAfterAStartHandlesTheDeletesNoOneReported()
    {
        await using var host = await StartAsync();
        host.Whisparr.Holds(host.Whisparr.Knows("a"));
        await LeaveALinkAsync(host.LibraryFolder, "a");

        await host.EndLibraryScanAsync();
        Assert.Equal(Unmonitored, await RunAsync(host));

        await host.EndLibraryScanAsync();
        Assert.Single(CleanUps(host));
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public async Task ADeleteStartsNoJobBeforeTheSetupIsFinishedOrWithoutLinks(bool linked)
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

        Assert.EndsWith(", " + Unmonitored, ran.Summaries[^1], StringComparison.Ordinal);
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
            "1 link removed, then cancelled. 1 scene unmonitored because you deleted its file.", ran.Summaries[^1]);
        Assert.Equal(JobStatus.Cancelled, host.LastJob.Status);
        await host.EndLibraryScanAsync();
        await RunAsync(host);
        Assert.Empty(Links(host));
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

    // On one drive, so the file stays the one it was.
    private static async Task<string> MoveAsync(WhisparrSyncHost host, int video, string to)
    {
        var from = host.LibraryFolder + "/a/scene.mp4";
        Directory.CreateDirectory(Path.GetDirectoryName(to)!);
        File.Move(from, to);
        await host.Library.ForgetFileAsync(from);
        await host.Library.FileAsync(to, video, new FileInfo(to).Length);
        return to;
    }

    // A link whose file is gone, as an earlier run of Cove left it.
    private static async Task LeaveALinkAsync(string library, string remoteId)
    {
        var file = library + "/gone.mp4";
        await File.WriteAllTextAsync(file, "an invented scene", Ct);
        var folder = $"{library}/{TreePathGuard.TreeFolder}/{remoteId}";
        Directory.CreateDirectory(folder);
        WhisparrSyncHost.LinkAgain(
            file, TreePathGuard.LinkPathIn(folder, TreeLinkPort.Identify(file)!.Identity, file)!);
        File.Delete(file);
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

    private static IReadOnlyList<string> Links(WhisparrSyncHost host)
        => WhisparrSyncHost.LinksIn(host.LibraryFolder);

    private static bool IsMonitored(WhisparrSyncHost host, string remoteId)
        => host.Whisparr.SceneRow(remoteId)["monitored"]!.GetValue<bool>();

    private static IEnumerable<string> ExcludedTitles(WhisparrSyncHost host)
        => host.Whisparr.Exclusions.Select(row => row["movieTitle"]!.GetValue<string>());
}
