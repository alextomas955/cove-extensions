using System.Net;
using System.Text.Json.Nodes;
using Cove.Core.Entities;
using Cove.Plugins;
using Microsoft.EntityFrameworkCore;
using WhisparrSync.ChangedIds;
using WhisparrSync.Contracts;
using WhisparrSync.Deleting;
using WhisparrSync.LinkTree;
using WhisparrSync.Options;
using WhisparrSync.Setup;
using WhisparrSync.Tests.TestSupport;

namespace WhisparrSync.Tests.ChangedIds;

// The video has the scene "a" when Whisparr gets its file. Its ID then becomes "b", as Cove leaves it after
// each way to change it.
public sealed class MovedFilesTests
{
    private const string Unmonitored = "1 scene unmonitored because its video has another ID now.";

    private const string Left =
        "Whisparr can still have a file for 1 old scene. The next Cove scan or library sync tries again.";

    public enum Origin
    {
        Downloaded,
        Linked,
    }

    [Theory]
    [InlineData(Origin.Downloaded, "1 folder created, 1 file linked, 1 imported by Whisparr. " + Unmonitored)]
    [InlineData(
        Origin.Linked, "1 folder created, 1 file linked, 1 imported by Whisparr, 1 link removed. " + Unmonitored)]
    public async Task TheFileGoesToTheNewSceneAndTheOldOneIsUnmonitoredWithoutIt(Origin origin, string said)
    {
        await using var host = await StartAsync();
        var video = await GetAsync(host, origin);
        host.Whisparr.Holds(host.Whisparr.Knows("b"));

        await ChangeIdAsync(host, video);

        Assert.Equal(said, await RunAsync(host));
        AssertHasNoFile(host, "a");
        Assert.False(IsMonitored(host, "a"));
        Assert.True(IsMonitored(host, "b"));
        var link = Assert.Single(Links(host));
        Assert.StartsWith(FolderOf(host, "b"), link, StringComparison.Ordinal);
        Assert.Equal([WhisparrDouble.RootFolder + link[host.LibraryFolder.Length..]], FilesOf(host, "b"));
        Assert.True(WhisparrSyncHost.IsOneFile(FileOf(host), link));
        Assert.Empty(host.Whisparr.Exclusions);
        Assert.DoesNotContain(host.Whisparr.Requests, sent => sent.Method == HttpMethod.Delete);

        host.Whisparr.Forget();
        await ReportAsync(host, "updated", video);
        await host.EndLibraryScanAsync();
        await host.RunJobsAsync();
        Assert.Single(Moves(host));
        Assert.Empty(host.Whisparr.Writes);
    }

    // The user waits for the save, and Whisparr can be slow or off.
    [Fact]
    public async Task ASavedVideoWithANewIdAsksWhisparrNothingBeforeTheJob()
    {
        await using var host = await StartAsync(new MovableClock(DateTimeOffset.UtcNow));
        var video = await GetAsync(host, Origin.Linked);
        host.Clock.Advance(SetupReadingHold.Lifetime);

        await ChangeIdAsync(host, video);

        Assert.Empty(host.Whisparr.Requests);
        Assert.Single(Moves(host));
    }

    [Fact]
    public async Task AChangeMadeWhileWhisparrIsTooOldIsDoneOnceItIsUpdated()
    {
        await using var host = await StartAsync(new MovableClock(DateTimeOffset.UtcNow));
        var video = await GetAsync(host, Origin.Linked);
        host.Whisparr.Holds(host.Whisparr.Knows("b"));
        await RunningWorker.RunOnePassAsync(host);
        await host.RunJobsAsync();
        host.Whisparr.Forget();
        host.Whisparr.SystemStatus["version"] = WhisparrDouble.TooOldVersion;
        host.Clock.Advance(SetupReadingHold.Lifetime);

        await ChangeIdAsync(host, video);
        await host.RunJobsAsync();
        await RunningWorker.RunOnePassAsync(host);
        await host.RunJobsAsync();
        Assert.Empty(host.Whisparr.Writes);
        Assert.True(IsMonitored(host, "a"));

        host.Whisparr.SystemStatus["version"] = WhisparrDouble.SupportedVersion;
        host.Clock.Advance(SetupReadingHold.Lifetime);
        await RunningWorker.RunOnePassAsync(host);
        await host.RunJobsAsync();

        AssertHasNoFile(host, "a");
        Assert.False(IsMonitored(host, "a"));
        Assert.NotEmpty(FilesOf(host, "b"));
    }

    [Theory]
    [InlineData(Origin.Downloaded)]
    [InlineData(Origin.Linked)]
    public async Task WhisparrIsToldOfTheNewSceneWhenTheVideoIsDeletedAfterwards(Origin origin)
    {
        await using var host = await StartAsync();
        var video = await GetAsync(host, origin);
        host.Whisparr.Holds(host.Whisparr.Knows("b"));
        await ChangeIdAsync(host, video);
        await RunAsync(host);

        await DeleteAsync(host, video);

        Assert.Equal("1 link removed. 1 scene unmonitored because you deleted its file.", await RunAsync(host));
        Assert.False(IsMonitored(host, "b"));
        Assert.Empty(Links(host));
    }

    // It has nothing to give to the new scene.
    [Theory]
    [InlineData(Origin.Downloaded, false)]
    [InlineData(Origin.Downloaded, true)]
    [InlineData(Origin.Linked, false)]
    [InlineData(Origin.Linked, true)]
    public async Task AChangedVideoWithoutAFileLeavesTheOldSceneAlone(Origin origin, bool isDeletedInCove)
    {
        await using var host = await StartAsync();
        var video = await GetAsync(host, origin);
        host.Whisparr.Holds(host.Whisparr.Knows("b"));
        await using (var db = host.NewContext())
        {
            var files = db.VideoFiles.Where(file => file.VideoId == video);
            Assert.Equal(1, isDeletedInCove
                ? await files.ExecuteDeleteAsync(Ct)
                : await files.ExecuteUpdateAsync(file => file.SetProperty(one => one.VideoId, (int?)null), Ct));
        }

        await ChangeIdAsync(host, video);
        await host.EndLibraryScanAsync();
        await host.RunJobsAsync();

        Assert.Empty(Moves(host));
        Assert.True(IsMonitored(host, "a"));
    }

