using System.Net;
using WhisparrSync.Tests.TestSupport;

namespace WhisparrSync.Tests.Linking;

// A tool writes a new file over a linked one. Whisparr records the old file until it reads the folder of
// the scene again, and the clean-up at the end of a library sync removes the link to it.
public sealed class ConvertedFileTests
{
    [Fact]
    public async Task ASyncHandsTheNewFileOverBeforeTheOldLinkGoesAndTheNextSyncSendsNothing()
    {
        await using var host = await SyncedAsync();
        var old = Assert.Single(LinksIn(host));
        await ConvertAsync(host);

        var said = (await host.SyncLibraryAsync()).Summaries[^1];

        Assert.EndsWith("1 file linked, 1 imported by Whisparr, 1 link removed.", said, StringComparison.Ordinal);
        Assert.Equal(["POST command"], Writes(host));
        var link = Assert.Single(LinksIn(host));
        Assert.NotEqual(old, link);

        Records(host, old, link);
        host.Whisparr.Forget();
        said = (await host.SyncLibraryAsync()).Summaries[^1];

        Assert.Empty(host.Whisparr.Writes);
        Assert.EndsWith("1 file linked, 0 imported by Whisparr.", said, StringComparison.Ordinal);
    }

    // The second file is one more link in the folder. The figure for a library sync counts only what
    // Whisparr took in it.
    [Theory]
    [InlineData(false, false)]
    [InlineData(true, false)]
    [InlineData(false, true)]
    public async Task ASceneWhoseLinkIsCurrentCostsNoRequestAndIsNotCounted(bool withASecondFile, bool alsoMonitor)
    {
        await using var host = await SyncedAsync();
        if (withASecondFile)
        {
            await host.AddFileAsync(host.LibraryFolder + "/owned/second.mp4", videoId: 1);
        }

        host.Whisparr.FinishRefreshes();
        var said = (await host.SyncLibraryAsync(alsoMonitor)).Summaries[^1];

        Assert.Contains(" 0 imported by Whisparr", said, StringComparison.Ordinal);
        string[] asked = ["moviefile", "manualimport", "command"];
        Assert.DoesNotContain(host.Whisparr.Requests, sent => asked.Contains(sent.Route));
    }

    // An earlier sync removed the link that Whisparr still records.
    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task ASceneWhoseRecordedLinkIsGoneIsRepairedOnce(bool byLinkMyFiles)
    {
        await using var host = await SyncedAsync();
        var old = Assert.Single(LinksIn(host));
        await ConvertAsync(host);
        File.Delete(old);

        await RunAsync(host, byLinkMyFiles);

        Assert.Equal(["POST command"], Writes(host));
        var link = Assert.Single(LinksIn(host));

        Records(host, old, link);
        host.Whisparr.Forget();
        await RunAsync(host, byLinkMyFiles);

        Assert.Empty(host.Whisparr.Writes);
    }

    [Fact]
    public async Task WhereWhisparrDoesNotNameTheFileItHasNothingIsSent()
    {
        await using var host = await SyncedAsync();
        await ConvertAsync(host);
        host.Whisparr.Scenes[0]["movieFile"]!.AsObject().Remove("relativePath");

        await host.SyncLibraryAsync();

        Assert.Empty(host.Whisparr.Writes);
    }

    // The name is Whisparr's own, as that of a download is. So the file stays, and nothing takes its place.
    [Fact]
    public async Task ALinkThatWhisparrRenamedKeepsItsFileAndItsRecord()
    {
        await using var host = await SyncedAsync();
        var link = Assert.Single(LinksIn(host));
        var renamed = link[..link.LastIndexOf('/')] + "/Studio - Title WEBDL-1080p.mp4";
        File.Move(link, renamed);
        Records(host, renamed);
        await ConvertAsync(host);

        await host.SyncLibraryAsync();

        Assert.Empty(host.Whisparr.Writes);
        Assert.Contains(renamed, LinksIn(host));
    }

