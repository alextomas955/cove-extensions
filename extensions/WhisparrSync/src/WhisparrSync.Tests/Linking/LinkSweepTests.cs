using Cove.Core.Interfaces;
using Microsoft.EntityFrameworkCore;
using WhisparrSync.Contracts;
using WhisparrSync.Linking;
using WhisparrSync.Tests.TestSupport;

namespace WhisparrSync.Tests.Linking;

// The end of a library sync, which takes back links whose file has left the library. The sync that
// made each link ran before, and the clock stands two hours after every file here was written.
public sealed class LinkSweepTests
{
    private const string LeftAlone =
        "Some files in the folders Whisparr was given were not put there by Cove, so they were left alone.";

    // No sync links a scene that has no file, so nothing leads to its folder but the folder itself.
    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task ALinkWhoseFileLeftTheLibraryIsRemoved(bool withTheLastScene)
    {
        await using var host = await StartAsync();
        await AddSceneAsync(host, "a");
        await SyncAsync(host);
        await DeleteAsync(host, LibraryOf(host) + "/a/scene.mp4");
        if (withTheLastScene)
        {
            await using var db = host.NewContext();
            Assert.Equal(1, await db.Videos.ExecuteDeleteAsync(Ct));
        }

        var said = await SyncAsync(host);

        Assert.Empty(WhisparrSyncHost.LinksIn(LibraryOf(host)));
        Assert.EndsWith("1 link removed.", said, StringComparison.Ordinal);
    }

    [Fact]
    public async Task ALinkWhoseFileWasRenamedOrMovedIsKept()
    {
        await using var host = await StartAsync();
        await AddSceneAsync(host, "a");
        await SyncAsync(host);
        var links = WhisparrSyncHost.LinksIn(LibraryOf(host));
        File.Move(LibraryOf(host) + "/a/scene.mp4", LibraryOf(host) + "/renamed.mp4");

        await SyncAsync(host);

        Assert.Equal(links, WhisparrSyncHost.LinksIn(LibraryOf(host)));
    }

    // Whisparr downloads into these folders and makes folders of its own there. Such a file has no
    // other name, however long it has been there.
    [Theory]
    [InlineData("a")]
    [InlineData("a folder Whisparr made")]
    public async Task AFileCoveDidNotPutThereIsKeptAndTheRunSaysSo(string folder)
    {
        await using var host = await StartAsync();
        await AddSceneAsync(host, "a");
        await SyncAsync(host);
        await DeleteAsync(host, LibraryOf(host) + "/a/scene.mp4");
        var download = $"{LibraryOf(host)}/{TreePathGuard.TreeFolder}/{folder}/Studio.Name.2025.mp4";
        Directory.CreateDirectory(Path.GetDirectoryName(download)!);
        await File.WriteAllTextAsync(download, "an invented download", Ct);
        File.SetLastWriteTimeUtc(download, DateTime.UtcNow.AddYears(-1));

        var said = await SyncAsync(host);

        Assert.Equal([download], WhisparrSyncHost.LinksIn(LibraryOf(host)));
        Assert.EndsWith("1 link removed. " + LeftAlone, said, StringComparison.Ordinal);
    }

    // A file can leave the library and come back within the hour.
    [Fact]
    public async Task ALinkWhoseFileChangedWithinTheLastHourWaitsForALaterRun()
    {
        var clock = TwoHoursOn();
        await using var host = await StartAsync(clock);
        await AddSceneAsync(host, "a");
        await SyncAsync(host);
        await DeleteAsync(host, LibraryOf(host) + "/a/scene.mp4");
        var link = Assert.Single(WhisparrSyncHost.LinksIn(LibraryOf(host)));
        File.SetLastWriteTimeUtc(link, clock.GetUtcNow().UtcDateTime.AddMinutes(-59));

        var said = await SyncAsync(host);

        Assert.Equal([link], WhisparrSyncHost.LinksIn(LibraryOf(host)));
        Assert.EndsWith("1 waiting for a later job.", said, StringComparison.Ordinal);

        clock.Advance(TimeSpan.FromMinutes(1));
        await SyncAsync(host);

        Assert.Empty(WhisparrSyncHost.LinksIn(LibraryOf(host)));
    }