    // Whisparr goes back to its own name for the folder of a scene without a file, and reads all of it.
    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public async Task ALaterDownloadOfTheOldSceneIsLinkedSoWhisparrStopsReadingTheFolderWithTheMovedFile(
        bool whisparrHasTheNewScene)
    {
        await using var host = await StartAsync(new MovableClock(DateTimeOffset.UtcNow));
        var video = await GetAsync(host, Origin.Downloaded);
        if (whisparrHasTheNewScene)
        {
            host.Whisparr.Holds(host.Whisparr.Knows("b"));
        }

        await ChangeIdAsync(host, video);
        await RunAsync(host);
        await using var worker = await RunningWorker.StartWithAPassAsync(host);
        await host.RunJobsAsync();

        host.Whisparr.SceneRow("a")["path"] = WhisparrDouble.RootFolder + "/a";
        await host.DeliverTakenAsync(host.Whisparr.Downloads(
            "a", WhisparrDouble.RootFolder + "/a/later.mp4", DateTimeOffset.UtcNow));
        await worker.WakeAsync();
        await host.RunJobsAsync();

        var kept = OnDisk(host, Assert.Single(FilesOf(host, "a")));
        Assert.StartsWith(FolderOf(host, "a"), kept, StringComparison.Ordinal);
        Assert.True(WhisparrSyncHost.IsOneFile(FileOf(host, "later.mp4"), kept));
        Assert.True(File.Exists(FileOf(host)));
        Assert.Empty(host.Renamer.Events);
    }

    // While the scene is monitored and has no file, Whisparr downloads it.
    [Theory]
    [InlineData(Origin.Downloaded)]
    [InlineData(Origin.Linked)]
    public async Task NothingIsTakenFromTheOldSceneUntilWhisparrConfirmsThatItIsUnmonitored(Origin origin)
    {
        await using var host = await StartAsync();
        var video = await GetAsync(host, origin);
        host.Whisparr.Holds(host.Whisparr.Knows("b"));
        var held = FilesOf(host, "a");
        host.Whisparr.Answering = sent => sent.Method == HttpMethod.Patch
            ? WhisparrDouble.Json(HttpStatusCode.InternalServerError, "{}")
            : null;

        await ChangeIdAsync(host, video);

        Assert.EndsWith("imported by Whisparr. " + Left, await RunAsync(host), StringComparison.Ordinal);
        Assert.Equal(held, FilesOf(host, "a"));
        Assert.True(IsMonitored(host, "a"));
        Assert.Equal(origin is Origin.Linked ? 2 : 1, Links(host).Count);

        host.Whisparr.Answering = null;
        await host.EndLibraryScanAsync();
        Assert.EndsWith(Unmonitored, await RunAsync(host), StringComparison.Ordinal);
        AssertHasNoFile(host, "a");
        Assert.Single(Links(host));
    }

    [Theory]
    [InlineData(Origin.Downloaded)]
    [InlineData(Origin.Linked)]
    public async Task TheOldSceneStaysNotedUntilWhisparrRecordsNoFileForIt(Origin origin)
    {
        await using var host = await StartAsync();
        var video = await GetAsync(host, origin);
        host.Whisparr.Holds(host.Whisparr.Knows("b"));
        host.Whisparr.ReadsFoldersWhenAsked = false;

        await ChangeIdAsync(host, video);

        Assert.EndsWith(Unmonitored + " " + Left, await RunAsync(host), StringComparison.Ordinal);
        Assert.DoesNotContain(FilesOf(host, "a"), path => File.Exists(OnDisk(host, path)));

        host.Whisparr.ReadsFoldersWhenAsked = true;
        await host.EndLibraryScanAsync();
        await RunAsync(host);
        AssertHasNoFile(host, "a");
        Assert.Empty(await NotedAsync(host, "a"));
    }

    [Theory]
    [InlineData(Origin.Downloaded, "a restart")]
    [InlineData(Origin.Downloaded, "the worker")]
    [InlineData(Origin.Linked, "a restart")]
    [InlineData(Origin.Linked, "the worker")]
    public async Task AChangeMadeWhileWhisparrIsOffIsDoneOnceItAnswers(Origin origin, string how)
    {
        await using var host = await StartAsync(new MovableClock(DateTimeOffset.UtcNow));
        var video = await GetAsync(host, origin);
        host.Whisparr.Holds(host.Whisparr.Knows("b"));
        await RunningWorker.RunOnePassAsync(host);
        await host.RunJobsAsync();
        host.Whisparr.Unreachable = true;
        await ChangeIdAsync(host, video);
        await host.RunJobsAsync();
        if (how == "a restart")
        {
            await host.RestartAsync();
        }

        await RunningWorker.RunOnePassAsync(host);
        await host.RunJobsAsync();
        Assert.True(IsMonitored(host, "a"));

        host.Whisparr.Unreachable = false;
        await RunningWorker.RunOnePassAsync(host);
        await host.RunJobsAsync();

        AssertHasNoFile(host, "a");
        Assert.False(IsMonitored(host, "a"));
        Assert.NotEmpty(FilesOf(host, "b"));
    }

    [Theory]
    [InlineData(Origin.Downloaded)]
    [InlineData(Origin.Linked)]
    public async Task AnotherVideoOfTheOldSceneGivesItsFileAndTheSceneStaysMonitored(Origin origin)
    {
        await using var host = await StartAsync();
        var video = await GetAsync(host, origin);
        host.Whisparr.Holds(host.Whisparr.Knows("b"));
        var other = await host.AddFileAsync(
            host.LibraryFolder + "/other/scene.mp4", await host.Library.SceneAsync("a"));

        await ChangeIdAsync(host, video);
        await RunAsync(host);

        Assert.True(IsMonitored(host, "a"));
        Assert.All(FilesOf(host, "a"), path => Assert.StartsWith(
            FolderOf(host, "a"), OnDisk(host, path), StringComparison.Ordinal));
        Assert.Empty(await NotedAsync(host, "a", video));

        await host.SyncLibraryAsync();
        Assert.True(WhisparrSyncHost.IsOneFile(other, OnDisk(host, Assert.Single(FilesOf(host, "a")))));
        Assert.Equal(2, Links(host).Count);
    }

    // It has nothing to give, and Whisparr would download the scene.
    [Fact]
    public async Task AVideoWithoutAFileDoesNotKeepTheOldSceneMonitored()
    {
        await using var host = await StartAsync();
        var video = await GetAsync(host, Origin.Linked);
        host.Whisparr.Holds(host.Whisparr.Knows("b"));
        await host.Library.SceneAsync("a");

        await ChangeIdAsync(host, video);
        await RunAsync(host);

        Assert.False(IsMonitored(host, "a"));
        AssertHasNoFile(host, "a");
    }

    // Whisparr would delete the library's file of the first video for a better one of the old scene.
    [Fact]
    public async Task ALibrarySyncThatCannotLinkTheOtherVideoLeavesTheOldSceneToAJob()
    {
        await using var host = await StartAsync();
        var video = await GetAsync(host, Origin.Downloaded);
        host.Whisparr.Holds(host.Whisparr.Knows("b"));
        await host.Library.FileAsync(host.LibraryFolder + "/other/gone.mp4", await host.Library.SceneAsync("a"));
        await SetIdAsync(host, video, "b");

        await host.SyncLibraryAsync();
        await host.RunJobsAsync();
        await host.EndLibraryScanAsync();
        await host.RunJobsAsync();

        Assert.False(IsMonitored(host, "a"));
        AssertHasNoFile(host, "a");
    }