    // Whisparr names the first file that it records, and that one is gone.
    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task ADownloadThatWhisparrRecordsBesideTheOldFileKeepsItsPlace(bool byLinkMyFiles)
    {
        await using var host = await SyncedAsync();
        var old = Assert.Single(LinksIn(host));
        var download = old[..old.LastIndexOf('/')] + "/Studio - Title WEBDL-1080p.mp4";
        await File.WriteAllTextAsync(download, "a download", Ct);
        Records(host, old, download);
        await ConvertAsync(host);

        await RunAsync(host, byLinkMyFiles);

        Assert.Empty(host.Whisparr.Writes);
    }

    // The clean-up removes the old link, so Whisparr has no file for the scene, and it downloads a monitored
    // one.
    [Fact]
    public async Task ASceneWhoseNewFileWhisparrRefusedIsMonitoredByTheSyncThatImportsIt()
    {
        await using var host = await SyncedAsync();
        await ConvertAsync(host);
        host.Whisparr.FinishRefreshes();
        host.Whisparr.Answering = sent => sent.Is(HttpMethod.Post, "command")
            ? WhisparrDouble.Json(HttpStatusCode.BadRequest, "[]")
            : null;

        await host.SyncLibraryAsync(alsoMonitor: true);

        Assert.False(host.Whisparr.Scenes[0]["monitored"]!.GetValue<bool>());

        host.Whisparr.Answering = null;
        await host.SyncLibraryAsync(alsoMonitor: true);

        host.Whisparr.FinishRefreshes();
        Assert.True(host.Whisparr.Scenes[0]["monitored"]!.GetValue<bool>());
    }

    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    // The clock stands two hours after the files, because a link whose file changed within the hour is kept.
    private static async Task<WhisparrSyncHost> SyncedAsync()
    {
        var host = await WhisparrSyncHost.StartAsync(clock: new MovableClock(DateTimeOffset.UtcNow.AddHours(2)));
        var library = await host.FinishSetupAsync();
        host.Whisparr.Knows(ExampleLibrary.OwnedScene, ExampleLibrary.Studio);
        await host.AddFileAsync(
            library + "/owned/scene.mp4",
            await host.Library.SceneAsync(
                ExampleLibrary.OwnedScene, await host.Library.StudioAsync(ExampleLibrary.Studio)));
        await host.HoldSetupAsync();
        await host.SyncLibraryAsync();
        Assert.Single(host.Whisparr.SceneFiles);
        host.Whisparr.HoldsStudio(ExampleLibrary.Studio, monitored: false);
        host.Whisparr.Forget();
        return host;
    }

    // The new file is written first, so that it cannot get the number of the old one.
    private static async Task ConvertAsync(WhisparrSyncHost host)
    {
        var path = host.LibraryFolder + "/owned/scene.mp4";
        await File.WriteAllTextAsync(path + ".part", "converted", Ct);
        File.Move(path + ".part", path, overwrite: true);
    }

    private static async Task RunAsync(WhisparrSyncHost host, bool byLinkMyFiles)
    {
        if (byLinkMyFiles)
        {
            await host.LinkEntityAsync();
        }
        else
        {
            await host.SyncLibraryAsync();
        }
    }

    // The scene's own row names the first one.
    private static void Records(WhisparrSyncHost host, params string[] files)
    {
        var scene = host.Whisparr.Scenes[0];
        var records = files
            .Select(file => host.Whisparr.HoldsFile(
                scene, WhisparrDouble.RootFolder + file[host.LibraryFolder.Length..], size: 7))
            .ToList();
        host.Whisparr.SceneFiles.Clear();
        host.Whisparr.SceneFiles.AddRange(records);
        scene["movieFile"] = records[0].DeepClone();
    }

    private static IReadOnlyList<string> LinksIn(WhisparrSyncHost host)
        => WhisparrSyncHost.LinksIn(host.LibraryFolder);

    private static IEnumerable<string> Writes(WhisparrSyncHost host)
        => host.Whisparr.Writes.Select(sent => sent.ToString());
}
