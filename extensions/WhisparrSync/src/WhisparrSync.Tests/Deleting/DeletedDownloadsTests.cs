using Cove.Core.Entities;
using Cove.Plugins;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using WhisparrSync.Adding;
using WhisparrSync.Deleting;
using WhisparrSync.Options;
using WhisparrSync.Tests.TestSupport;
using WhisparrSync.Whisparr;

namespace WhisparrSync.Tests.Deleting;

// Cove uses each file where Whisparr put it. No library sync has linked it, except where a case says so.
public sealed class DeletedDownloadsTests
{
    private const string Unmonitored = "1 scene unmonitored because you deleted its file.";

    private const string NothingFound = "No link to a deleted file was found.";

    private const string NotChanged =
        "Whisparr did not change 1 scene whose file you deleted. The next Cove scan or library sync tries again.";

    [Theory]
    [InlineData(DeletedFileBehavior.Unmonitor, false, 0, Unmonitored)]
    [InlineData(DeletedFileBehavior.Exclude, false, 1, "1 scene excluded because you deleted its file.")]
    [InlineData(DeletedFileBehavior.KeepMonitored, true, 0, NothingFound)]
    public async Task WhisparrIsToldOfADeletedDownloadAsTheSettingSaysAndOnce(
        DeletedFileBehavior behavior, bool monitored, int excluded, string said)
    {
        await using var host = await StartAsync(behavior);
        await TakeAsync(host, "b");
        var video = await TakeAsync(host, "a");

        await DeleteAsync(host, video);

        Assert.Equal(said, await RunAsync(host));
        Assert.Equal(monitored, IsMonitored(host, "a"));
        Assert.Equal(excluded, host.Whisparr.Exclusions.Count);
        Assert.True(IsMonitored(host, "b"));
        Assert.Equal(["b"], await RememberedAsync(host));
    }

    [Fact]
    public async Task TwoDeletesAtOnceAreHandledByOneJob()
    {
        await using var host = await StartAsync();
        var first = await TakeAsync(host, "a");
        var second = await TakeAsync(host, "b");

        await DeleteAsync(host, first);
        await DeleteAsync(host, second, "b");

        Assert.Equal("2 scenes unmonitored because you deleted their files.", await RunAsync(host));
        Assert.Single(CleanUps(host));
    }

    [Fact]
    public async Task ManyDeletedScenesAreLookedUpTogetherAndTheJobSaysHowManyItHandled()
    {
        await using var host = await StartAsync();
        var first = await TakeAsync(host, "a");
        var second = await TakeAsync(host, "b");
        await DeleteAsync(host, first);
        await DeleteAsync(host, second, "b");
        using var queries = new WatchedQueries(host, "\"v\".\"RemoteId\"");

        var run = await host.RunJobsAsync();

        Assert.Equal("2 scenes unmonitored because you deleted their files.", run.Summaries[^1]);
        Assert.Equal([2], queries.Asked);
        Assert.Equal(["Deleted scene 1 of 2", "Deleted scene 2 of 2"], run.Reports.Select(report => report.SubTask));
        Assert.All(run.Reports, report => Assert.InRange(report.Fraction, 0.1, 0.9));
    }

    // Cove imports the download while the job tells Whisparr about the scene before it.
    [Theory]
    [InlineData(DeletedFileBehavior.Unmonitor, 0, Unmonitored)]
    [InlineData(DeletedFileBehavior.Exclude, 1, "1 scene excluded because you deleted its file.")]
    public async Task ASceneThatIsDownloadedAgainDuringTheCleanUpIsLeftAsItIs(
        DeletedFileBehavior behavior, int excluded, string said)
    {
        await using var host = await StartAsync(behavior);
        var first = await TakeAsync(host, "a");
        var second = await TakeAsync(host, "b");
        await DeleteAsync(host, first);
        await DeleteAsync(host, second, "b");
        var again = 0;
        host.Whisparr.Arriving = async sent =>
        {
            if (sent.Method == HttpMethod.Patch && again == 0)
            {
                again = await TakeAsync(host, "b", "again.mp4");
            }
        };

        Assert.Equal(said, await RunAsync(host));

        Assert.NotEqual(0, again);
        Assert.False(IsMonitored(host, "a"));
        Assert.True(IsMonitored(host, "b"));
        Assert.Equal(excluded, host.Whisparr.Exclusions.Count);
        Assert.Equal(["b"], await RememberedAsync(host));
    }

    // Cove can delete a video and leave its file.
    [Fact]
    public async Task WhisparrIsToldNothingWhereTheFileStays()
    {
        await using var host = await StartAsync();
        var video = await TakeAsync(host, "a");

        await ForgetAsync(host, video);
        await ReportAsync(host, "deleted", video);

        Assert.Equal(NothingFound, await RunAsync(host));
        Assert.True(IsMonitored(host, "a"));
        Assert.Empty(await RememberedAsync(host));
    }