    [Theory]
    [InlineData(Origin.Downloaded)]
    [InlineData(Origin.Linked)]
    public async Task ANewSceneThatWhisparrDoesNotHaveIsNotAdded(Origin origin)
    {
        await using var host = await StartAsync();
        var video = await GetAsync(host, origin);
        host.Whisparr.Knows("b");

        await ChangeIdAsync(host, video);

        Assert.Contains(
            "Some files were not linked. Whisparr does not have their scenes. " + Unmonitored,
            await RunAsync(host),
            StringComparison.Ordinal);
        Assert.DoesNotContain(host.Whisparr.Scenes, scene => scene["foreignId"]!.GetValue<string>() == "b");
        AssertHasNoFile(host, "a");
        Assert.True(File.Exists(FileOf(host)));

        await host.SyncLibraryAsync();
        Assert.Single(FilesOf(host, "b"));
        AssertHasNoFile(host, "a");
    }

    [Fact]
    public async Task AnOldSceneThatWhisparrHasNoMoreOnlyLosesItsLink()
    {
        await using var host = await StartAsync();
        var video = await GetAsync(host, Origin.Linked);
        host.Whisparr.Holds(host.Whisparr.Knows("b"));
        host.Whisparr.LosesFile("a");
        host.Whisparr.Scenes.Remove(host.Whisparr.SceneRow("a"));

        await ChangeIdAsync(host, video);

        Assert.Equal(
            "1 folder created, 1 file linked, 1 imported by Whisparr, 1 link removed.", await RunAsync(host));
        Assert.StartsWith(FolderOf(host, "b"), Assert.Single(Links(host)), StringComparison.Ordinal);
        Assert.Empty(await NotedAsync(host, "a"));
    }

    [Fact]
    public async Task EveryFileOfTheVideoGoesWithIt()
    {
        await using var host = await StartAsync();
        var video = await GetAsync(host, Origin.Downloaded);
        await host.AddFileAsync(host.LibraryFolder + "/second/scene.mp4", video);
        await host.SyncLibraryAsync();
        Assert.Equal(2, Links(host).Count);
        host.Whisparr.Holds(host.Whisparr.Knows("b"));

        await ChangeIdAsync(host, video);
        await RunAsync(host);

        Assert.Equal(2, Links(host).Count);
        Assert.All(
            Links(host), link => Assert.StartsWith(FolderOf(host, "b"), link, StringComparison.Ordinal));
        AssertHasNoFile(host, "a");
        Assert.True(File.Exists(FileOf(host)) && File.Exists(host.LibraryFolder + "/second/scene.mp4"));
    }

    // Whisparr can download another file of the old scene before the job runs.
    [Fact]
    public async Task AFileThatOnlyWhisparrHasStaysWithTheOldScene()
    {
        await using var host = await StartAsync();
        var video = await GetAsync(host, Origin.Linked);
        host.Whisparr.Holds(host.Whisparr.Knows("b"));
        var own = FolderOf(host, "a") + "Harbour Lights.mp4";
        await File.WriteAllTextAsync(own, "an invented download", Ct);

        await ChangeIdAsync(host, video);
        await RunAsync(host);

        Assert.True(File.Exists(own));
        Assert.Equal(own, OnDisk(host, Assert.Single(FilesOf(host, "a"))));
        Assert.False(IsMonitored(host, "a"));
        Assert.Equal(2, Links(host).Count);
    }

    // Cove gave such a download its second name in the library.
    [Fact]
    public async Task ANameThatWhisparrGaveGoesWhereTheLibraryHasTheSameFile()
    {
        await using var host = await StartAsync();
        var video = await GetAsync(host, Origin.Linked);
        host.Whisparr.Holds(host.Whisparr.Knows("b"));
        WhisparrSyncHost.LinkAgain(FileOf(host), FolderOf(host, "a") + "Harbour Lights.mp4");

        await ChangeIdAsync(host, video);
        await RunAsync(host);

        AssertHasNoFile(host, "a");
        Assert.StartsWith(FolderOf(host, "b"), Assert.Single(Links(host)), StringComparison.Ordinal);
        Assert.True(File.Exists(FileOf(host)));
    }

    [Fact]
    public async Task ALinkThatCoveHasAsTheFileOfTheVideoStays()
    {
        await using var host = await StartAsync();
        var video = await GetAsync(host, Origin.Linked);
        host.Whisparr.Holds(host.Whisparr.Knows("b"));
        var link = Assert.Single(Links(host));
        await host.Library.ForgetFileAsync(FileOf(host));
        await host.Library.FileAsync(link, video);
        File.Delete(FileOf(host));

        await ChangeIdAsync(host, video);
        await RunAsync(host);

        Assert.True(File.Exists(link));
    }

    // Its drive can be away, or Renamer can have just given it another name.
    [Theory]
    [InlineData(Origin.Downloaded)]
    [InlineData(Origin.Linked)]
    public async Task AChangeWaitsWhileTheLibraryFileCannotBeRead(Origin origin)
    {
        await using var host = await StartAsync();
        var video = await GetAsync(host, origin);
        host.Whisparr.Holds(host.Whisparr.Knows("b"));
        File.Move(FileOf(host), FileOf(host, "renamed.mp4"));
        var links = Links(host);

        await ChangeIdAsync(host, video);
        Assert.EndsWith(Unmonitored + " " + Left, await RunAsync(host), StringComparison.Ordinal);
        Assert.Equal(links, Links(host));

        await host.Library.ForgetFileAsync(FileOf(host));
        await host.Library.FileAsync(FileOf(host, "renamed.mp4"), video);
        await ReportAsync(host, "updated", video);
        await RunAsync(host);
        Assert.StartsWith(FolderOf(host, "b"), Assert.Single(Links(host)), StringComparison.Ordinal);
        AssertHasNoFile(host, "a");
    }

    [Theory]
    [InlineData(Origin.Downloaded)]
    [InlineData(Origin.Linked)]
    public async Task AnIdThatIsChangedBackMovesTheFileBack(Origin origin)
    {
        await using var host = await StartAsync();
        var video = await GetAsync(host, origin);
        host.Whisparr.Holds(host.Whisparr.Knows("b"));
        await ChangeIdAsync(host, video);
        await RunAsync(host);

        await ChangeIdAsync(host, video, "a");
        await RunAsync(host);

        AssertHasNoFile(host, "b");
        Assert.False(IsMonitored(host, "b"));
        Assert.Single(FilesOf(host, "a"));
        Assert.StartsWith(FolderOf(host, "a"), Assert.Single(Links(host)), StringComparison.Ordinal);
    }

