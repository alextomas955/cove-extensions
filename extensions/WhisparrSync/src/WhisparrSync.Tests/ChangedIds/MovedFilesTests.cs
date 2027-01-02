using System.Net;
using System.Text.Json.Nodes;
using Cove.Core.Entities;
using Cove.Plugins;
using Microsoft.EntityFrameworkCore;
using WhisparrSync.Contracts;
using WhisparrSync.Deleting;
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
    [InlineData(Origin.Downloaded)]
    [InlineData(Origin.Linked)]
    public async Task TheFileGoesToTheNewSceneAndTheOldOneIsUnmonitoredWithoutIt(Origin origin)
    {
        await using var host = await StartAsync();
        var video = await GetAsync(host, origin);
        host.Whisparr.Holds(host.Whisparr.Knows("b"));

        await ChangeIdAsync(host, video);

        Assert.Equal("1 file linked. " + Unmonitored, await RunAsync(host));
        AssertHasNoFile(host, "a");
        Assert.False(IsMonitored(host, "a"));
        Assert.True(IsMonitored(host, "b"));
        Assert.Equal([WhisparrDouble.RootFolder + "/own/scene.mp4"], FilesOf(host, "b"));
        Assert.True(File.Exists(FileOf(host)));
        Assert.Empty(host.Whisparr.Exclusions);

        // An import can fail after Whisparr accepted it, so the next scan looks at how it ended.
        host.Whisparr.Forget();
        for (var scans = 0; scans < 2; scans++)
        {
            await ReportAsync(host, "updated", video);
            await host.EndLibraryScanAsync();
            await host.RunJobsAsync();
        }

        Assert.Equal(2, Moves(host).Count);
        Assert.Empty(host.Whisparr.Writes);
    }

    [Theory]
    [InlineData("another ID")]
    [InlineData("another place")]
    public async Task ASceneWhoseImportFailsInWhisparrGetsItsFileAfterTheNextScan(string change)
    {
        await using var host = await StartAsync();
        var video = await GetAsync(host, Origin.Linked);
        host.Whisparr.Holds(host.Whisparr.Knows("b"));
        host.Whisparr.FailsImports = true;
        if (change is "another ID")
        {
            await ChangeIdAsync(host, video);
        }
        else
        {
            host.Whisparr.LosesFile("a");
            await host.MoveInCoveAsync(video, host.LibraryFolder + "/own/renamed.mp4");
        }

        await RunAsync(host);
        Assert.Empty(host.Whisparr.SceneFiles);

        host.Whisparr.FailsImports = false;
        await host.EndLibraryScanAsync();
        await RunAsync(host);

        Assert.Single(FilesOf(host, change is "another ID" ? "b" : "a"));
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

        Assert.Equal("1 scene unmonitored because you deleted its file.", await RunAsync(host));
        Assert.False(IsMonitored(host, "b"));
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

    // Whisparr goes back to its own name for the folder of a scene without a file.
    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public async Task ALaterDownloadOfTheOldSceneInTheSameFolderLeavesTheMovedFileWithItsScene(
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

        await host.DeliverTakenAsync(host.Whisparr.Downloads(
            "a", WhisparrDouble.RootFolder + "/own/later.mp4", DateTimeOffset.UtcNow));
        await worker.WakeAsync();
        await host.RunJobsAsync();

        Assert.Equal([WhisparrDouble.RootFolder + "/own/later.mp4"], FilesOf(host, "a"));
        Assert.True(File.Exists(FileOf(host)));
        if (whisparrHasTheNewScene)
        {
            Assert.Equal([WhisparrDouble.RootFolder + "/own/scene.mp4"], FilesOf(host, "b"));
        }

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

        Assert.EndsWith(Left, await RunAsync(host), StringComparison.Ordinal);
        Assert.Equal(held, FilesOf(host, "a"));
        Assert.True(IsMonitored(host, "a"));

        host.Whisparr.Answering = null;
        await host.EndLibraryScanAsync();
        Assert.EndsWith(Unmonitored, await RunAsync(host), StringComparison.Ordinal);
        AssertHasNoFile(host, "a");
        Assert.Single(FilesOf(host, "b"));
    }

    [Theory]
    [InlineData(Origin.Downloaded)]
    [InlineData(Origin.Linked)]
    public async Task TheOldSceneStaysNotedUntilWhisparrRecordsNoFileForIt(Origin origin)
    {
        await using var host = await StartAsync();
        var video = await GetAsync(host, origin);
        host.Whisparr.Holds(host.Whisparr.Knows("b"));
        host.Whisparr.Answering = sent => sent.Method == HttpMethod.Delete ? WhisparrDouble.Error() : null;

        await ChangeIdAsync(host, video);

        Assert.EndsWith(Unmonitored + " " + Left, await RunAsync(host), StringComparison.Ordinal);
        Assert.Equal([video], await NotedAsync(host, "a"));

        host.Whisparr.Answering = null;
        await host.EndLibraryScanAsync();
        await RunAsync(host);
        AssertHasNoFile(host, "a");
        Assert.Empty(await NotedAsync(host, "a"));
        Assert.True(File.Exists(FileOf(host)));
    }

    // Whisparr remembers a file that it lost itself, and gives it back to its scene when it reads the folder.
    [Theory]
    [InlineData(Origin.Downloaded)]
    [InlineData(Origin.Linked)]
    public async Task TheOldSceneDoesNotGetTheFileBackWhenWhisparrReadsTheFolderForAnotherScene(Origin origin)
    {
        await using var host = await StartAsync();
        var video = await GetAsync(host, origin);
        host.Whisparr.Knows("b");
        host.Whisparr.Holds(host.Whisparr.Knows("c"))["path"] = WhisparrDouble.RootFolder + "/own";

        await ChangeIdAsync(host, video);
        await RunAsync(host);
        host.Whisparr.Rescans("c");

        AssertHasNoFile(host, "a");
        Assert.NotEqual(WhisparrDouble.RootFolder + "/own", host.Whisparr.SceneRow("a")["path"]!.GetValue<string>());
    }

    [Theory]
    [InlineData("the file itself")]
    [InlineData("another file of the same name")]
    public async Task AFileInAFolderNamedByTheOldIdStaysOnDisk(string which)
    {
        await using var host = await StartAsync();
        host.Whisparr.Knows("a");
        var video = await host.Library.SceneAsync("a");
        var own = host.LibraryFolder + (which == "the file itself" ? "/a/scene.mp4" : "/own/scene.mp4");
        await host.AddFileAsync(own, video);
        await host.SyncLibraryAsync(alsoMonitor: true);
        await host.RunJobsAsync();
        Assert.Single(FilesOf(host, "a"));
        var named = host.LibraryFolder + "/a/scene.mp4";
        if (!File.Exists(named))
        {
            await host.AddFileAsync(named, await host.Library.SceneAsync("c"));
        }

        host.Whisparr.Holds(host.Whisparr.Knows("b"));

        await ChangeIdAsync(host, video);
        await RunAsync(host);

        AssertHasNoFile(host, "a");
        Assert.True(File.Exists(named));
        Assert.True(File.Exists(own));
    }

    // Whisparr can still use the folder that the scene got when it gave up its file.
    [Fact]
    public async Task ALaterFileInTheFolderOfASceneWithoutAFileStaysOnDisk()
    {
        await using var host = await StartAsync();
        var video = await GetAsync(host, Origin.Downloaded);
        host.Whisparr.Holds(host.Whisparr.Knows("b"));
        await ChangeIdAsync(host, video);
        await RunAsync(host);
        var folder = host.Whisparr.SceneRow("a")["path"]!.GetValue<string>();
        var later = host.LibraryFolder + folder[WhisparrDouble.RootFolder.Length..] + "/scene.mp4";
        await host.DeliverTakenAsync(host.Whisparr.Downloads("a", folder + "/scene.mp4", DateTimeOffset.UtcNow));
        await host.RunJobsAsync();
        var second = Assert.Single(await host.FilesAsync(), file => file.Path == later).VideoId!.Value;

        await ChangeIdAsync(host, second);
        await RunAsync(host);

        AssertHasNoFile(host, "a");
        Assert.True(File.Exists(later));
    }

    // Renamer gives a file another name where its own one is taken.
    [Theory]
    [InlineData(Origin.Downloaded, "/own")]
    [InlineData(Origin.Linked, "/own")]
    [InlineData(Origin.Downloaded, "/shared")]
    [InlineData(Origin.Linked, "/shared")]
    public async Task ASceneNeverGetsTheFileThatHasTheOldNameOfItsOwn(Origin origin, string folder)
    {
        await using var host = await StartAsync();
        var video = await GetAsync(host, origin);

        await host.MoveInCoveAsync(video, $"{host.LibraryFolder}{folder}/scene (1).mp4");
        var another = $"{host.LibraryFolder}{folder}/scene.mp4";
        await host.AddFileAsync(another, await host.Library.SceneAsync("c"));
        await File.WriteAllTextAsync(another, "another video", Ct);

        Assert.Equal("1 file linked.", await RunAsync(host));
        Assert.Equal([$"{WhisparrDouble.RootFolder}{folder}/scene (1).mp4"], FilesOf(host, "a"));
        Assert.True(IsMonitored(host, "a"));
        Assert.True(File.Exists(another));
        Assert.True(File.Exists($"{host.LibraryFolder}{folder}/scene (1).mp4"));
    }

    // The scene would be without a file, and Whisparr would download it again.
    [Fact]
    public async Task ASceneKeepsItsRecordWhileWhisparrReadsNoQualityFromTheFile()
    {
        await using var host = await StartAsync();
        var video = await GetAsync(host, Origin.Linked);
        host.Whisparr.Answering = sent => sent.Is(HttpMethod.Get, "manualimport") ? WhisparrDouble.Error() : null;

        await host.MoveInCoveAsync(video, host.LibraryFolder + "/shared/scene (1).mp4");
        await host.AddFileAsync(host.LibraryFolder + "/shared/scene.mp4", await host.Library.SceneAsync("c"));
        await RunAsync(host);

        Assert.Equal([WhisparrDouble.RootFolder + "/own/scene.mp4"], FilesOf(host, "a"));
        Assert.True(IsMonitored(host, "a"));
    }

    [Fact]
    public async Task ASceneIsGivenItsFileOnlyOnceWhisparrLetGoOfTheOldOne()
    {
        await using var host = await StartAsync();
        var video = await GetAsync(host, Origin.Linked);
        host.Whisparr.Answering = sent => sent.Method == HttpMethod.Delete ? WhisparrDouble.Error() : null;

        await host.MoveInCoveAsync(video, host.LibraryFolder + "/shared/scene (1).mp4");
        await host.AddFileAsync(host.LibraryFolder + "/shared/scene.mp4", await host.Library.SceneAsync("c"));

        Assert.Equal("0 files linked, 1 scene not confirmed by Whisparr.", await RunAsync(host));
        Assert.DoesNotContain(FilesOf(host, "a"), path => path.Contains("/shared/", StringComparison.Ordinal));

        host.Whisparr.Answering = null;
        await ReportAsync(host, "updated", video);
        await RunAsync(host);
        Assert.Equal([WhisparrDouble.RootFolder + "/shared/scene (1).mp4"], FilesOf(host, "a"));
    }

    // The import would find the scene in its new folder, and copy the file there.
    [Fact]
    public async Task TheOldSceneKeepsItsFolderWhileAnImportForItWaits()
    {
        await using var host = await StartAsync();
        var video = await GetAsync(host, Origin.Linked);
        host.Whisparr.Holds(host.Whisparr.Knows("b"));
        var import = host.Whisparr.HoldsCommand("ManualImport", "files", 1, "queued");
        import["body"]!["files"] = new JsonArray(
            new JsonObject { ["movieId"] = host.Whisparr.SceneRow("a")["id"]!.GetValue<int>() });

        await ChangeIdAsync(host, video);

        Assert.EndsWith(Unmonitored + " " + Left, await RunAsync(host), StringComparison.Ordinal);
        Assert.Equal(
            WhisparrDouble.RootFolder + "/own", host.Whisparr.SceneRow("a")["path"]!.GetValue<string>());

        import["status"] = "completed";
        await host.EndLibraryScanAsync();
        await RunAsync(host);
        AssertHasNoFile(host, "a");
        Assert.Single(FilesOf(host, "b"));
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
        await host.AddFileAsync(
            host.LibraryFolder + "/other/scene.mp4", await host.Library.SceneAsync("a"));

        await ChangeIdAsync(host, video);
        await RunAsync(host);

        Assert.True(IsMonitored(host, "a"));
        Assert.Equal([WhisparrDouble.RootFolder + "/other/scene.mp4"], FilesOf(host, "a"));
        Assert.Equal([WhisparrDouble.RootFolder + "/own/scene.mp4"], FilesOf(host, "b"));
        Assert.Empty(await NotedAsync(host, "a", video));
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

    // Whisparr would record one file for both scenes, and delete it for a better one of the old scene.
    [Theory]
    [InlineData("a library sync")]
    [InlineData("a link of the scene")]
    [InlineData("a link of the studio")]
    public async Task TheNewSceneGetsNoFileWhileTheOldOneStillHasIt(string giver)
    {
        await using var host = await StartAsync();
        var video = await GetAsync(host, Origin.Linked);
        var studio = await host.AddStudioAsync("s", monitored: true);
        await host.Library.ChangeAsync<Video>(video, one => one.StudioId = studio);
        host.Whisparr.Holds(host.Whisparr.Knows("b"));
        host.Whisparr.Answering = sent => sent.Method == HttpMethod.Patch ? WhisparrDouble.Error() : null;
        await SetIdAsync(host, video, "b");

        var ran = giver switch
        {
            "a library sync" => await host.SyncLibraryAsync(),
            "a link of the studio" => await host.LinkEntityAsync(coveId: studio),
            _ => await LinkSceneAsync(host, video),
        };

        Assert.Contains(
            "Some files were not linked, because Whisparr still has them for their video's old scene.",
            ran.Summaries[^1],
            StringComparison.Ordinal);
        Assert.Single(FilesOf(host, "a"));
        AssertHasNoFile(host, "b");
    }

    // Whisparr would be moved to the older file now and back to the newer one later.
    [Fact]
    public async Task AnOlderFileOfTheNewSceneIsNotGivenWhileTheOldSceneHasTheNewerOne()
    {
        await using var host = await StartAsync();
        await host.AddFileAsync(host.LibraryFolder + "/older/scene.mp4", await host.Library.SceneAsync("b"));
        var video = await GetAsync(host, Origin.Linked);
        host.Whisparr.Holds(host.Whisparr.Knows("b"));
        host.Whisparr.Answering = sent => sent.Method == HttpMethod.Patch ? WhisparrDouble.Error() : null;
        await SetIdAsync(host, video, "b");

        await host.SyncLibraryAsync();

        AssertHasNoFile(host, "b");
        Assert.DoesNotContain("/older", host.Whisparr.SceneRow("b")["path"]!.GetValue<string>(), StringComparison.Ordinal);
    }

    [Fact]
    public async Task ANewerFileOfTheNewSceneIsGivenWhileTheOldSceneHasTheOlderOne()
    {
        await using var host = await StartAsync();
        var video = await GetAsync(host, Origin.Linked);
        await host.AddFileAsync(host.LibraryFolder + "/newer/scene.mp4", await host.Library.SceneAsync("b"));
        host.Whisparr.Holds(host.Whisparr.Knows("b"))["path"] = WhisparrDouble.RootFolder + "/own";
        host.Whisparr.Answering = sent => sent.Method == HttpMethod.Patch ? WhisparrDouble.Error() : null;
        await SetIdAsync(host, video, "b");

        await host.SyncLibraryAsync();

        Assert.Equal([WhisparrDouble.RootFolder + "/newer/scene.mp4"], FilesOf(host, "b"));
    }

    // The first video has the newest file, and its old scene does not give it up yet.
    [Theory]
    [InlineData("b", "newer", "is moved too")]
    [InlineData("d", "elsewhere", "is moved too")]
    [InlineData("d", "own", "stays")]
    public async Task ASecondVideoOfTheNewSceneDoesNotGiveItTheFileThatAnOldSceneStillHas(
        string firstEndsWith, string folder, string secondFile)
    {
        await using var host = await StartAsync();
        var second = await GetAsync(host, Origin.Linked);
        host.Whisparr.Knows("c");
        var first = await host.Library.SceneAsync("c");
        await host.AddFileAsync(host.LibraryFolder + "/newer/scene.mp4", first);
        await host.SyncLibraryAsync(alsoMonitor: true);
        await host.RunJobsAsync();
        host.Whisparr.Holds(host.Whisparr.Knows("b"));
        var refused = $"movie/{host.Whisparr.SceneRow("c")["id"]}";
        host.Whisparr.Answering = sent => sent.Is(HttpMethod.Patch, refused) ? WhisparrDouble.Error() : null;
        await SetIdAsync(host, first, "b");
        await SetIdAsync(host, second, "b");
        if (secondFile == "stays")
        {
            await ReportAsync(host, "updated", second);
        }
        else
        {
            await host.MoveInCoveAsync(second, host.LibraryFolder + "/elsewhere/scene.mp4");
        }

        await RunAsync(host);
        AssertHasNoFile(host, "a");
        Assert.Single(FilesOf(host, "c"));
        Assert.Empty(FilesOf(host, "b"));
        Assert.True(IsMonitored(host, "b"));

        await host.EndLibraryScanAsync();
        Assert.Contains(
            "Some files were not linked, because Whisparr still has them for their video's old scene.",
            await RunAsync(host),
            StringComparison.Ordinal);

        host.Whisparr.Answering = null;
        host.Whisparr.Knows("d");
        await SetIdAsync(host, first, firstEndsWith);
        await host.EndLibraryScanAsync();
        await RunAsync(host);
        await host.EndLibraryScanAsync();
        await host.RunJobsAsync();
        AssertHasNoFile(host, "c");
        Assert.Equal([$"{WhisparrDouble.RootFolder}/{folder}/scene.mp4"], FilesOf(host, "b"));
    }

    [Fact]
    public async Task TwoVideosThatChangeIdsWithEachOtherChangeFilesAndBothScenesStayMonitored()
    {
        await using var host = await StartAsync();
        var one = await GetAsync(host, Origin.Linked);
        host.Whisparr.Knows("b");
        var other = await host.Library.SceneAsync("b");
        await host.AddFileAsync(host.LibraryFolder + "/other/scene.mp4", other);
        await host.SyncLibraryAsync(alsoMonitor: true);
        await host.RunJobsAsync();
        await SetIdAsync(host, one, "b");
        await ChangeIdAsync(host, other, to: "a");

        await RunAsync(host);

        Assert.Equal([WhisparrDouble.RootFolder + "/other/scene.mp4"], FilesOf(host, "a"));
        Assert.Equal([WhisparrDouble.RootFolder + "/own/scene.mp4"], FilesOf(host, "b"));
        Assert.Equal((true, true), (IsMonitored(host, "a"), IsMonitored(host, "b")));
    }

    [Fact]
    public async Task ASyncSaysThatTheFileOfAChangedVideoIsNotOnDisk()
    {
        await using var host = await StartAsync();
        var video = await GetAsync(host, Origin.Linked);
        host.Whisparr.Holds(host.Whisparr.Knows("b"));
        File.Delete(FileOf(host));
        await SetIdAsync(host, video, "b");

        Assert.Contains(
            "Some files were not linked, because they are not on disk.",
            (await host.SyncLibraryAsync()).Summaries[^1],
            StringComparison.Ordinal);
    }

    [Fact]
    public async Task ASceneSpelledInAnotherCaseIsNoOldScene()
    {
        await using var host = await StartAsync();
        var video = await GetAsync(host, Origin.Linked);
        await SetIdAsync(host, video, "A");

        Assert.DoesNotContain(
            "the scene that the video had before",
            (await host.SyncLibraryAsync()).Summaries[^1],
            StringComparison.Ordinal);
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
            "Some files were not linked, because Whisparr does not have their scenes. " + Unmonitored,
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
    public async Task AnOldSceneThatWhisparrHasNoMoreNeedsNoChange()
    {
        await using var host = await StartAsync();
        var video = await GetAsync(host, Origin.Linked);
        host.Whisparr.Holds(host.Whisparr.Knows("b"));
        host.Whisparr.LosesFile("a");
        host.Whisparr.Scenes.Remove(host.Whisparr.SceneRow("a"));

        await ChangeIdAsync(host, video);

        Assert.Equal("1 file linked.", await RunAsync(host));
        Assert.Single(FilesOf(host, "b"));
        Assert.Empty(await NotedAsync(host, "a"));
    }

    [Fact]
    public async Task NoFileOfTheVideoStaysWithTheOldScene()
    {
        await using var host = await StartAsync();
        var video = await GetAsync(host, Origin.Downloaded);
        await host.AddFileAsync(host.LibraryFolder + "/second/scene.mp4", video);
        await host.SyncLibraryAsync();
        host.Whisparr.Holds(host.Whisparr.Knows("b"));

        await ChangeIdAsync(host, video);
        await RunAsync(host);

        Assert.Single(FilesOf(host, "b"));
        AssertHasNoFile(host, "a");
        Assert.True(File.Exists(FileOf(host)) && File.Exists(host.LibraryFolder + "/second/scene.mp4"));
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

        await ChangeIdAsync(host, video);
        Assert.EndsWith("they are not on disk. " + Left, await RunAsync(host), StringComparison.Ordinal);
        Assert.True(IsMonitored(host, "a"));

        await using (var db = host.NewContext())
        {
            (await db.VideoFiles.SingleAsync(file => file.VideoId == video, Ct)).Basename = "renamed.mp4";
            await db.SaveChangesAsync(Ct);
        }

        await ReportAsync(host, "updated", video);
        await RunAsync(host);
        Assert.Equal([WhisparrDouble.RootFolder + "/own/renamed.mp4"], FilesOf(host, "b"));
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
    }

    [Fact]
    public async Task AnIdThatIsChangedBackBeforeTheJobRunsChangesNothing()
    {
        await using var host = await StartAsync();
        var video = await GetAsync(host, Origin.Downloaded);
        host.Whisparr.Holds(host.Whisparr.Knows("b"));
        await ChangeIdAsync(host, video);
        await ChangeIdAsync(host, video, "a");

        Assert.Equal("No file had to change.", await RunAsync(host));

        Assert.Empty(host.Whisparr.Writes);
        Assert.Equal([WhisparrDouble.RootFolder + "/own/scene.mp4"], FilesOf(host, "a"));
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
            Assert.Equal(video, await host.TakeMovieAsync(host.Whisparr.HoldsMovie(), "/own/scene.mp4"));
            await SetIdAsync(host, video, "b");
        }
        else
        {
            video = await host.TakeMovieAsync(host.Whisparr.HoldsMovie(), "/own/scene.mp4");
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
        await host.DeliverTakenAsync(host.Whisparr.Downloads(
            "a", WhisparrDouble.RootFolder + "/own/again.mp4", host.Clock.GetUtcNow()));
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

    // With this setting two jobs link the file.
    [Fact]
    public async Task LinkingAfterEachScanGivesTheSameResult()
    {
        await using var host = await StartAsync();
        var video = await GetAsync(host, Origin.Linked);
        host.Whisparr.Holds(host.Whisparr.Knows("b"));
        await host.PutAsync<JsonObject>("settings", new { newVideoBehavior = "link" });
        await host.HoldSetupAsync();

        await ChangeIdAsync(host, video);
        await host.EndLibraryScanAsync();
        await host.RunJobsAsync();

        AssertHasNoFile(host, "a");
        Assert.Single(FilesOf(host, "b"));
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
        Assert.Single(FilesOf(host, "b"));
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
        host.Whisparr.Holds(host.Whisparr.Knows("a"), rootFolder: Below);
        await host.DeliverTakenAsync(host.Whisparr.Downloads("a", Below + "/own/scene.mp4", DateTimeOffset.UtcNow));
        await host.RunJobsAsync();
        var file = host.LibraryFolder + "/scenes/own/scene.mp4";
        var video = Assert.Single(await host.FilesAsync(), one => one.Path == file).VideoId!.Value;
        host.Whisparr.Holds(host.Whisparr.Knows("b"), rootFolder: Below);

        await ChangeIdAsync(host, video);
        Assert.EndsWith(Unmonitored, await RunAsync(host), StringComparison.Ordinal);

        Assert.StartsWith(
            Below + "/", host.Whisparr.SceneRow("a")["path"]!.GetValue<string>(), StringComparison.Ordinal);
        Assert.Empty(FilesOf(host, "a"));
        Assert.Empty(await NotedAsync(host, "a"));
    }

    [Fact]
    public async Task AnOldSceneThatWhisparrHasNoFileForIsUnmonitoredToo()
    {
        await using var host = await StartAsync();
        var video = await GetAsync(host, Origin.Linked);
        host.Whisparr.Holds(host.Whisparr.Knows("b"));
        host.Whisparr.LosesFile("a");

        await ChangeIdAsync(host, video);

        Assert.EndsWith(Unmonitored, await RunAsync(host), StringComparison.Ordinal);
        Assert.False(IsMonitored(host, "a"));
        Assert.Single(FilesOf(host, "b"));
        Assert.Empty(await NotedAsync(host, "a"));
    }

    [Theory]
    [InlineData(Origin.Downloaded, "/own/A Title.mp4")]
    [InlineData(Origin.Linked, "/own/A Title.mp4")]
    [InlineData(Origin.Downloaded, "/elsewhere/A Title.mp4")]
    [InlineData(Origin.Linked, "/elsewhere/A Title.mp4")]
    public async Task WhisparrRecordsAFileUnderTheNameAndInTheFolderThatItGetsInCove(Origin origin, string to)
    {
        await using var host = await StartAsync();
        var video = await GetAsync(host, origin);

        await host.MoveInCoveAsync(video, host.LibraryFolder + to);

        Assert.Equal("1 file linked.", await RunAsync(host));
        Assert.Equal([WhisparrDouble.RootFolder + to], FilesOf(host, "a"));

        // Whisparr keeps the quality of the file with its record.
        Assert.DoesNotContain(host.Whisparr.Writes, sent => sent.Method == HttpMethod.Delete);
        Assert.True(IsMonitored(host, "a"));
        Assert.True(File.Exists(host.LibraryFolder + to));

        host.Whisparr.Forget();
        await ReportAsync(host, "updated", video);
        await host.EndLibraryScanAsync();
        await host.RunJobsAsync();
        Assert.Single(Moves(host));
        Assert.Empty(host.Whisparr.Writes);
    }

    // Whisparr would download the scene again, because its own file is gone.
    [Theory]
    [InlineData(Origin.Downloaded)]
    [InlineData(Origin.Linked)]
    public async Task ASceneIsUnmonitoredWhenItsFileMovesToWhereWhisparrCannotUseIt(Origin origin)
    {
        await using var host = await StartAsync();
        var video = await GetAsync(host, origin);
        host.Whisparr.HoldsRootFolder("/config/second");
        var unseen = host.AddLibraryFolder("/config/second");
        host.Whisparr.RootFolders.RemoveAt(1);

        await host.MoveInCoveAsync(video, unseen + "/own/scene.mp4");

        Assert.Contains(
            "1 scene unmonitored because Whisparr cannot use its file where it is now.",
            await RunAsync(host),
            StringComparison.Ordinal);
        Assert.False(IsMonitored(host, "a"));
        Assert.Empty(FilesOf(host, "a"));
        Assert.True(File.Exists(unseen + "/own/scene.mp4"));

        host.Whisparr.Forget();
        await ReportAsync(host, "updated", video);
        await host.EndLibraryScanAsync();
        await host.RunJobsAsync();
        Assert.Empty(host.Whisparr.Writes);
    }

    // Whisparr lets only scenes share a folder.
    [Theory]
    [InlineData(Origin.Downloaded)]
    [InlineData(Origin.Linked)]
    public async Task ASceneIsUnmonitoredWhenItsFileMovesToTheFolderOfAMovie(Origin origin)
    {
        await using var host = await StartAsync();
        var video = await GetAsync(host, origin);
        var movie = host.Whisparr.Holds(host.Whisparr.Knows("movie"));
        movie["itemType"] = "movie";
        movie["path"] = WhisparrDouble.RootFolder + "/movie";

        await host.MoveInCoveAsync(video, host.LibraryFolder + "/movie/scene.mp4");

        Assert.Contains(
            "1 scene unmonitored because Whisparr cannot use its file where it is now.",
            await RunAsync(host),
            StringComparison.Ordinal);
        Assert.False(IsMonitored(host, "a"));
        Assert.True(File.Exists(host.LibraryFolder + "/movie/scene.mp4"));
    }

    // Whisparr had read the old folder before it was told, so it gets the file by an import.
    [Theory]
    [InlineData(Origin.Downloaded)]
    [InlineData(Origin.Linked)]
    public async Task AMovedFileIsGivenAgainAfterWhisparrGaveNoAnswerToItsImport(Origin origin)
    {
        await using var host = await StartAsync(new MovableClock(DateTimeOffset.UtcNow));
        var video = await GetAsync(host, origin);
        await RunningWorker.RunOnePassAsync(host);
        await host.RunJobsAsync();
        host.Whisparr.LosesFile("a");
        host.Whisparr.Answering = sent => sent.Is(HttpMethod.Post, "command") && sent.Json!["name"]!.GetValue<string>() == "ManualImport"
            ? WhisparrDouble.Error()
            : null;

        await host.MoveInCoveAsync(video, host.LibraryFolder + "/elsewhere/A Title.mp4");
        await host.RunJobsAsync();
        Assert.True(IsMonitored(host, "a"));
        Assert.Empty(FilesOf(host, "a"));

        host.Whisparr.Answering = null;
        host.Clock.Advance(SetupReadingHold.Lifetime);
        await RunningWorker.RunOnePassAsync(host);
        await host.RunJobsAsync();
        Assert.Equal([WhisparrDouble.RootFolder + "/elsewhere/A Title.mp4"], FilesOf(host, "a"));
        Assert.True(IsMonitored(host, "a"));
    }

    // The setup check stops the job where Whisparr still has a root folder there.
    [Fact]
    public async Task AChangeIsNotFinishedWhileTheDriveWithTheFileIsAway()
    {
        await using var host = await StartAsync();
        host.Whisparr.HoldsRootFolder("/config/second");
        var library = host.AddLibraryFolder("/config/second");
        host.Whisparr.Knows("a");
        var video = await host.Library.SceneAsync("a");
        await host.AddFileAsync(library + "/own/scene.mp4", video);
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
                db.Add(new DownloadedFileEntity
                {
                    RemoteId = $"old-{number}",
                    Path = file,
                    VideoId = video,
                    FileId = await host.Library.FileAsync(file, video),
                });
            }

            db.Add(new DownloadedFileEntity { RemoteId = "of a deleted video", Path = "/gone.mp4", VideoId = int.MaxValue });
            await db.SaveChangesAsync(Ct);
        }

        await host.EndLibraryScanAsync();
        await host.RunJobsAsync();

        Assert.Single(Moves(host));
        await using var after = host.NewContext();
        var noted = await after.Set<DownloadedFileEntity>().Where(row => row.VideoId != int.MaxValue)
            .Select(row => row.RemoteId).ToListAsync(Ct);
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

    // The job started for the other name, and the old scene is for the next job to take the file from.
    [Theory]
    [InlineData(Origin.Downloaded)]
    [InlineData(Origin.Linked)]
    public async Task AnIdThatIsChangedWhileTheJobTellsOfAnotherNameIsLeftToTheNextJob(Origin origin)
    {
        await using var host = await StartAsync();
        var video = await GetAsync(host, origin);
        host.Whisparr.Holds(host.Whisparr.Knows("b"));
        await host.MoveInCoveAsync(video, FileOf(host, "renamed.mp4"));
        var isChanged = ChangesWhileTheJobRuns(host, video, "b", whenAsked: "a");

        var ran = await host.RunJobsAsync();

        Assert.True(isChanged());
        Assert.Equal(["No file had to change.", "1 file linked. " + Unmonitored], ran.Summaries);
        AssertHasNoFile(host, "a");
        Assert.Equal([WhisparrDouble.RootFolder + "/own/renamed.mp4"], FilesOf(host, "b"));
    }

    [Theory]
    [InlineData(Origin.Downloaded)]
    [InlineData(Origin.Linked)]
    public async Task AnIdThatIsPutBackWhileTheJobRunsLeavesTheSceneInBetweenAloneAndASyncGivesTheFirstOneItsFile(
        Origin origin)
    {
        await using var host = await StartAsync();
        var video = await GetAsync(host, origin);
        host.Whisparr.Holds(host.Whisparr.Knows("b"))["path"] = WhisparrDouble.RootFolder + "/b";
        var isChanged = ChangesWhileTheJobRuns(host, video, "a");

        await ChangeIdAsync(host, video);
        await host.RunJobsAsync();
        await host.SyncLibraryAsync();

        Assert.True(isChanged());
        Assert.Equal([WhisparrDouble.RootFolder + "/own/scene.mp4"], FilesOf(host, "a"));
        AssertWasLeftAlone(host, "b");
        Assert.Equal([video], await NotedAsync(host, "a"));
        Assert.Empty(await NotedAsync(host, "b"));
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
        await host.RunJobsAsync();

        AssertHasNoFile(host, "a");
        Assert.False(IsMonitored(host, "a"));
        Assert.Empty(await NotedAsync(host, "a"));
        Assert.Single(FilesOf(host, "b"));
        Assert.True(File.Exists(FileOf(host)));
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
        await host.AddFileAsync(
            host.LibraryFolder + "/other/scene.mp4", await host.Library.SceneAsync("a"));
        var kept = await host.Library.SceneAsync("b");

        await MergeAsync(host, video, kept, cleansUpFirst);
        await host.RunJobsAsync();

        Assert.True(IsMonitored(host, "a"));
        Assert.Equal([WhisparrDouble.RootFolder + "/other/scene.mp4"], FilesOf(host, "a"));
        Assert.Equal([WhisparrDouble.RootFolder + "/own/scene.mp4"], FilesOf(host, "b"));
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
        Assert.True(File.Exists(FileOf(host)));
    }

    // Whisparr deletes the earlier file. Renamer can be done with the better one before Cove takes the earlier
    // one off the video, or after it.
    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public async Task WhisparrIsToldOfTheNameThatABetterCopyGetsFromRenamer(bool isRenamedAtOnce)
    {
        await using var host = await StartAsync();
        var video = await GetAsync(host, Origin.Downloaded);
        var better = host.Whisparr.Downloads(
            "a", WhisparrDouble.RootFolder + "/own/better.mp4", DateTimeOffset.UtcNow);
        File.Delete(FileOf(host));
        Task RenameAsync(int file) => host.Library.ChangeAsync<VideoFile>(
            file,
            row =>
            {
                File.Move(FileOf(host, "better.mp4"), FileOf(host, "A Title.mp4"));
                row.Basename = "A Title.mp4";
            });
        if (isRenamedAtOnce)
        {
            host.Scans.Announcing = async file =>
            {
                await RenameAsync(file);
                await ReportAsync(host, "updated", video);
            };
        }

        await host.DeliverTakenAsync(better);
        if (!isRenamedAtOnce)
        {
            await RenameAsync((await host.Library.FileAtAsync(FileOf(host, "better.mp4")))!.Value);
            await ReportAsync(host, "updated", video);
        }

        await host.RunJobsAsync();

        Assert.Equal([WhisparrDouble.RootFolder + "/own/A Title.mp4"], FilesOf(host, "a"));
        Assert.True(IsMonitored(host, "a"));
    }

    // Whisparr had no file for the scene, so nothing of the video is noted when Renamer is done.
    [Fact]
    public async Task WhisparrIsToldOfTheNameThatADownloadGetsAtOnceInAVideoThatItHadNoFileOf()
    {
        await using var host = await StartAsync();
        host.Whisparr.Holds(host.Whisparr.Knows("a"));
        var video = await host.Library.SceneAsync("a");
        host.Scans.Announcing = async file =>
        {
            await host.Library.ChangeAsync<VideoFile>(
                file,
                row =>
                {
                    File.Move(FileOf(host), FileOf(host, "A Title.mp4"));
                    row.Basename = "A Title.mp4";
                });
            await ReportAsync(host, "updated", video);
        };

        await host.DeliverTakenAsync(host.Whisparr.Downloads(
            "a", WhisparrDouble.RootFolder + "/own/scene.mp4", DateTimeOffset.UtcNow));
        await host.RunJobsAsync();

        Assert.Equal([WhisparrDouble.RootFolder + "/own/A Title.mp4"], FilesOf(host, "a"));
    }

    // The event of the rename finds nothing noted of the video yet, and the import has read the earlier name.
    [Fact]
    public async Task WhisparrIsToldOfTheNameThatADownloadGetsWhileItsImportNotesIt()
    {
        await using var host = await StartAsync();
        host.Whisparr.Holds(host.Whisparr.Knows("a"));
        var merging = host.Metadata.Merging;
        host.Metadata.Merging = async video =>
        {
            await host.Library.ChangeAsync<VideoFile>(
                (await host.Library.FileAtAsync(FileOf(host)))!.Value,
                row =>
                {
                    File.Move(FileOf(host), FileOf(host, "A Title.mp4"));
                    row.Basename = "A Title.mp4";
                });
            return await merging(video);
        };

        await host.DeliverTakenAsync(host.Whisparr.Downloads(
            "a", WhisparrDouble.RootFolder + "/own/scene.mp4", DateTimeOffset.UtcNow));
        await host.RunJobsAsync();

        Assert.Equal([WhisparrDouble.RootFolder + "/own/A Title.mp4"], FilesOf(host, "a"));
    }

    // The webhook did not reach Cove. A scan found the file, before or after a pass had looked for it, and
    // Renamer moved it. The next passes read the same record again.
    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task WhisparrIsToldOnceOfAPlaceThatADownloadGotBeforeItWasNoted(bool wasMissingBefore)
    {
        await using var host = await StartAsync(new MovableClock(DateTimeOffset.UtcNow));
        host.Whisparr.Downloads("a", WhisparrDouble.RootFolder + "/own/scene.mp4", DateTimeOffset.UtcNow.AddMinutes(1));
        if (wasMissingBefore)
        {
            File.Move(FileOf(host), FileOf(host, "copying.part"));
            await RunningWorker.RunOnePassAsync(host);
            File.Move(FileOf(host, "copying.part"), FileOf(host));
        }

        var video = await host.Library.SceneAsync("a");
        await host.Library.FileAsync(FileOf(host), video, new FileInfo(FileOf(host)).Length);
        await host.MoveInCoveAsync(video, host.LibraryFolder + "/studio/A Title.mp4");
        Assert.Empty(Moves(host));

        for (var passes = 0; passes < 2; passes++)
        {
            await RunningWorker.RunOnePassAsync(host);
            await host.RunJobsAsync();
        }

        Assert.Equal([WhisparrDouble.RootFolder + "/studio/A Title.mp4"], FilesOf(host, "a"));
        Assert.Single(Moves(host));
    }

    // Cove forgets after a restart where each library path is in Whisparr, and looks for the file in all of them.
    [Fact]
    public async Task AFileOnADriveThatIsAwayIsNotTakenForOneThatMoved()
    {
        await using var host = await WhisparrSyncHost.StartAsync(clock: new MovableClock(DateTimeOffset.UtcNow));
        await host.FinishSetupAsync();
        var library = host.AddLibraryFolder("/away");
        host.Whisparr.HoldsRootFolder("/away");
        var video = await host.Library.SceneAsync("a");
        await host.Library.FileAsync(library + "/own/scene.mp4", video, 20);
        host.Whisparr.Downloads("a", "/away/own/scene.mp4", DateTimeOffset.UtcNow.AddMinutes(1));

        await RunningWorker.RunOnePassAsync(host);

        Assert.Empty((await host.RunJobsAsync()).Summaries);
    }

    // Cove can list a file that is not on disk, until the user cleans the library. That raises no event.
    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task ASceneIsUnmonitoredAlsoWhereAnotherFileOfItsVideoIsMissing(bool isCleaned)
    {
        await using var host = await StartAsync();
        var video = await GetAsync(host, Origin.Linked);
        var missing = await host.Library.FileAsync(FileOf(host, "missing.mp4"), video);
        await ReportAsync(host, "updated", video);
        await host.RunJobsAsync();
        var movie = host.Whisparr.Holds(host.Whisparr.Knows("movie"));
        movie["itemType"] = "movie";
        movie["path"] = WhisparrDouble.RootFolder + "/movie";
        await host.MoveInCoveAsync(video, host.LibraryFolder + "/movie/scene.mp4", from: FileOf(host));
        if (isCleaned)
        {
            await using var db = host.NewContext();
            await db.VideoFiles.Where(file => file.Id == missing).ExecuteDeleteAsync(Ct);
        }

        await host.RunJobsAsync();
        await host.EndLibraryScanAsync();
        await host.RunJobsAsync();

        Assert.False(IsMonitored(host, "a"));
    }

    // Renamer moves the file first and saves its new name after that.
    [Theory]
    [InlineData(Origin.Downloaded)]
    [InlineData(Origin.Linked)]
    public async Task ASceneStaysMonitoredWhenItsFileIsRenamedAgainWhileTheJobRuns(Origin origin)
    {
        await using var host = await StartAsync();
        var video = await GetAsync(host, origin);
        await host.MoveInCoveAsync(video, FileOf(host, "first.mp4"));
        host.Whisparr.Arriving = sent =>
        {
            if (sent.Method == HttpMethod.Get
                && sent.Query("foreignId") == "a"
                && File.Exists(FileOf(host, "first.mp4")))
            {
                File.Move(FileOf(host, "first.mp4"), FileOf(host, "second.mp4"));
            }

            return Task.CompletedTask;
        };

        await host.RunJobsAsync();
        Assert.False(File.Exists(FileOf(host, "first.mp4")));
        Assert.True(IsMonitored(host, "a"));

        await host.Library.ChangeAsync<VideoFile>(
            (await host.Library.FileAtAsync(FileOf(host, "first.mp4")))!.Value, row => row.Basename = "second.mp4");
        await ReportAsync(host, "updated", video);
        await host.RunJobsAsync();

        Assert.True(IsMonitored(host, "a"));
        Assert.Equal([WhisparrDouble.RootFolder + "/own/second.mp4"], FilesOf(host, "a"));
    }

    [Fact]
    public async Task ASceneStaysMonitoredWhenTheFileOfItsOtherVideoIsRenamedWhileTheJobRuns()
    {
        await using var host = await StartAsync();
        var newer = host.LibraryFolder + "/newer/scene.mp4";
        var renamed = host.LibraryFolder + "/newer/renamed.mp4";
        var video = await GetAsync(host, Origin.Downloaded);
        await host.AddFileAsync(newer, await host.Library.SceneAsync("a"));
        await host.MoveInCoveAsync(video, host.LibraryFolder + "/moved/scene.mp4");
        host.Whisparr.Arriving = sent =>
        {
            if (sent.Method == HttpMethod.Put && File.Exists(newer))
            {
                File.Move(newer, renamed);
            }

            return Task.CompletedTask;
        };

        await host.RunJobsAsync();
        Assert.False(File.Exists(newer));
        Assert.True(IsMonitored(host, "a"));

        await host.Library.ChangeAsync<VideoFile>(
            (await host.Library.FileAtAsync(newer))!.Value, row => row.Basename = "renamed.mp4");
        await ReportAsync(host, "updated", video);
        await host.RunJobsAsync();

        Assert.True(IsMonitored(host, "a"));
        Assert.Equal([WhisparrDouble.RootFolder + "/newer/renamed.mp4"], FilesOf(host, "a"));
    }

    // A job for it would start after each scan, and find nothing to do.
    [Fact]
    public async Task WhisparrIsNotToldOfAMovedFileThatStaysOnDiskAfterItsVideoIsDeleted()
    {
        await using var host = await StartAsync();
        var video = await GetAsync(host, Origin.Downloaded);
        host.Whisparr.Unreachable = true;
        await host.MoveInCoveAsync(video, host.LibraryFolder + "/elsewhere/A Title.mp4");
        await DeleteAsync(host, video, keepsFile: true);
        await host.RunJobsAsync();
        host.Whisparr.Unreachable = false;

        await host.DeliverTakenAsync(host.Whisparr.Downloads(
            "a", WhisparrDouble.RootFolder + "/own/better.mp4", DateTimeOffset.UtcNow));
        await host.RunJobsAsync();

        await using var db = host.NewContext();
        var kept = Assert.Single(await db.Set<DownloadedFileEntity>().Where(row => row.IsKept).ToListAsync(Ct));
        Assert.EndsWith("/elsewhere/A Title.mp4", kept.Path, StringComparison.Ordinal);
        Assert.False(kept.ToTell);
    }

    // The clean-up of the deleted video waits for Whisparr meanwhile.
    [Fact]
    public async Task AnotherFileUnderThePathOfADeletedOneDoesNotTakeItsScene()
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
        => $"{host.LibraryFolder}/own/{name}";

    /// <summary>Has Cove own a file of the monitored scene "a", and answers its video.</summary>
    private static async Task<int> GetAsync(WhisparrSyncHost host, Origin origin, bool runsJobs = true)
    {
        int video;
        if (origin is Origin.Downloaded)
        {
            host.Whisparr.Holds(host.Whisparr.Knows("a"));
            await host.DeliverTakenAsync(host.Whisparr.Downloads(
                "a", WhisparrDouble.RootFolder + "/own/scene.mp4", DateTimeOffset.UtcNow));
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

    /// <summary>Changes the ID once, when the job asks Whisparr for the scene. Answers whether it did.</summary>
    private static Func<bool> ChangesWhileTheJobRuns(
        WhisparrSyncHost host, int video, string to, string whenAsked = "b")
    {
        var isChanged = false;
        host.Whisparr.Arriving = async sent =>
        {
            if (!isChanged && sent.Method == HttpMethod.Get && sent.Query("foreignId") == whenAsked)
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

    private static async Task<RecordingJobProgress> LinkSceneAsync(WhisparrSyncHost host, int video)
    {
        Assert.NotNull((await host.PostAsync<SceneLinkEnqueued>($"scene/{video}/link-file")).JobId);
        return await host.RunJobsAsync();
    }

    private static List<EnqueuedJob> Moves(WhisparrSyncHost host)
        => [.. host.Jobs.Enqueued.Where(job => job.Type == $"ext:{host.Extension.Id}:move-files-to-new-scenes")];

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
        Assert.NotEqual(
            WhisparrDouble.RootFolder + "/own", host.Whisparr.SceneRow(remoteId)["path"]!.GetValue<string>());
    }

    private static void AssertWasLeftAlone(WhisparrSyncHost host, string remoteId)
    {
        Assert.True(IsMonitored(host, remoteId));
        Assert.Empty(FilesOf(host, remoteId));
        Assert.Equal(
            WhisparrDouble.RootFolder + "/" + remoteId,
            host.Whisparr.SceneRow(remoteId)["path"]!.GetValue<string>());
    }

    /// <summary>The videos noted for the scene, with a file that Whisparr has or had.</summary>
    private static async Task<IReadOnlyList<int>> NotedAsync(
        WhisparrSyncHost host, string remoteId, int? video = null)
    {
        await using var db = host.NewContext();
        return await db.Set<DownloadedFileEntity>()
            .Where(row => row.RemoteId == remoteId && (video == null || row.VideoId == video))
            .Select(row => row.VideoId).Distinct().ToListAsync(Ct);
    }

    private static bool IsMonitored(WhisparrSyncHost host, string remoteId)
        => host.Whisparr.SceneRow(remoteId)["monitored"]!.GetValue<bool>();
}