    // A video keeps the old file after an upgrade. Once a library sync has linked both, the link to the
    // deleted one is the only name of its file.
    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task WhisparrIsToldNothingWhileOneFileOfTheVideoStays(bool linked)
    {
        await using var host = await StartAsync();
        var video = await TakeAsync(host, "a");
        Assert.Equal(video, await TakeAsync(host, "a", "larger.mp4"));
        if (linked)
        {
            await host.SyncLibraryAsync();
        }

        await DeleteAsync(host, video, name: "larger.mp4");

        await RunAsync(host);
        await host.EndLibraryScanAsync();
        await host.RunJobsAsync();
        Assert.True(IsMonitored(host, "a"));
        Assert.Empty(await RememberedAsync(host));
        Assert.True(File.Exists(FileOf(host, "a")));
    }

    // Cove cannot tell later that a file with another name is the one that stayed.
    [Theory]
    [InlineData("another file is still to be deleted")]
    [InlineData("Whisparr was stopped")]
    public async Task AFileThatStayedAndWasRenamedLaterIsNotTakenAsDeleted(string why)
    {
        await using var host = await StartAsync();
        var video = await TakeAsync(host, "a");
        host.Whisparr.Unreachable = why == "Whisparr was stopped";
        if (!host.Whisparr.Unreachable)
        {
            await StillToDeleteAsync(host, host.LibraryFolder + "/another.mp4");
        }

        await ForgetAsync(host, video);
        await ReportAsync(host, "deleted", video);
        await RunAsync(host);

        File.Move(FileOf(host, "a"), FileOf(host, "a", "renamed.mp4"));
        await host.Library.FileAsync(FileOf(host, "a", "renamed.mp4"), await host.Library.SceneAsync());
        host.Whisparr.Unreachable = false;
        await host.HoldSetupAsync();
        await host.EndLibraryScanAsync();
        await host.RunJobsAsync();

        Assert.True(IsMonitored(host, "a"));
        Assert.Empty(await RememberedAsync(host));
    }

    [Theory]
    [InlineData("a rename in Cove")]
    [InlineData("an upgrade by Whisparr")]
    public async Task AFileThatIsAtAnotherPathNowIsNotTakenAsDeleted(string why)
    {
        await using var host = await StartAsync();
        var video = await TakeAsync(host, "a");
        File.Delete(FileOf(host, "a"));
        if (why == "a rename in Cove")
        {
            await host.Library.ForgetFileAsync(FileOf(host, "a"));
            await host.AddFileAsync(FileOf(host, "a", "renamed.mp4"), video);
            await ReportAsync(host, "updated", video);
        }
        else
        {
            Assert.Equal(video, await TakeAsync(host, "a", "larger.mp4"));
        }

        await host.EndLibraryScanAsync();
        await host.SyncLibraryAsync();
        Assert.True(IsMonitored(host, "a"));

        await ForgetAsync(host, video);
        await ReportAsync(host, "deleted", video);
        await RunAsync(host);
        Assert.True(IsMonitored(host, "a"));
    }

    [Fact]
    public async Task WhisparrIsToldOnceTheLastVideoOfTheSceneIsDeleted()
    {
        await using var host = await StartAsync();
        var first = await TakeAsync(host, "a");
        var second = await host.Library.SceneAsync("a");
        await host.AddFileAsync(FileOf(host, "a", "second.mp4"), second);

        await DeleteAsync(host, first);
        Assert.Equal(NothingFound, await RunAsync(host));
        Assert.True(IsMonitored(host, "a"));

        await DeleteAsync(host, second, name: "second.mp4");
        Assert.Equal(Unmonitored, await RunAsync(host));
    }

    // Cove cannot tell later that a file with another name is the one that stayed.
    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task WhisparrIsToldNothingWhereTheFileOfAnEarlierVideoOfTheSceneStays(bool renamed)
    {
        await using var host = await StartAsync();
        var first = await TakeAsync(host, "a");
        var second = await host.Library.SceneAsync("a");
        await host.AddFileAsync(FileOf(host, "a", "second.mp4"), second);
        await ForgetAsync(host, first);
        await ReportAsync(host, "deleted", first);
        Assert.Equal(NothingFound, await RunAsync(host));
        host.Whisparr.LosesFile("a");
        if (renamed)
        {
            File.Move(FileOf(host, "a"), FileOf(host, "a", "renamed.mp4"));
        }

        await ReportAsync(host, "updated", second);
        await DeleteAsync(host, second, name: "second.mp4");

        Assert.Equal(NothingFound, await RunAsync(host));
        Assert.True(IsMonitored(host, "a"));
        Assert.Empty(await RememberedAsync(host));
    }