    [Fact]
    public async Task AnIdThatIsChangedBackBeforeTheJobRunsChangesNothing()
    {
        await using var host = await StartAsync();
        var video = await GetAsync(host, Origin.Downloaded);
        host.Whisparr.Holds(host.Whisparr.Knows("b"));
        await ChangeIdAsync(host, video);
        await ChangeIdAsync(host, video, "a");

        Assert.Equal("No file had to move.", await RunAsync(host));

        Assert.Empty(host.Whisparr.Writes);
        Assert.Equal([WhisparrDouble.RootFolder + "/a/scene.mp4"], FilesOf(host, "a"));
    }

    // Each is a video whose scene in Whisparr nothing names any more, or whose scene did not change.
    [Theory]
    [InlineData("the ID was removed")]
    [InlineData("only an ID of another source is left")]
    [InlineData("a second ID was added")]
    [InlineData("the ID is spelled in capitals")]
    [InlineData("the title changed")]
    public async Task NoJobStartsWhereTheVideoHasNoOtherSingleId(string how)
    {
        await using var host = await StartAsync();
        var video = await GetAsync(host, Origin.Linked);
        await using (var db = host.NewContext())
        {
            var held = await db.Set<VideoRemoteId>().SingleAsync(row => row.VideoId == video, Ct);
            switch (how)
            {
                case "the ID was removed":
                    db.Remove(held);
                    break;
                case "only an ID of another source is left":
                    db.Remove(held);
                    db.Add(new VideoRemoteId { VideoId = video, Endpoint = "https://theporndb.net/graphql", RemoteId = "b" });
                    break;
                case "a second ID was added":
                    db.Add(new VideoRemoteId { VideoId = video, Endpoint = LibrarySeed.StashDb, RemoteId = "b" });
                    break;
                case "the ID is spelled in capitals":
                    held.RemoteId = "A";
                    break;
                default:
                    break;
            }

            await db.SaveChangesAsync(Ct);
        }

        await ReportAsync(host, "updated", video);
        await host.EndLibraryScanAsync();

        Assert.Empty(Moves(host));
    }

    // The file of a movie is not the file of the scene, so no later download of that scene may replace it.
    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task AMovieStaysAMovieWhenItsVideoGetsTheIdOfAScene(bool wasLinkedAsAScene)
    {
        await using var host = await StartAsync();
        await host.StoreOptionsAsync(
            await host.StoredOptionsAsync() with { UpgradeBehavior = UpgradeBehavior.Replace });
        int video;
        if (wasLinkedAsAScene)
        {
            video = await GetAsync(host, Origin.Linked);
            Assert.Equal(video, await host.TakeMovieAsync(host.Whisparr.HoldsMovie(), "/a/scene.mp4"));
            await SetIdAsync(host, video, "b");
        }
        else
        {
            video = await host.TakeMovieAsync(host.Whisparr.HoldsMovie(), "/a/scene.mp4");
            await host.GiveSceneIdAsync(video, "b");
        }

        host.Whisparr.Holds(host.Whisparr.Knows("b"));
        host.Whisparr.Forget();
        await ReportAsync(host, "updated", video);
        await host.EndLibraryScanAsync();
        await host.RunJobsAsync();
        await host.SyncLibraryAsync();

        Assert.Empty(Moves(host));
        Assert.DoesNotContain(
            host.Whisparr.Requests,
            sent => Uri.UnescapeDataString(sent.Address + sent.Body).Contains("movie:", StringComparison.Ordinal));

        await host.DeliverTakenAsync(host.Whisparr.Downloads(
            "b", WhisparrDouble.RootFolder + "/b/better.mp4", DateTimeOffset.UtcNow));

        Assert.Equal(FileOf(host), Assert.Single(await host.FilesAsync(), file => file.VideoId == video).Path);
        Assert.Equal(VideoItemType.Movie, (await host.GetAsync<SceneDetailView>($"scene/{video}")).ItemType);
    }

    // Whisparr's newest import is read again on each pass.
    [Fact]
    public async Task WhisparrsHistoryDoesNotBringTheOldSceneBack()
    {
        await using var host = await StartAsync(new MovableClock(DateTimeOffset.UtcNow));
        var video = await GetAsync(host, Origin.Downloaded);
        host.Whisparr.Holds(host.Whisparr.Knows("b"));
        await RunningWorker.RunOnePassAsync(host);
        await ChangeIdAsync(host, video);
        await host.RunJobsAsync();

        await RunningWorker.RunOnePassAsync(host);

        Assert.Empty(await NotedAsync(host, "a"));
        Assert.NotEmpty(await NotedAsync(host, "b", video));
        AssertHasNoFile(host, "a");
        Assert.Empty(await host.RefusedAsync());
    }

    // Whisparr can download the same wrong release again, and the history then names a later import than the
    // first change.
    [Fact]
    public async Task TheHistoryDoesNotBringTheOldSceneBackAfterASecondDownloadOfItEither()
    {
        await using var host = await StartAsync(new MovableClock(DateTimeOffset.UtcNow));
        var first = await GetAsync(host, Origin.Downloaded);
        await RunningWorker.RunOnePassAsync(host);
        await ChangeIdAsync(host, first);
        await host.RunJobsAsync();
        host.Clock.Advance(TimeSpan.FromMinutes(5));
        host.Whisparr.SceneRow("a")["path"] = WhisparrDouble.RootFolder + "/a";
        await host.DeliverTakenAsync(host.Whisparr.Downloads(
            "a", WhisparrDouble.RootFolder + "/a/again.mp4", host.Clock.GetUtcNow()));
        var second = Assert.Single(await host.FilesAsync(), file => file.Path == FileOf(host, "again.mp4"))
            .VideoId!.Value;
        host.Clock.Advance(TimeSpan.FromMinutes(5));
        await host.HoldSetupAsync();

        await ChangeIdAsync(host, second, "c");
        await host.RunJobsAsync();
        await RunningWorker.RunOnePassAsync(host);

        Assert.Empty(await NotedAsync(host, "a"));
        Assert.Equal([second], await NotedAsync(host, "c"));
    }

    // Renamer is active, so a download waits to be linked before its name changes.
    [Fact]
    public async Task ADownloadThatStillWaitsForItsLinkIsNotLinkedToTheOldScene()
    {
        await using var host = await StartAsync(new MovableClock(DateTimeOffset.UtcNow));
        host.Renamer.Install();
        var video = await GetAsync(host, Origin.Downloaded, runsJobs: false);
        host.Whisparr.Holds(host.Whisparr.Knows("b"));
        await ChangeIdAsync(host, video);
        await host.RunJobsAsync();

        await RunningWorker.RunOnePassAsync(host);
        await host.RunJobsAsync();

        AssertHasNoFile(host, "a");
        Assert.StartsWith(FolderOf(host, "b"), Assert.Single(Links(host)), StringComparison.Ordinal);
    }