    // It has not seen the whole library, so it cannot say that a file is gone from it.
    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task ARunThatDidNotReachTheEndOfTheLibraryRemovesNothing(bool whisparrStopped)
    {
        await using var host = await StartAsync();
        await AddSceneAsync(host, "a");
        await SyncAsync(host);
        var link = Assert.Single(WhisparrSyncHost.LinksIn(LibraryOf(host)));
        await DeleteAsync(host, LibraryOf(host) + "/a/scene.mp4");
        foreach (var scene in new[] { "b", "c", "d", "e" })
        {
            await AddSceneAsync(host, scene);
        }

        using var stopping = new CancellationTokenSource();
        host.Whisparr.Arriving = async sent =>
        {
            if (!sent.Is(HttpMethod.Post, "movie"))
            {
                return;
            }

            host.Whisparr.Unreachable = whisparrStopped;
            if (!whisparrStopped)
            {
                await stopping.CancelAsync();
            }
        };

        await SyncAsync(host, stopping);

        Assert.Equal(
            whisparrStopped ? JobStatus.Failed : JobStatus.Cancelled, host.Jobs.GetAllJobs()[^1].Status);
        Assert.Contains(link, WhisparrSyncHost.LinksIn(LibraryOf(host)));
    }

    [Fact]
    public async Task ALinkThatCannotBeRemovedIsNotCountedAndTheNextRunRemovesIt()
    {
        await using var host = await StartAsync();
        await AddSceneAsync(host, "a");
        await SyncAsync(host);
        await DeleteAsync(host, LibraryOf(host) + "/a/scene.mp4");
        var link = Assert.Single(WhisparrSyncHost.LinksIn(LibraryOf(host)));

        string said;
        using (KeptFromRemoval(link))
        {
            said = await SyncAsync(host);
        }

        Assert.Equal([link], WhisparrSyncHost.LinksIn(LibraryOf(host)));
        Assert.DoesNotContain("removed", said, StringComparison.Ordinal);

        Assert.EndsWith("1 link removed.", await SyncAsync(host), StringComparison.Ordinal);
    }

    [Fact]
    public async Task TheLinksOfEveryLibraryFolderAreLookedAt()
    {
        await using var host = await StartAsync();
        host.Whisparr.HoldsRootFolder("/config/second");
        var second = host.AddLibraryFolder("/config/second");
        await AddSceneAsync(host, "a");
        await AddSceneAsync(host, "b", second);
        await SyncAsync(host);
        var library = host.Configuration.CovePaths[0].Path;
        Assert.Single(WhisparrSyncHost.LinksIn(library));
        Assert.Single(WhisparrSyncHost.LinksIn(second));
        await DeleteAsync(host, library + "/a/scene.mp4");
        await DeleteAsync(host, second + "/b/scene.mp4");

        var said = await SyncAsync(host);

        Assert.Empty(WhisparrSyncHost.LinksIn(library));
        Assert.Empty(WhisparrSyncHost.LinksIn(second));
        Assert.EndsWith("2 links removed.", said, StringComparison.Ordinal);
    }

    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    private static MovableClock TwoHoursOn() => new(DateTimeOffset.UtcNow.AddHours(2));

    private static async Task<WhisparrSyncHost> StartAsync(MovableClock? clock = null)
    {
        var host = await WhisparrSyncHost.StartAsync(clock: clock ?? TwoHoursOn());
        await host.FinishSetupAsync();
        return host;
    }

    private static string LibraryOf(WhisparrSyncHost host) => host.Configuration.CovePaths[0].Path;

    private static async Task AddSceneAsync(WhisparrSyncHost host, string remoteId, string? library = null)
    {
        host.Whisparr.Knows(remoteId);
        await host.AddFileAsync(
            $"{library ?? LibraryOf(host)}/{remoteId}/scene.mp4", await host.Library.SceneAsync(remoteId));
    }

    private static async Task DeleteAsync(WhisparrSyncHost host, string path)
    {
        File.Delete(path);
        await using var db = host.NewContext();
        Assert.Equal(1, await db.VideoFiles.Where(file => file.Path == path).ExecuteDeleteAsync(Ct));
    }

    // The summary the run leaves on the job.
    private static async Task<string> SyncAsync(WhisparrSyncHost host, CancellationTokenSource? stopping = null)
    {
        Assert.NotNull((await host.PostAsync<SyncEnqueued>("sync/run", new { alsoMonitor = false })).JobId);
        return (await host.RunJobsAsync(stopping)).Summaries[^1];
    }

    // As a program that has the file open does on Windows, and a folder closed to Cove does elsewhere.
    private static IDisposable KeptFromRemoval(string path)
        => OperatingSystem.IsWindows()
            ? new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.Read)
            : new ClosedFolder(Path.GetDirectoryName(path)!);

    private sealed class ClosedFolder : IDisposable
    {
        private readonly string _folder;
        private readonly UnixFileMode _mode;

        public ClosedFolder(string folder)
        {
            _folder = folder;
            _mode = OperatingSystem.IsWindows() ? default : File.GetUnixFileMode(folder);
            Set(UnixFileMode.UserRead | UnixFileMode.UserExecute);
        }

        public void Dispose() => Set(_mode);

        private void Set(UnixFileMode mode)
        {
            if (!OperatingSystem.IsWindows())
            {
                File.SetUnixFileMode(_folder, mode);
            }
        }
    }
}