    // Whisparr has not looked for the file since, so it still names the old path.
    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task WhisparrIsToldOfAFileThatCoveMovedToAnotherFolder(bool oldFolderRemoved)
    {
        await using var host = await StartAsync();
        var video = await TakeAsync(host, "a");
        await MoveInCoveAsync(host, video, FileOf(host, "b"));
        if (oldFolderRemoved)
        {
            Directory.Delete(host.LibraryFolder + "/a");
        }

        await ReportAsync(host, "updated", video);
        await DeleteAsync(host, video, "b");

        Assert.Equal(Unmonitored, await RunAsync(host));
    }

    // Renamer names a file from its title. A video that gets another title leaves its name to the next file.
    [Fact]
    public async Task WhisparrIsToldOfAFileWhoseEarlierNameAnotherVideoHasNow()
    {
        await using var host = await StartAsync();
        var video = await TakeAsync(host, "a");
        await MoveInCoveAsync(host, video, FileOf(host, "a", "renamed.mp4"));
        await ReportAsync(host, "updated", video);
        await TakeAsync(host, "b", folder: "a");

        await DeleteAsync(host, video, name: "renamed.mp4");

        Assert.Equal(Unmonitored, await RunAsync(host));
        Assert.False(IsMonitored(host, "a"));
        Assert.True(IsMonitored(host, "b"));
        Assert.Equal(["b"], await RememberedAsync(host));
    }

    // A merge deletes the first video and gives its files to the other.
    [Fact]
    public async Task WhisparrIsToldOfAFileThatWasMovedBeforeItsVideoWasMerged()
    {
        await using var host = await StartAsync();
        var first = await TakeAsync(host, "a");
        await MoveInCoveAsync(host, first, FileOf(host, "b"));
        await ReportAsync(host, "updated", first);
        var second = await host.Library.SceneAsync("a");
        await ForgetAsync(host, first);
        await host.Library.FileAsync(FileOf(host, "b"), second, new FileInfo(FileOf(host, "b")).Length);
        await ReportAsync(host, "deleted", first);
        Assert.Equal(NothingFound, await RunAsync(host));

        await DeleteAsync(host, second, "b");

        Assert.Equal(Unmonitored, await RunAsync(host));
    }

    [Fact]
    public async Task WhisparrIsToldOfAFileThatCoveMovedOutOfALibraryPathTheUserTookOutLater()
    {
        await using var host = await StartAsync();
        var video = await TakeAsync(host, "a");
        var second = await AddSecondLibraryAsync(host);
        await MoveInCoveAsync(host, video, second + "/a/scene.mp4");
        await ReportAsync(host, "updated", video);
        host.Whisparr.LosesFile("a");
        host.Configuration.CovePaths.RemoveAt(0);
        host.Whisparr.RootFolders.RemoveAt(0);
        await host.HoldSetupAsync();

        await DeleteAsync(host, video);

        Assert.Equal(Unmonitored, await RunAsync(host));
    }

    // Cove lists the old file on the video for as long as the video has another one.
    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public async Task WhisparrIsToldOfAFileThatReplacedOneInAFolderThatIsRemoved(bool beforeTheImport)
    {
        await using var host = await StartAsync();
        var video = await TakeAsync(host, "a");
        File.Delete(FileOf(host, "a"));
        if (beforeTheImport)
        {
            Directory.Delete(host.LibraryFolder + "/a");
        }

        Assert.Equal(video, await TakeAsync(host, "a", "larger.mp4", folder: "b"));
        if (!beforeTheImport)
        {
            Directory.Delete(host.LibraryFolder + "/a");
        }

        await DeleteAsync(host, video, "b", "larger.mp4");

        Assert.Equal(Unmonitored, await RunAsync(host));
    }

    // Cove takes a copy of the file for the file itself while the drive is away.
    [Theory]
    [InlineData("a copy in Cove", false)]
    [InlineData("a copy in Cove", true)]
    [InlineData("an upgrade by Whisparr", false)]
    [InlineData("an upgrade by Whisparr", true)]
    public async Task NothingIsToldOfAFileWhoseDriveWasNotConnectedWhenAnotherTookItsPlace(string why, bool missing)
    {
        await using var host = await StartAsync();
        var drive = host.LibraryFolder + "/a";
        if (missing)
        {
            host.PutOnAnotherDevice(drive);
        }

        var video = await TakeAsync(host, "a");
        var elsewhere = host.LibraryFolder + "/held/away";
        Directory.Move(drive, elsewhere);
        if (!missing)
        {
            Directory.CreateDirectory(drive);
        }

        var name = "scene.mp4";
        if (why == "a copy in Cove")
        {
            await host.Library.ForgetFileAsync(FileOf(host, "a"));
            await host.AddFileAsync(FileOf(host, "b"), video);
        }
        else
        {
            name = "larger.mp4";
            Assert.Equal(video, await TakeAsync(host, "a", name, folder: "b"));
        }

        await ReportAsync(host, "updated", video);
        await DeleteAsync(host, video, "b", name);
        Assert.Equal(NothingFound, await RunAsync(host));
        Assert.Equal(["a"], await RememberedAsync(host));

        if (!missing)
        {
            Directory.Delete(drive);
        }

        Directory.Move(elsewhere, drive);
        await host.SyncLibraryAsync();
        Assert.True(IsMonitored(host, "a"));
    }