    // With this setting two jobs link the file.
    [Fact]
    public async Task LinkingAfterEachScanGivesTheSameResult()
    {
        await using var host = await StartAsync();
        var video = await GetAsync(host, Origin.Linked);
        host.Whisparr.Holds(host.Whisparr.Knows("b"));
        await host.PutAsync<JsonObject>("settings", new { linkAfterScan = true });
        await host.HoldSetupAsync();

        await ChangeIdAsync(host, video);
        await host.EndLibraryScanAsync();
        await host.RunJobsAsync();

        AssertHasNoFile(host, "a");
        Assert.Single(FilesOf(host, "b"));
        Assert.Single(Links(host));
    }

    [Theory]
    [InlineData(Origin.Downloaded)]
    [InlineData(Origin.Linked)]
    public async Task ALibrarySyncDoesTheSameForAChangeThatNoJobTook(Origin origin)
    {
        await using var host = await StartAsync();
        var video = await GetAsync(host, origin);
        host.Whisparr.Holds(host.Whisparr.Knows("b"));
        await SetIdAsync(host, video, "b");

        var run = await host.SyncLibraryAsync(alsoMonitor: true);

        Assert.Contains(Unmonitored, run.Summaries[^1], StringComparison.Ordinal);
        AssertHasNoFile(host, "a");
        Assert.False(IsMonitored(host, "a"));
        Assert.True(IsMonitored(host, "b"));
        Assert.Single(Links(host));
    }

    // Whisparr downloads a monitored scene that has no file, and it can fail an import that it accepted.
    [Theory]
    [InlineData(Origin.Downloaded)]
    [InlineData(Origin.Linked)]
    public async Task ALibrarySyncMonitorsTheNewSceneOnlyOnceWhisparrHasTheFile(Origin origin)
    {
        await using var host = await StartAsync();
        var video = await GetAsync(host, origin);
        host.Whisparr.Knows("b");
        host.Whisparr.FailsImports = true;
        await SetIdAsync(host, video, "b");

        await host.SyncLibraryAsync(alsoMonitor: true);

        AssertHasNoFile(host, "a");
        Assert.Equal((false, false), (IsMonitored(host, "a"), IsMonitored(host, "b")));
        Assert.True(File.Exists(FileOf(host)));

        host.Whisparr.FailsImports = false;
        await host.SyncLibraryAsync(alsoMonitor: true);

        Assert.Single(FilesOf(host, "b"));
        Assert.Equal((false, true), (IsMonitored(host, "a"), IsMonitored(host, "b")));
    }

    // The walk read the old ID, so only a job offers the new scene. The test's database takes no change while
    // the walk reads the library. So the ID changes when the root folders are read again after it, and the
    // clock goes on to make the sync read them.
    [Theory]
    [InlineData(Origin.Downloaded)]
    [InlineData(Origin.Linked)]
    public async Task AChangeWhileALibrarySyncRunsIsLeftToItsOwnJob(Origin origin)
    {
        await using var host = await StartAsync();
        var video = await GetAsync(host, origin);
        host.Whisparr.Holds(host.Whisparr.Knows("b"));
        var isOffered = false;
        var isChanged = false;
        host.Whisparr.Arriving = async sent =>
        {
            if (!isOffered
                && sent.Is(HttpMethod.Post, "movie/list")
                && sent.Body!.Contains("\"a\"", StringComparison.Ordinal))
            {
                isOffered = true;
                ((WaitingClock)host.Services.GetService(typeof(TimeProvider))!).Ahead += TimeSpan.FromHours(2);
            }

            if (isOffered && !isChanged && sent.Is(HttpMethod.Get, "rootfolder"))
            {
                isChanged = true;
                await ChangeIdAsync(host, video);
            }
        };

        var run = await host.SyncLibraryAsync();

        Assert.True(isChanged);
        Assert.EndsWith(Unmonitored, run.Summaries[^1], StringComparison.Ordinal);
        Assert.Single(FilesOf(host, "b"));
        AssertHasNoFile(host, "a");
        Assert.False(IsMonitored(host, "a"));
        Assert.StartsWith(FolderOf(host, "b"), Assert.Single(Links(host)), StringComparison.Ordinal);
    }

    // The walk gave the new scene no file, so nothing says that Whisparr has it there.
    [Theory]
    [InlineData(Origin.Downloaded)]
    [InlineData(Origin.Linked)]
    public async Task AChangedVideoThatALibrarySyncCouldNotLinkKeepsItsOldSceneUntilAJobTakesIt(Origin origin)
    {
        await using var host = await StartAsync();
        var video = await GetAsync(host, origin);
        host.Whisparr.Holds(host.Whisparr.Knows("b"));
        var away = FileOf(host) + "-away";
        File.Move(FileOf(host), away);
        await SetIdAsync(host, video, "b");

        await host.SyncLibraryAsync();
        Assert.True(IsMonitored(host, "a"));
        Assert.Equal([video], await NotedAsync(host, "a"));

        File.Move(away, FileOf(host));
        await host.EndLibraryScanAsync();
        await host.RunJobsAsync();
        Assert.False(IsMonitored(host, "a"));
        AssertHasNoFile(host, "a");
        Assert.Single(FilesOf(host, "b"));
    }

    // Whisparr imports nothing for a scene that is in no root folder.
    [Fact]
    public async Task TheOldSceneGoesBackToItsRootFolder()
    {
        const string Below = WhisparrDouble.RootFolder + "/scenes";
        await using var host = await StartAsync();
        host.Whisparr.RootFolders.Single()!["path"] = Below;
        await host.PutAsync<JsonObject>(
            "addressing/folder-mappings",
            new { coveRoot = host.LibraryFolder, instancePath = WhisparrDouble.RootFolder });
        ((WaitingClock)host.Services.GetService(typeof(TimeProvider))!).Ahead += TimeSpan.FromHours(2);
        await host.HoldSetupAsync();
        host.Whisparr.Holds(host.Whisparr.Knows("a"), rootFolder: Below)["path"] = Below + "/a";
        await host.DeliverTakenAsync(host.Whisparr.Downloads("a", Below + "/a/scene.mp4", DateTimeOffset.UtcNow));
        await host.RunJobsAsync();
        var file = host.LibraryFolder + "/scenes/a/scene.mp4";
        var video = Assert.Single(await host.FilesAsync(), one => one.Path == file).VideoId!.Value;
        host.Whisparr.Holds(host.Whisparr.Knows("b"), rootFolder: Below);

        await ChangeIdAsync(host, video);
        Assert.EndsWith(Unmonitored, await RunAsync(host), StringComparison.Ordinal);

        Assert.StartsWith(
            Below + "/", host.Whisparr.SceneRow("a")["path"]!.GetValue<string>(), StringComparison.Ordinal);
        Assert.Empty(FilesOf(host, "a"));
        Assert.Empty(await NotedAsync(host, "a"));
    }

    // In Whisparr a deleted file of a linked scene is only its link.
    [Fact]
    public async Task AnOldSceneWhoseLinkWasDeletedInWhisparrBeforeIsUnmonitoredToo()
    {
        await using var host = await StartAsync();
        var video = await GetAsync(host, Origin.Linked);
        host.Whisparr.Holds(host.Whisparr.Knows("b"));
        File.Delete(Assert.Single(Links(host)));
        host.Whisparr.LosesFile("a");

        await ChangeIdAsync(host, video);

        Assert.EndsWith(Unmonitored, await RunAsync(host), StringComparison.Ordinal);
        Assert.False(IsMonitored(host, "a"));
        Assert.Single(FilesOf(host, "b"));
        Assert.Empty(await NotedAsync(host, "a"));
    }

    // Its folder for links is away too, and comes back with it. The setup check stops the job where Whisparr
    // still has a root folder there.
    [Fact]
    public async Task AChangeIsNotFinishedWhileTheDriveWithTheLinkIsAway()
    {
        await using var host = await StartAsync();
        host.Whisparr.HoldsRootFolder("/config/second");
        var library = host.AddLibraryFolder("/config/second");
        host.Whisparr.Knows("a");
        var video = await host.Library.SceneAsync("a");
        await host.AddFileAsync(library + "/a/scene.mp4", video);
        await host.SyncLibraryAsync();
        host.Whisparr.LosesFile("a");
        host.Whisparr.RootFolders.RemoveAt(1);
        ((WaitingClock)host.Services.GetService(typeof(TimeProvider))!).Ahead += TimeSpan.FromHours(2);
        var away = library + "-away";
        Directory.Move(library, away);
        await host.HoldSetupAsync();

        await ChangeIdAsync(host, video);

        Assert.EndsWith(Left, await RunAsync(host), StringComparison.Ordinal);
        Assert.Equal([video], await NotedAsync(host, "a"));

        Directory.Move(away, library);
        await host.EndLibraryScanAsync();
        await host.RunJobsAsync();
        Assert.Empty(await NotedAsync(host, "a"));
        Assert.Empty(Directory.EnumerateFiles($"{library}/{TreePathGuard.TreeFolder}/a"));
    }

    [Fact]
    public async Task ManyChangedVideosAreAllTakenByOneJob()
    {
        await using var host = await StartAsync();
        const int Videos = 205;
        Directory.CreateDirectory(host.LibraryFolder + "/many");
        await using (var db = host.NewContext())
        {
            for (var number = 1; number <= Videos; number++)
            {
                var video = await host.Library.SceneAsync($"new-{number}");
                var file = $"{host.LibraryFolder}/many/{number}.mp4";
                await File.WriteAllTextAsync(file, "an invented video", Ct);
                await host.Library.FileAsync(file, video);
                db.Add(new LinkedSceneEntity { RemoteId = $"old-{number}", VideoId = video });
            }

            db.Add(new LinkedSceneEntity { RemoteId = "of a deleted video", VideoId = int.MaxValue });
            await db.SaveChangesAsync(Ct);
        }

        await host.EndLibraryScanAsync();
        await host.RunJobsAsync();

        Assert.Single(Moves(host));
        await using var after = host.NewContext();
        var noted = await after.Set<LinkedSceneEntity>().Select(row => row.RemoteId).ToListAsync(Ct);
        Assert.Equal(Videos, noted.Count);
        Assert.All(noted, remoteId => Assert.StartsWith("new-", remoteId, StringComparison.Ordinal));
    }

    // Whisparr can have downloaded the new scene too. Each is then noted with every file of the video.
    [Fact]
    public async Task ADownloadThatIsNotedForBothScenesIsNotedForTheNewOneAlone()
    {
        await using var host = await StartAsync();
        var video = await GetAsync(host, Origin.Downloaded);
        host.Whisparr.Holds(host.Whisparr.Knows("b"));
        await using (var db = host.NewContext())
        {
            db.Add(new DownloadedFileEntity { RemoteId = "b", Path = FileOf(host), VideoId = video });
            await db.SaveChangesAsync(Ct);
        }

        await ChangeIdAsync(host, video);
        await RunAsync(host);

        Assert.Empty(await NotedAsync(host, "a"));
        Assert.Equal([video], await NotedAsync(host, "b"));
        AssertHasNoFile(host, "a");
    }

    [Theory]
    [InlineData(Origin.Downloaded)]
    [InlineData(Origin.Linked)]
    public async Task AnIdThatIsCorrectedWhileTheJobRunsLeavesTheSceneInBetweenAlone(Origin origin)
    {
        await using var host = await StartAsync();
        var video = await GetAsync(host, origin);
        host.Whisparr.Holds(host.Whisparr.Knows("b"))["path"] = WhisparrDouble.RootFolder + "/b";
        host.Whisparr.Holds(host.Whisparr.Knows("c"));
        var isChanged = ChangesWhileTheJobRuns(host, video, "c");

        await ChangeIdAsync(host, video);
        await host.RunJobsAsync();
        await host.RunJobsAsync();

        Assert.True(isChanged());
        AssertWasLeftAlone(host, "b");
        AssertHasNoFile(host, "a");
        Assert.False(IsMonitored(host, "a"));
        Assert.Single(FilesOf(host, "c"));
        Assert.Empty(await NotedAsync(host, "b"));
    }

    [Theory]
    [InlineData(Origin.Downloaded)]
    [InlineData(Origin.Linked)]
    public async Task AnIdThatIsPutBackWhileTheJobRunsKeepsTheFileWithTheFirstScene(Origin origin)
    {
        await using var host = await StartAsync();
        var video = await GetAsync(host, origin);
        host.Whisparr.Holds(host.Whisparr.Knows("b"))["path"] = WhisparrDouble.RootFolder + "/b";
        var isChanged = ChangesWhileTheJobRuns(host, video, "a");

        await ChangeIdAsync(host, video);
        await host.RunJobsAsync();
        await host.RunJobsAsync();

        Assert.True(isChanged());
        Assert.True(IsMonitored(host, "a"));
        Assert.Single(FilesOf(host, "a"));
        AssertWasLeftAlone(host, "b");
        Assert.Equal([video], await NotedAsync(host, "a"));
        Assert.Empty(await NotedAsync(host, "b"));

        await DeleteAsync(host, video);
        await host.RunJobsAsync();
        Assert.False(IsMonitored(host, "a"));
        AssertWasLeftAlone(host, "b");
    }