    // A drive that is not connected leaves an empty folder, or none. The setup check stops the job where
    // Whisparr still has a root folder there, and says nothing where it has none any more.
    [Theory]
    [InlineData("", true)]
    [InlineData("", false)]
    [InlineData("/drive", true)]
    [InlineData("/drive", false)]
    public async Task NothingIsToldWhileTheDriveOfTheFileIsNotConnected(string mountedAt, bool missing)
    {
        var clock = new WaitingClock { Ahead = TimeSpan.FromHours(2) };
        await using var host = await StartAsync(clock: clock);
        var library = await AddSecondLibraryAsync(host);
        var drive = library + mountedAt;
        var video = await TakeInSecondAsync(host, clock, mountedAt + "/a/scene.mp4");
        await ForgetAsync(host, video);
        var elsewhere = library + "-elsewhere";
        Directory.Move(drive, elsewhere);
        if (!missing)
        {
            Directory.CreateDirectory(drive);
        }

        await ReportAsync(host, "deleted", video);
        Assert.Equal(NothingFound, await RunAsync(host));
        Assert.True(IsMonitored(host, "a"));
        await host.EndLibraryScanAsync();
        Assert.Single(CleanUps(host));

        if (!missing)
        {
            Directory.Delete(drive);
        }

        Directory.Move(elsewhere, drive);
        File.Delete(drive + "/a/scene.mp4");
        host.Whisparr.HoldsRootFolder("/config/second");
        await host.HoldSetupAsync();
        Assert.EndsWith(Unmonitored, (await host.SyncLibraryAsync()).Summaries[^1], StringComparison.Ordinal);
    }

    // The library path is then as empty as the folder of a drive that is not connected. The setup check
    // left a folder for links there, which the user can remove.
    [Fact]
    public async Task WhisparrIsToldOfTheLastFileInALibraryPath()
    {
        var clock = new WaitingClock { Ahead = TimeSpan.FromHours(2) };
        await using var host = await StartAsync(clock: clock);
        var library = await AddSecondLibraryAsync(host);
        var video = await TakeInSecondAsync(host, clock, "/scene.mp4");
        await host.Library.ForgetFileAsync(library + "/held/another.mp4");
        Directory.Delete(library + "/held", recursive: true);
        Directory.Delete(library + "/.wsync", recursive: true);

        await ForgetAsync(host, video);
        File.Delete(library + "/scene.mp4");
        host.Whisparr.LosesFile("a");
        Assert.Empty(Directory.EnumerateFileSystemEntries(library));
        await ReportAsync(host, "deleted", video);

        Assert.Equal(Unmonitored, await RunAsync(host));
    }

    // Any change to the video saves it. The folder of the file is then as empty as that of a drive that is
    // not connected.
    [Fact]
    public async Task WhisparrIsToldOfAFileThatWasGoneWhenItsVideoWasSaved()
    {
        await using var host = await StartAsync();
        var video = await TakeAsync(host, "a");
        File.Delete(FileOf(host, "a"));
        Assert.Empty(Directory.EnumerateFileSystemEntries(host.LibraryFolder + "/a"));
        await ReportAsync(host, "updated", video);

        await DeleteAsync(host, video);

        Assert.Equal(Unmonitored, await RunAsync(host));
    }

    // The folders above it are readable, and Cove finds nothing at the path.
    [Theory]
    [InlineData("a")]
    [InlineData("a/deeper")]
    [InlineData("a/deeper/still")]
    public async Task NothingIsToldWhileCoveMayNotReadAFolderOfTheFile(string closed)
    {
        if (OperatingSystem.IsWindows() || Environment.IsPrivilegedProcess)
        {
            Assert.Skip("needs a folder that this account cannot read");
            return;
        }

        await using var host = await StartAsync();
        var video = await TakeAsync(host, "a", "deeper/still/scene.mp4");
        await ForgetAsync(host, video);
        var folder = host.LibraryFolder + "/" + closed;
        var mode = File.GetUnixFileMode(folder);
        File.SetUnixFileMode(folder, UnixFileMode.None);
        try
        {
            await ReportAsync(host, "deleted", video);
            Assert.Equal(NothingFound, await RunAsync(host));
        }
        finally
        {
            File.SetUnixFileMode(folder, mode);
        }

        Assert.True(IsMonitored(host, "a"));
        Assert.Equal(["a"], await RememberedAsync(host));
    }