    // Cove handles the events of the kept and the deleted video side by side.
    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task AMergeThatKeepsOnlyTheOtherIdMovesADownloadedFileToThatScene(bool cleansUpFirst)
    {
        await using var host = await StartAsync();
        var video = await GetAsync(host, Origin.Downloaded);
        host.Whisparr.Holds(host.Whisparr.Knows("b"));
        var kept = await host.Library.SceneAsync("b");
        await host.AddFileAsync(host.LibraryFolder + "/b/own.mp4", kept);
        await host.SyncLibraryAsync();
        await host.RunJobsAsync();

        await MergeAsync(host, video, kept, cleansUpFirst);

        Assert.Contains(
            (await host.RunJobsAsync()).Summaries,
            said => said?.EndsWith(Unmonitored, StringComparison.Ordinal) is true);
        AssertHasNoFile(host, "a");
        Assert.False(IsMonitored(host, "a"));
        Assert.Empty(await NotedAsync(host, "a"));
        Assert.Equal(2, Links(host).Count);
        Assert.All(
            Links(host), link => Assert.StartsWith(FolderOf(host, "b"), link, StringComparison.Ordinal));
        Assert.True(File.Exists(FileOf(host)));
        Assert.Empty(host.Whisparr.Exclusions);
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task AMergeMovesTheFileOfADownloadThatWasNotedWithoutItsFileInCove(bool cleansUpFirst)
    {
        await using var host = await StartAsync();
        var video = await GetAsync(host, Origin.Downloaded);
        host.Whisparr.Holds(host.Whisparr.Knows("b"));
        await UpdateFromAVersionThatDidNotNoteTheFilesAsync(host);

        await MergeAsync(host, video, await host.Library.SceneAsync("b"), cleansUpFirst);
        await host.RunJobsAsync();

        AssertHasNoFile(host, "a");
        Assert.False(IsMonitored(host, "a"));
        Assert.True(WhisparrSyncHost.IsOneFile(FileOf(host), OnDisk(host, Assert.Single(FilesOf(host, "b")))));
        Assert.Empty(host.Whisparr.Exclusions);
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task AfterAMergeAnotherVideoOfTheOldSceneGivesItsFileAndTheSceneStaysMonitored(
        bool cleansUpFirst)
    {
        await using var host = await StartAsync();
        var video = await GetAsync(host, Origin.Downloaded);
        host.Whisparr.Holds(host.Whisparr.Knows("b"));
        var other = await host.AddFileAsync(
            host.LibraryFolder + "/other/scene.mp4", await host.Library.SceneAsync("a"));
        var kept = await host.Library.SceneAsync("b");

        await MergeAsync(host, video, kept, cleansUpFirst);
        await RunAsync(host);

        Assert.True(IsMonitored(host, "a"));
        var held = OnDisk(host, Assert.Single(FilesOf(host, "a")));
        Assert.StartsWith(FolderOf(host, "a"), held, StringComparison.Ordinal);
        Assert.True(WhisparrSyncHost.IsOneFile(other, held));
        Assert.True(WhisparrSyncHost.IsOneFile(FileOf(host), OnDisk(host, Assert.Single(FilesOf(host, "b")))));
        Assert.Empty(await NotedAsync(host, "a", kept));
    }

    [Theory]
    [InlineData(Origin.Downloaded)]
    [InlineData(Origin.Linked)]
    public async Task AMergeThatKeepsTheIdOfTheSceneChangesNothingInWhisparr(Origin origin)
    {
        await using var host = await StartAsync();
        var video = await GetAsync(host, origin);
        var held = FilesOf(host, "a");

        await MergeAsync(host, video, await host.Library.SceneAsync("a"), cleansUpFirst: false);
        await host.EndLibraryScanAsync();
        await host.RunJobsAsync();

        Assert.Empty(Moves(host));
        Assert.True(IsMonitored(host, "a"));
        Assert.Equal(held, FilesOf(host, "a"));
    }

    // Cove then deletes the merged video as it deletes any other, and its file stays on disk.
    [Theory]
    [InlineData(Origin.Downloaded)]
    [InlineData(Origin.Linked)]
    public async Task AMergeThatTakesTheFileOutOfCoveLeavesTheOldSceneWithItsFile(Origin origin)
    {
        await using var host = await StartAsync();
        var video = await GetAsync(host, origin);
        host.Whisparr.Holds(host.Whisparr.Knows("b"));
        var held = FilesOf(host, "a");
        var kept = await host.Library.SceneAsync("b");
        await host.AddFileAsync(host.LibraryFolder + "/b/own.mp4", kept);

        await ReportAsync(host, "updated", kept);
        await DeleteAsync(host, video, keepsFile: true);
        await host.EndLibraryScanAsync();
        await host.RunJobsAsync();

        Assert.True(IsMonitored(host, "a"));
        Assert.Equal(held, FilesOf(host, "a"));
        Assert.All(held, path => Assert.True(File.Exists(OnDisk(host, path))));
    }

    // The clean-up of the deleted video waits for Whisparr meanwhile.
    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task AnotherFileUnderThePathOfADeletedOneDoesNotTakeItsScene(bool isUpdatedAfterTheDelete)
    {
        await using var host = await StartAsync();
        var video = await GetAsync(host, Origin.Downloaded);
        host.Whisparr.Holds(host.Whisparr.Knows("b"));
        var another = await host.Library.SceneAsync("b");
        await host.AddFileAsync(host.LibraryFolder + "/b/own.mp4", another);
        await host.StoreOptionsAsync(
            await host.StoredOptionsAsync() with { DeletedFileBehavior = DeletedFileBehavior.KeepMonitored });
        host.Whisparr.Unreachable = true;
        await DeleteAsync(host, video);
        await host.RunJobsAsync();
        if (isUpdatedAfterTheDelete)
        {
            await UpdateFromAVersionThatDidNotNoteTheFilesAsync(host);
        }

        await host.AddFileAsync(FileOf(host), another);
        host.Whisparr.Unreachable = false;

        await ReportAsync(host, "updated", another);
        await host.EndLibraryScanAsync();
        await host.RunJobsAsync();

        Assert.True(IsMonitored(host, "a"));
    }

    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    private static async Task<WhisparrSyncHost> StartAsync(TimeProvider? clock = null)
    {
        var host = await WhisparrSyncHost.StartSetUpAsync(clock ?? new WaitingClock());
        await host.HoldSetupAsync();
        return host;
    }

    private static string FileOf(WhisparrSyncHost host, string name = "scene.mp4")
        => $"{host.LibraryFolder}/a/{name}";

    private static string FolderOf(WhisparrSyncHost host, string remoteId)
        => $"{host.LibraryFolder}/{TreePathGuard.TreeFolder}/{remoteId}/";

    private static string OnDisk(WhisparrSyncHost host, string instancePath)
        => host.LibraryFolder + instancePath[WhisparrDouble.RootFolder.Length..];

    /// <summary>Has Cove own a file of the monitored scene "a", and answers its video.</summary>
    private static async Task<int> GetAsync(WhisparrSyncHost host, Origin origin, bool runsJobs = true)
    {
        int video;
        if (origin is Origin.Downloaded)
        {
            var scene = host.Whisparr.Holds(host.Whisparr.Knows("a"));
            scene["path"] = WhisparrDouble.RootFolder + "/a";
            await host.DeliverTakenAsync(host.Whisparr.Downloads(
                "a", WhisparrDouble.RootFolder + "/a/scene.mp4", DateTimeOffset.UtcNow));
            video = Assert.Single(await host.FilesAsync(), file => file.Path == FileOf(host)).VideoId!.Value;
        }
        else
        {
            host.Whisparr.Knows("a");
            video = await host.Library.SceneAsync("a");
            await host.AddFileAsync(FileOf(host), video);
            await host.SyncLibraryAsync(alsoMonitor: true);
        }

        if (runsJobs)
        {
            await host.RunJobsAsync();
        }

        Assert.True(IsMonitored(host, "a"));
        Assert.Single(FilesOf(host, "a"));
        host.Whisparr.Forget();
        return video;
    }

    private static async Task ChangeIdAsync(WhisparrSyncHost host, int video, string to = "b")
    {
        await SetIdAsync(host, video, to);
        await ReportAsync(host, "updated", video);
    }

    /// <summary>Changes the ID once, when the job asks Whisparr for the scene "b". Answers whether it did.
    /// </summary>
    private static Func<bool> ChangesWhileTheJobRuns(WhisparrSyncHost host, int video, string to)
    {
        var isChanged = false;
        host.Whisparr.Arriving = async sent =>
        {
            if (!isChanged && sent.Method == HttpMethod.Get && sent.Query("foreignId") == "b")
            {
                isChanged = true;
                await ChangeIdAsync(host, video, to);
            }
        };
        return () => isChanged;
    }

    private static async Task SetIdAsync(WhisparrSyncHost host, int video, string to)
    {
        await using var db = host.NewContext();
        await db.Set<VideoRemoteId>().Where(row => row.VideoId == video)
            .ExecuteUpdateAsync(row => row.SetProperty(one => one.RemoteId, to), Ct);
    }

    /// <summary>As Cove merges: the files go to the kept video, and the other one is deleted.</summary>
    private static async Task MergeAsync(WhisparrSyncHost host, int gone, int kept, bool cleansUpFirst)
    {
        await using (var db = host.NewContext())
        {
            await db.VideoFiles.Where(file => file.VideoId == gone)
                .ExecuteUpdateAsync(file => file.SetProperty(one => one.VideoId, kept), Ct);
            await db.Set<VideoRemoteId>().Where(row => row.VideoId == gone).ExecuteDeleteAsync(Ct);
            Assert.Equal(1, await db.Videos.Where(row => row.Id == gone).ExecuteDeleteAsync(Ct));
        }

        if (cleansUpFirst)
        {
            await ReportAsync(host, "deleted", gone);
            await host.RunJobsAsync();
            await ReportAsync(host, "updated", kept);
        }
        else
        {
            await ReportAsync(host, "updated", kept);
            await ReportAsync(host, "deleted", gone);
        }
    }

    /// <summary>Starts with what such a version stored: the row of a download does not say which file of Cove
    /// it is, and no scene is noted as linked.</summary>
    private static async Task UpdateFromAVersionThatDidNotNoteTheFilesAsync(WhisparrSyncHost host)
    {
        await using (var db = host.NewContext())
        {
            Assert.Equal(1, await db.Set<DownloadedFileEntity>()
                .ExecuteUpdateAsync(row => row.SetProperty(one => one.FileId, (int?)null), Ct));
            await db.Set<LinkedSceneEntity>().ExecuteDeleteAsync(Ct);
        }

        await host.RestartAsync();
    }

    private static async Task DeleteAsync(WhisparrSyncHost host, int video, bool keepsFile = false)
    {
        await using (var db = host.NewContext())
        {
            await db.VideoFiles.Where(file => file.VideoId == video).ExecuteDeleteAsync(Ct);
            await db.Set<VideoRemoteId>().Where(row => row.VideoId == video).ExecuteDeleteAsync(Ct);
            Assert.Equal(1, await db.Videos.Where(row => row.Id == video).ExecuteDeleteAsync(Ct));
        }

        if (!keepsFile)
        {
            File.Delete(FileOf(host));
        }

        ((WaitingClock)host.Services.GetService(typeof(TimeProvider))!).Ahead += TimeSpan.FromHours(2);
        await ReportAsync(host, "deleted", video);
    }

    private static Task ReportAsync(WhisparrSyncHost host, string what, int video)
        => host.Extension.OnEventAsync(new ExtensionEvent("video." + what, "video", video), Ct);

    private static async Task<string> RunAsync(WhisparrSyncHost host)
        => (await host.RunJobsAsync()).Summaries[^1];

    private static List<EnqueuedJob> Moves(WhisparrSyncHost host)
        => [.. host.Jobs.Enqueued.Where(job => job.Type == $"ext:{host.Extension.Id}:move-files-to-new-scenes")];

    private static IReadOnlyList<string> Links(WhisparrSyncHost host)
        => WhisparrSyncHost.LinksIn(host.LibraryFolder);

    /// <summary>The files Whisparr records for the scene, as it spells them.</summary>
    private static IReadOnlyList<string> FilesOf(WhisparrSyncHost host, string remoteId)
    {
        var id = host.Whisparr.SceneRow(remoteId)["id"]!.GetValue<int>();
        return [.. host.Whisparr.SceneFiles
            .Where(file => file["movieId"]!.GetValue<int>() == id)
            .Select(file => file["path"]!.GetValue<string>())];
    }

    private static void AssertHasNoFile(WhisparrSyncHost host, string remoteId)
    {
        Assert.Empty(FilesOf(host, remoteId));
        Assert.StartsWith(
            FolderOf(host, remoteId),
            OnDisk(host, host.Whisparr.SceneRow(remoteId)["path"]!.GetValue<string>()) + "/",
            StringComparison.Ordinal);
    }

    private static void AssertWasLeftAlone(WhisparrSyncHost host, string remoteId)
    {
        Assert.True(IsMonitored(host, remoteId));
        Assert.Empty(FilesOf(host, remoteId));
        Assert.Equal(
            WhisparrDouble.RootFolder + "/" + remoteId,
            host.Whisparr.SceneRow(remoteId)["path"]!.GetValue<string>());
    }

    /// <summary>The videos noted for the scene, of its downloads and its links.</summary>
    private static async Task<IReadOnlyList<int>> NotedAsync(
        WhisparrSyncHost host, string remoteId, int? video = null)
    {
        await using var db = host.NewContext();
        var noted = await db.Set<DownloadedFileEntity>().Where(row => row.RemoteId == remoteId)
            .Select(row => row.VideoId).ToListAsync(Ct);
        noted.AddRange(await db.Set<LinkedSceneEntity>().Where(row => row.RemoteId == remoteId)
            .Select(row => row.VideoId).ToListAsync(Ct));
        return [.. noted.Distinct().Where(id => video is null || id == video)];
    }

    private static bool IsMonitored(WhisparrSyncHost host, string remoteId)
        => host.Whisparr.SceneRow(remoteId)["monitored"]!.GetValue<bool>();
}