    // The path in Whisparr fits both library paths then, and only the deeper one can have the file.
    [Fact]
    public async Task WhisparrIsToldOfAFileInALibraryPathThatIsInsideAnotherInWhisparr()
    {
        const string Inside = WhisparrDouble.RootFolder + "/inside";
        await using var host = await StartAsync();
        host.Whisparr.HoldsRootFolder(Inside);
        var library = host.AddLibraryFolder(Inside);
        await host.AddFileAsync(library + "/a/another.mp4");
        await host.HoldSetupAsync();
        await host.DeliverTakenAsync(host.Whisparr.Downloads("a", Inside + "/a/scene.mp4", DateTimeOffset.UtcNow));
        host.Whisparr.SceneRow("a")["monitored"] = true;
        var video = Assert.Single(await host.FilesAsync(), file => file.Path == library + "/a/scene.mp4").VideoId!.Value;

        await ForgetAsync(host, video);
        File.Delete(library + "/a/scene.mp4");
        await ReportAsync(host, "deleted", video);

        Assert.Equal(Unmonitored, await RunAsync(host));
    }

    // Whisparr moved the file, and Cove has not scanned since.
    [Theory]
    [InlineData(WhisparrDouble.RootFolder + "/drive/a/scene.mp4", true)]
    [InlineData(WhisparrDouble.RootFolder + "/drive/a/scene.mp4", false)]
    [InlineData("/archive/a/scene.mp4", true)]
    public async Task NothingIsToldWhileCoveCannotLookWhereWhisparrHasTheFile(string path, bool missing)
    {
        await using var host = await StartAsync();
        var video = await TakeAsync(host, "a");
        host.Whisparr.HoldsFile(host.Whisparr.SceneRow("a"), path, new FileInfo(FileOf(host, "a")).Length);
        if (!missing)
        {
            Directory.CreateDirectory(host.LibraryFolder + "/drive");
        }

        await DeleteAsync(host, video);

        Assert.Equal(NothingFound, await RunAsync(host));
        Assert.True(IsMonitored(host, "a"));
        Assert.Equal(["a"], await RememberedAsync(host));
        await host.EndLibraryScanAsync();
        Assert.Single(CleanUps(host));
    }

    // Cove's Clean deletes a video whose file has another name, where no scan came before it.
    [Fact]
    public async Task NothingIsToldWhereWhisparrHasTheFileUnderAnotherName()
    {
        await using var host = await StartAsync();
        var video = await TakeAsync(host, "a");
        RenameInWhisparr(host);

        await ForgetAsync(host, video);
        await ReportAsync(host, "deleted", video);

        Assert.Equal(NothingFound, await RunAsync(host));
        Assert.True(IsMonitored(host, "a"));
        Assert.Empty(await RememberedAsync(host));
    }

    [Fact]
    public async Task NothingIsToldOfAFileWhoseLibraryPathTheUserTookOutOfCove()
    {
        await using var host = await StartAsync();
        var video = await TakeAsync(host, "a");
        File.Delete(FileOf(host, "a"));
        await ForgetAsync(host, video);
        host.Configuration.CovePaths.Clear();
        var other = host.AddLibraryFolder("/config/second");
        await host.AddFileAsync(other + "/held/scene.mp4");

        await ReportAsync(host, "deleted", video);
        await RunAsync(host);

        Assert.True(IsMonitored(host, "a"));
        Assert.Empty(await RememberedAsync(host));
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public async Task AChangeWhisparrDidNotTakeIsSentAgainAfterTheNextScanOrSync(bool scan)
    {
        await using var host = await StartAsync();
        var video = await TakeAsync(host, "a");
        host.Whisparr.Answering = sent => sent.Method == HttpMethod.Patch ? WhisparrDouble.Error() : null;
        await DeleteAsync(host, video);
        Assert.Equal(NotChanged, await RunAsync(host));

        host.Whisparr.Answering = null;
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
        await host.EndLibraryScanAsync();
        Assert.Equal(scan ? 2 : 1, CleanUps(host).Count);
    }

    [Fact]
    public async Task ADeleteWhileWhisparrIsStoppedIsToldAfterTheNextScan()
    {
        await using var host = await StartAsync();
        var video = await TakeAsync(host, "a");
        host.Whisparr.Unreachable = true;
        await DeleteAsync(host, video);
        Assert.StartsWith("Nothing was changed.", await RunAsync(host), StringComparison.Ordinal);

        host.Whisparr.Unreachable = false;
        await host.EndLibraryScanAsync();

        Assert.Equal(Unmonitored, await RunAsync(host));
    }

    [Fact]
    public async Task AFileCoveCouldNotDeleteYetIsHandledAfterALaterScan()
    {
        await using var host = await StartAsync();
        var video = await TakeAsync(host, "a");
        await StillToDeleteAsync(host, FileOf(host, "a"));
        await ForgetAsync(host, video);
        await ReportAsync(host, "deleted", video);
        Assert.Equal(NothingFound, await RunAsync(host));
        Assert.True(IsMonitored(host, "a"));

        File.Delete(FileOf(host, "a"));
        await host.EndLibraryScanAsync();
        Assert.Equal(Unmonitored, await RunAsync(host));
    }

    // The worker reads Whisparr's newest import again at every pass.
    [Theory]
    [InlineData("Cove could not delete the file yet")]
    [InlineData("Whisparr downloaded it into the folder for links")]
    [InlineData("the user kept the file")]
    [InlineData("the file is deleted")]
    public async Task ADeletedVideoDoesNotComeBackWithTheNextPass(string why)
    {
        await using var host = await StartAsync(clock: new MovableClock(DateTimeOffset.UtcNow));
        host.Clock.Advance(TimeSpan.FromMinutes(1));
        var below = why.StartsWith("Whisparr", StringComparison.Ordinal) ? "/.wsync/a/scene.mp4" : "/a/scene.mp4";
        var delivery = host.Whisparr.Downloads("a", WhisparrDouble.RootFolder + below, host.Clock.GetUtcNow());
        host.Whisparr.SceneRow("a")["monitored"] = true;
        await host.DeliverTakenAsync(delivery);
        var held = Assert.Single(await VideosAsync());
        await ForgetAsync(host, held.VideoId!.Value);
        if (why.StartsWith("Cove", StringComparison.Ordinal))
        {
            await StillToDeleteAsync(host, held.Path);
        }
        else if (why.StartsWith("Whisparr", StringComparison.Ordinal))
        {
            Assert.NotEqual(host.LibraryFolder + below, held.Path);
            File.Delete(held.Path);
        }
        else if (why == "the file is deleted")
        {
            File.Delete(held.Path);
        }

        await ReportAsync(host, "deleted", held.VideoId!.Value);
        await RunAsync(host);

        await using var worker = await RunningWorker.StartWithAPassAsync(host);
        await worker.PassAsync();
        Assert.Empty(await VideosAsync());
        Assert.Empty((await host.StoredOptionsAsync()).InstanceSettings.ImportRefusals);

        // Downloaded again since, and Whisparr's own report of it was lost.
        host.Whisparr.Downloads(
            "a", WhisparrDouble.RootFolder + "/a/again.mp4", host.Clock.GetUtcNow().AddMinutes(1));
        await worker.PassAsync();
        Assert.Equal(host.LibraryFolder + "/a/again.mp4", Assert.Single(await VideosAsync()).Path);

        // The note of the delete is not kept longer than the backstop can read the first import.
        await worker.PassAsync();
        await using var db = host.NewContext();
        Assert.Empty(await db.Set<DeletedSceneEntity>().ToListAsync(Ct));

        // The library path has another file from the start.
        async Task<IEnumerable<LibraryFile>> VideosAsync()
            => (await host.FilesAsync()).Where(file => file.VideoId is not null);
    }

    // A library sync can still hold a change that monitors the scene, and Whisparr would then download it.
    [Fact]
    public async Task AnOlderChangeDoesNotMonitorADeletedSceneThatIsNotMonitored()
    {
        await using var host = await StartAsync(clock: new MovableClock(DateTimeOffset.UtcNow));
        await host.DeliverTakenAsync(host.Whisparr.Downloads(
            "a", WhisparrDouble.RootFolder + "/a/scene.mp4", host.Clock.GetUtcNow()));
        var row = host.Whisparr.SceneRow("a");
        row["monitored"] = false;
        var writes = host.Services.GetRequiredService<UnsettledSceneWrites>();
        var instance = new WhisparrBinding(new Uri(WhisparrDouble.Address), WhisparrDouble.ApiKey).Instance;
        var older = new SceneWrite(row["id"]!.GetValue<int>(), "a", SceneSetting.Monitored(true));
        writes.Begin(instance, older);
        var held = Assert.Single(await host.FilesAsync(), file => file.VideoId is not null);
        await ForgetAsync(host, held.VideoId!.Value);
        File.Delete(held.Path);
        await ReportAsync(host, "deleted", held.VideoId!.Value);

        await RunAsync(host);

        Assert.False(writes.IsStillAsked(instance, older));
    }

    // Whisparr puts the download in the folder for links, where the clean-up does not count it as a file.
    [Fact]
    public async Task ADownloadBetweenTheDeleteAndTheCleanUpIsImported()
    {
        await using var host = await StartAsync(clock: new MovableClock(DateTimeOffset.UtcNow));
        await host.DeliverTakenAsync(host.Whisparr.Downloads(
            "a", WhisparrDouble.RootFolder + "/a/scene.mp4", host.Clock.GetUtcNow()));
        var held = Assert.Single(await host.FilesAsync(), file => file.VideoId is not null);
        await ForgetAsync(host, held.VideoId!.Value);
        File.Delete(held.Path);
        await ReportAsync(host, "deleted", held.VideoId!.Value);

        host.Clock.Advance(TimeSpan.FromMinutes(1));
        host.Whisparr.Downloads(
            "a", WhisparrDouble.RootFolder + "/.wsync/a/again.mp4", host.Clock.GetUtcNow());
        host.Clock.Advance(TimeSpan.FromMinutes(1));
        await RunAsync(host);
        await using var worker = await RunningWorker.StartWithAPassAsync(host);
        await worker.PassAsync();

        Assert.Single(await host.FilesAsync(), file => file.VideoId is not null);
    }

    // Whisparr's clock can be behind Cove's, so its report can be dated before the delete.
    [Fact]
    public async Task ADownloadThatWhisparrReportsAfterTheDeleteIsImportedWhateverItsDate()
    {
        await using var host = await StartAsync(clock: new MovableClock(DateTimeOffset.UtcNow));
        await host.DeliverTakenAsync(host.Whisparr.Downloads(
            "a", WhisparrDouble.RootFolder + "/a/scene.mp4", host.Clock.GetUtcNow()));
        var held = Assert.Single(await host.FilesAsync(), file => file.VideoId is not null);
        await ForgetAsync(host, held.VideoId!.Value);
        File.Delete(held.Path);
        await ReportAsync(host, "deleted", held.VideoId!.Value);

        await host.DeliverTakenAsync(host.Whisparr.Downloads(
            "a", WhisparrDouble.RootFolder + "/a/again.mp4", host.Clock.GetUtcNow().AddMinutes(-1)));

        var again = Assert.Single(await host.FilesAsync(), file => file.VideoId is not null);
        Assert.Equal(host.LibraryFolder + "/a/again.mp4", again.Path);
    }

    // Cove deletes files beside the event, and takes each off its list once it is deleted.
    [Fact]
    public async Task AFileCoveDeletesWhileItReportsTheVideoIsNotTakenAsKept()
    {
        await using var host = await StartAsync();
        var video = await TakeAsync(host, "a");
        await StillToDeleteAsync(host, FileOf(host, "a"));
        await ForgetAsync(host, video);
        using (new WatchedQueries(host, "\"pending_physical_file_deletions\"", beforeTheFirst: () =>
        {
            File.Delete(FileOf(host, "a"));
            using var db = host.NewContext();
            db.PendingPhysicalFileDeletions.ExecuteDelete();
        }))
        {
            await ReportAsync(host, "deleted", video);
        }

        Assert.False(File.Exists(FileOf(host, "a")));
        Assert.Equal(Unmonitored, await RunAsync(host));
    }

    // The rest is for reading the links, and Whisparr can search for the scene before the next scan.
    [Fact]
    public async Task ADeleteSoonAfterALongJobIsToldAtOnceAndTheLinksWait()
    {
        var clock = new WaitingClock { Ahead = TimeSpan.FromHours(2) };
        await using var host = await StartAsync(clock: clock);
        var linked = await TakeAsync(host, "a");
        await host.SyncLibraryAsync();
        var second = await TakeAsync(host, "b");
        clock.PassingAtEachRead = TimeSpan.FromMinutes(1);
        await host.SyncLibraryAsync();
        clock.PassingAtEachRead = TimeSpan.Zero;
        Assert.Equal(2, WhisparrSyncHost.LinksIn(host.LibraryFolder).Count);

        await DeleteAsync(host, linked);
        await DeleteAsync(host, second, "b");

        Assert.Equal("2 scenes unmonitored because you deleted their files.", await RunAsync(host));
        Assert.Equal(2, WhisparrSyncHost.LinksIn(host.LibraryFolder).Count);
        await host.EndLibraryScanAsync();
        Assert.Equal("2 links removed.", await RunAsync(host));
    }

    [Fact]
    public async Task ALinkedDownloadThatWhisparrDoesNotChangeIsCountedOnceAndKeepsItsLink()
    {
        await using var host = await StartAsync();
        var video = await TakeAsync(host, "a");
        await host.SyncLibraryAsync();
        host.Whisparr.Answering = sent => sent.Method == HttpMethod.Patch ? WhisparrDouble.Error() : null;
        await DeleteAsync(host, video);

        Assert.Equal(NotChanged, await RunAsync(host));
        Assert.Single(WhisparrSyncHost.LinksIn(host.LibraryFolder));

        host.Whisparr.Answering = null;
        await host.EndLibraryScanAsync();
        Assert.Equal("1 link removed. " + Unmonitored, await RunAsync(host));
    }

    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    private static async Task<WhisparrSyncHost> StartAsync(
        DeletedFileBehavior behavior = DeletedFileBehavior.Unmonitor, TimeProvider? clock = null)
    {
        var host = await WhisparrSyncHost.StartSetUpAsync(
            clock ?? new WaitingClock { Ahead = TimeSpan.FromHours(2) });
        await host.StoreOptionsAsync(await host.StoredOptionsAsync() with { DeletedFileBehavior = behavior });
        await host.HoldSetupAsync();
        return host;
    }

    private static string FileOf(WhisparrSyncHost host, string remoteId, string name = "scene.mp4")
        => $"{host.LibraryFolder}/{remoteId}/{name}";

    /// <summary>Has Whisparr download a file for the scene, and answers the video Cove has it on.</summary>
    private static async Task<int> TakeAsync(
        WhisparrSyncHost host, string remoteId, string name = "scene.mp4", string? folder = null)
    {
        var below = $"/{folder ?? remoteId}/{name}";
        var delivery = host.Whisparr.Downloads(
            remoteId, WhisparrDouble.RootFolder + below, DateTimeOffset.UtcNow);
        host.Whisparr.SceneRow(remoteId)["monitored"] = true;
        await host.DeliverTakenAsync(delivery);
        return Assert.Single(await host.FilesAsync(), file => file.Path == host.LibraryFolder + below).VideoId!.Value;
    }

    /// <summary>Moves the file that <see cref="TakeAsync"/> made for the scene "a", as Cove and Renamer do.</summary>
    private static async Task MoveInCoveAsync(WhisparrSyncHost host, int video, string to)
    {
        await host.Library.ForgetFileAsync(FileOf(host, "a"));
        Directory.CreateDirectory(Path.GetDirectoryName(to)!);
        File.Move(FileOf(host, "a"), to);
        await host.Library.FileAsync(to, video, new FileInfo(to).Length);
    }

    /// <summary>A library path that has one file, and that Whisparr has no root folder in afterwards.</summary>
    private static async Task<string> AddSecondLibraryAsync(WhisparrSyncHost host)
    {
        host.Whisparr.HoldsRootFolder("/config/second");
        var library = host.AddLibraryFolder("/config/second");
        await host.AddFileAsync(library + "/held/another.mp4");
        await host.HoldSetupAsync();
        return library;
    }

    /// <summary>As <see cref="TakeAsync"/>, for the scene "a" and the second library path.</summary>
    private static async Task<int> TakeInSecondAsync(
        WhisparrSyncHost host, WaitingClock clock, string below)
    {
        await host.DeliverTakenAsync(
            host.Whisparr.Downloads("a", "/config/second" + below, DateTimeOffset.UtcNow));
        host.Whisparr.SceneRow("a")["monitored"] = true;
        host.Whisparr.RootFolders.RemoveAt(1);
        clock.Ahead += TimeSpan.FromHours(1);
        await host.HoldSetupAsync();
        var file = host.Configuration.CovePaths[1].Path + below;
        return Assert.Single(await host.FilesAsync(), held => held.Path == file).VideoId!.Value;
    }

    private static void RenameInWhisparr(WhisparrSyncHost host)
    {
        File.Move(FileOf(host, "a"), FileOf(host, "a", "renamed.mp4"));
        host.Whisparr.HoldsFile(
            host.Whisparr.SceneRow("a"),
            WhisparrDouble.RootFolder + "/a/renamed.mp4",
            new FileInfo(FileOf(host, "a", "renamed.mp4")).Length);
    }

    private static async Task DeleteAsync(
        WhisparrSyncHost host, int video, string remoteId = "a", string name = "scene.mp4")
    {
        await ForgetAsync(host, video);
        File.Delete(FileOf(host, remoteId, name));
        await ReportAsync(host, "deleted", video);
    }

    private static async Task ForgetAsync(WhisparrSyncHost host, int video)
    {
        await using var db = host.NewContext();
        await db.VideoFiles.Where(file => file.VideoId == video).ExecuteDeleteAsync(Ct);
        await db.Set<VideoRemoteId>().Where(row => row.VideoId == video).ExecuteDeleteAsync(Ct);
        Assert.Equal(1, await db.Videos.Where(row => row.Id == video).ExecuteDeleteAsync(Ct));
    }

    private static async Task StillToDeleteAsync(WhisparrSyncHost host, string file)
    {
        await using var db = host.NewContext();
        db.Add(new PendingPhysicalFileDeletion { Path = file, AttemptCount = 1 });
        await db.SaveChangesAsync(Ct);
    }

    private static Task ReportAsync(WhisparrSyncHost host, string what, int video)
        => host.Extension.OnEventAsync(new ExtensionEvent("video." + what, "video", video), Ct);

    private static async Task<string> RunAsync(WhisparrSyncHost host)
        => (await host.RunJobsAsync()).Summaries[^1];

    private static List<EnqueuedJob> CleanUps(WhisparrSyncHost host)
        => [.. host.Jobs.Enqueued.Where(job => job.Type == $"ext:{host.Extension.Id}:clean-up-deleted-files")];

    private static async Task<IReadOnlyList<string>> RememberedAsync(WhisparrSyncHost host)
    {
        await using var db = host.NewContext();
        return await db.Set<DownloadedFileEntity>().Select(row => row.RemoteId).Distinct().ToListAsync(Ct);
    }

    private static bool IsMonitored(WhisparrSyncHost host, string remoteId)
        => host.Whisparr.SceneRow(remoteId)["monitored"]!.GetValue<bool>();
}
