using System.Net;
using Cove.Plugins;
using WhisparrSync.Addressing;
using WhisparrSync.LinkTree;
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

    // A torrent that seeds holds the old file under a name of its own. Whisparr goes on showing the old file
    // while its link is there.
    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task ANewFileIsHandedOverOnceThoughTheOldOneHasAnotherNameAndASyncRemovesItsLink(
        bool byLinkMyFiles)
    {
        await using var host = await SyncedAsync();
        var old = Assert.Single(LinksIn(host));
        var seeding = host.LibraryFolder + "/seeding.mp4";
        WhisparrSyncHost.LinkAgain(host.LibraryFolder + "/owned/scene.mp4", seeding);
        await ConvertAsync(host);

        await RunAsync(host, byLinkMyFiles);

        Assert.Equal(["POST command"], Writes(host));
        var link = Assert.Single(LinksIn(host), link => link != old);
        Assert.Equal([InWhisparr(host, link)], HandedOver(host));

        Records(host, old, link);
        host.Whisparr.Forget();
        await RunAsync(host, byLinkMyFiles);
        await host.SyncLibraryAsync();

        Assert.Empty(host.Whisparr.Writes);
        Assert.Equal([link], LinksIn(host));
        Assert.True(File.Exists(seeding));
    }

    [Fact]
    public async Task TheLinkToAnOldFileThatHasAnotherNameStaysWhereWhisparrRefusesTheNewOne()
    {
        await using var host = await SyncedAsync();
        var old = Assert.Single(LinksIn(host));
        WhisparrSyncHost.LinkAgain(host.LibraryFolder + "/owned/scene.mp4", host.LibraryFolder + "/seeding.mp4");
        await ConvertAsync(host);
        host.Whisparr.Answering = sent => sent.Is(HttpMethod.Post, "command")
            ? WhisparrDouble.Json(HttpStatusCode.BadRequest, "[]")
            : null;

        var said = (await host.SyncLibraryAsync()).Summaries[^1];

        Assert.EndsWith("1 not imported, 1 waiting for a later job.", said, StringComparison.Ordinal);
        Assert.Contains(old, LinksIn(host));
    }

    // Whisparr answers the command before it runs it, and calls an import that failed completed.
    [Theory]
    [InlineData(false, "1 waiting for a later job.")]
    [InlineData(true, "No link to a deleted file was found.")]
    public async Task TheOldLinkStaysWhereWhisparrAcceptsTheNewFileAndNeverRecordsIt(bool seeds, string cleanedUp)
    {
        await using var host = await SyncedAsync();
        var old = Assert.Single(LinksIn(host));
        await ConvertAsync(host, seeds);
        host.Whisparr.Answering = sent => sent.Is(HttpMethod.Post, "command")
            ? WhisparrDouble.Json(
                HttpStatusCode.Created,
                host.Whisparr.HoldsCommand("ManualImport", "files", 1, "completed").ToJsonString())
            : null;

        var said = (await host.SyncLibraryAsync()).Summaries[^1];

        Assert.EndsWith("1 imported by Whisparr, 1 waiting for a later job.", said, StringComparison.Ordinal);
        Assert.Contains(old, LinksIn(host));
        Assert.Equal(cleanedUp, await CleanUpAsync(host));
        Assert.Contains(old, LinksIn(host));

        host.Whisparr.Answering = null;
        said = (await host.SyncLibraryAsync()).Summaries[^1];

        Assert.EndsWith("1 imported by Whisparr, 1 link removed.", said, StringComparison.Ordinal);
        Assert.DoesNotContain(old, LinksIn(host));
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task OneSyncWaitsForTheImportAndThenRemovesTheOldLink(bool seeds)
    {
        await using var host = await SyncedAsync();
        var old = Assert.Single(LinksIn(host));
        await ConvertAsync(host, seeds);
        host.Whisparr.ReadsBeforeAnImportBegins = 1;
        var linkedDuringTheImport = new List<bool>();
        host.Whisparr.Arriving = _ =>
        {
            if (host.Whisparr.Commands[^1]["status"]!.GetValue<string>() is "queued" or "started")
            {
                linkedDuringTheImport.Add(LinksIn(host).Contains(old));
            }

            return Task.CompletedTask;
        };

        var said = (await host.SyncLibraryAsync()).Summaries[^1];

        Assert.EndsWith("1 imported by Whisparr, 1 link removed.", said, StringComparison.Ordinal);
        Assert.NotEmpty(linkedDuringTheImport);
        Assert.DoesNotContain(false, linkedDuringTheImport);
        Assert.Equal([InWhisparr(host, Assert.Single(LinksIn(host)))], RecordedIn(host));
    }

    // The link is then the only name of the old file, which was written less than an hour ago.
    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public async Task TheOldLinkStaysWhereTheTorrentIsRemovedWithItsDataDuringTheImport(bool whisparrRecordsTheNewFile)
    {
        await using var host = await SyncedAsync();
        var old = Assert.Single(LinksIn(host));
        await ConvertAsync(host, seeds: true);
        File.SetLastWriteTimeUtc(old, host.Clock.GetUtcNow().UtcDateTime);
        host.Whisparr.ReadsBeforeAnImportBegins = 1;
        host.Whisparr.Answering = sent => !whisparrRecordsTheNewFile && sent.Is(HttpMethod.Post, "command")
            ? WhisparrDouble.Json(
                HttpStatusCode.Created,
                host.Whisparr.HoldsCommand("ManualImport", "files", 1, "completed").ToJsonString())
            : null;
        host.Whisparr.Arriving = _ =>
        {
            if (HandedOver(host).Any())
            {
                File.Delete(host.LibraryFolder + "/seeding.mp4");
            }

            return Task.CompletedTask;
        };

        var said = (await host.SyncLibraryAsync()).Summaries[^1];

        Assert.False(File.Exists(host.LibraryFolder + "/seeding.mp4"));
        Assert.Contains(old, LinksIn(host));
        Assert.EndsWith("1 imported by Whisparr, 1 waiting for a later job.", said, StringComparison.Ordinal);
    }

    [Fact]
    public async Task TheOldLinkOfAnImportThatEndsAfterTheSyncGoesAfterTheNextScan()
    {
        var clock = new WaitingClock { Ahead = TimeSpan.FromHours(2) };
        await using var host = await SyncedAsync(clock);
        var old = Assert.Single(LinksIn(host));
        await ConvertAsync(host);
        host.Whisparr.ReadsBeforeAnImportBegins = int.MaxValue;
        clock.OnWait = () =>
        {
            clock.Ahead += TimeSpan.FromMinutes(1);
            return Task.CompletedTask;
        };

        var said = (await host.SyncLibraryAsync()).Summaries[^1];

        Assert.EndsWith("1 imported by Whisparr, 1 waiting for a later job.", said, StringComparison.Ordinal);
        Assert.Contains(old, LinksIn(host));

        host.Whisparr.FinishRefreshes();
        await host.EndLibraryScanAsync();

        Assert.Equal("1 link removed.", (await host.RunJobsAsync()).Summaries[^1]);
        Assert.DoesNotContain(old, LinksIn(host));
    }

    // Cove still has the path from before the rename, and nothing at that path can be read.
    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task TheLinkToAFileThatWasRenamedOutsideCoveStays(bool byLinkMyFiles)
    {
        await using var host = await SyncedAsync();
        var second = host.LibraryFolder + "/owned/second.mp4";
        await host.AddFileAsync(second, videoId: 1);
        await host.SyncLibraryAsync();
        var links = LinksIn(host);
        Assert.Equal(2, links.Count);
        File.Move(second, host.LibraryFolder + "/owned/renamed.mp4");

        await RunAsync(host, byLinkMyFiles);
        var said = (await host.SyncLibraryAsync()).Summaries[^1];

        Assert.Equal(links, LinksIn(host));
        Assert.DoesNotContain("waiting", said, StringComparison.Ordinal);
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

    // Whisparr downloads a monitored scene again where it finds none of its files.
    [Theory]
    [InlineData("the lookup", 0)]
    [InlineData("the folder", 0)]
    [InlineData("the quality", 0)]
    [InlineData("the import", 1)]
    [InlineData("a refused import", 1)]
    public async Task TheOldLinkWaitsForTheSyncThatHandsTheNewFileOver(string failing, int imports)
    {
        await using var host = await SyncedAsync();
        var old = Assert.Single(LinksIn(host));
        await ConvertAsync(host);
        ForgetsWhatWhisparrSaidAfterTheChecks(host);
        host.Whisparr.AnswersAfterTheChecks(sent => failing switch
        {
            "the lookup" when sent.Is(HttpMethod.Post, "movie/list") || sent.Is(HttpMethod.Post, "movie")
                => WhisparrDouble.Error(),
            "the folder" when sent.Is(HttpMethod.Get, "filesystem") => WhisparrDouble.Error(),
            "the quality" when sent.Is(HttpMethod.Get, "manualimport") => WhisparrDouble.Json(HttpStatusCode.OK, "[]"),
            "the import" when sent.Is(HttpMethod.Post, "command") => WhisparrDouble.Lost(),
            "a refused import" when sent.Is(HttpMethod.Post, "command")
                => WhisparrDouble.Json(HttpStatusCode.BadRequest, "[]"),
            _ => null,
        });

        var said = (await host.SyncLibraryAsync()).Summaries[^1];

        Assert.Contains("1 waiting for a later job", said, StringComparison.Ordinal);
        Assert.Contains(old, LinksIn(host));
        Assert.Equal(imports, HandedOver(host).Count());

        host.Whisparr.Answering = null;
        host.Clock.Advance(FolderAgreementCache.RefusedLifetime);
        said = (await host.SyncLibraryAsync()).Summaries[^1];

        Assert.EndsWith("1 imported by Whisparr, 1 link removed.", said, StringComparison.Ordinal);
        Assert.DoesNotContain(old, LinksIn(host));
    }

    [Fact]
    public async Task TheJobAfterADeleteKeepsTheOldLinkUntilWhisparrRecordsTheNewFile()
    {
        await using var host = await SyncedAsync();
        var old = Assert.Single(LinksIn(host));
        await ConvertAsync(host);
        host.Whisparr.Answering = sent => sent.Is(HttpMethod.Post, "command")
            ? WhisparrDouble.Json(HttpStatusCode.BadRequest, "[]")
            : null;
        await host.SyncLibraryAsync();
        var current = Assert.Single(LinksIn(host), link => link != old);

        Assert.Equal("1 waiting for a later job.", await CleanUpAsync(host));
        Assert.Contains(old, LinksIn(host));

        Records(host, old, current);

        Assert.Equal("1 link removed.", await CleanUpAsync(host));
        Assert.Equal([current], LinksIn(host));
    }

    // Whisparr named the download itself, so its record names no link that Cove made.
    [Fact]
    public async Task TheJobAfterADeleteRemovesTheLinkOfTheDeletedCopyWhereWhisparrRecordsItsOwnDownload()
    {
        await using var host = await SyncedAsync();
        var deleted = Assert.Single(LinksIn(host));
        var download = deleted[..deleted.LastIndexOf('/')] + "/Studio - Title WEBDL-1080p.mp4";
        WhisparrSyncHost.LinkAgain(
            await host.AddFileAsync(host.LibraryFolder + "/owned/download.mp4", videoId: 1), download);
        Records(host, download);
        await host.SyncLibraryAsync();
        Assert.Equal(3, LinksIn(host).Count);
        File.Delete(host.LibraryFolder + "/owned/scene.mp4");

        Assert.Equal("1 link removed.", await CleanUpAsync(host));

        Assert.DoesNotContain(deleted, LinksIn(host));
        Assert.Contains(download, LinksIn(host));
        Assert.Equal(2, LinksIn(host).Count);
    }

    // Nothing was handed over yet, so Whisparr still has only the file that is gone.
    [Fact]
    public async Task TheJobAfterADeleteKeepsTheOldLinkOfASceneThatHasASecondFile()
    {
        await using var host = await SyncedAsync();
        var old = Assert.Single(LinksIn(host));
        await host.AddFileAsync(host.LibraryFolder + "/owned/second.mp4", videoId: 1);
        await host.SyncLibraryAsync();
        await ConvertAsync(host);

        Assert.Equal("1 waiting for a later job.", await CleanUpAsync(host));

        Assert.Contains(old, LinksIn(host));
        Assert.Equal(2, LinksIn(host).Count);
    }

    [Theory]
    [InlineData("POST movie/list")]
    [InlineData("GET moviefile")]
    public async Task TheOldLinkStaysForTheNextScanWhereWhisparrDoesNotSayWhatItRecords(string request)
    {
        await using var host = await SyncedAsync();
        var old = Assert.Single(LinksIn(host));
        await ConvertAsync(host);
        host.Whisparr.LosesTheConnectionOn(HttpMethod.Post, "command");
        await host.SyncLibraryAsync();
        Records(host, old, Assert.Single(LinksIn(host), link => link != old));
        host.Whisparr.Answering = sent => sent.ToString() == request ? WhisparrDouble.Error() : null;

        Assert.Equal("1 waiting for a later job.", await CleanUpAsync(host));
        Assert.Contains(old, LinksIn(host));

        host.Whisparr.Answering = null;
        await host.EndLibraryScanAsync();
        await host.RunJobsAsync();

        Assert.DoesNotContain(old, LinksIn(host));
    }

    [Fact]
    public async Task TheJobAfterADeleteRemovesTheOldLinkOfASceneThatWhisparrDoesNotHave()
    {
        await using var host = await SyncedAsync();
        var old = Assert.Single(LinksIn(host));
        await ConvertAsync(host);
        host.Whisparr.LosesTheConnectionOn(HttpMethod.Post, "command");
        await host.SyncLibraryAsync();
        host.Whisparr.Answering = null;
        host.Whisparr.Scenes.Clear();

        Assert.Equal("1 link removed.", await CleanUpAsync(host));

        Assert.DoesNotContain(old, LinksIn(host));
    }

    // The jobs after a scan and Link my file run beside a library sync. The new file is on the disk alone,
    // because the sync goes by the files that it read before.
    [Theory]
    [InlineData("POST movie/list")]
    [InlineData("GET manualimport")]
    public async Task ALinkThatAnotherJobMakesDuringTheSyncStays(string request)
    {
        await using var host = await SyncedAsync();
        var old = Assert.Single(LinksIn(host));
        await ConvertAsync(host);
        var made = string.Empty;
        host.Whisparr.Arriving = async sent =>
        {
            // Two links once the sync has linked the new file.
            if (sent.ToString() == request && made.Length == 0 && LinksIn(host).Count == 2)
            {
                var second = host.LibraryFolder + "/owned/second.mp4";
                await File.WriteAllTextAsync(second, "a second file", Ct);
                made = TreePathGuard.LinkPathIn(
                    old[..old.LastIndexOf('/')], TreeLinkPort.Identify(second)!.Identity, second)!;
                WhisparrSyncHost.LinkAgain(second, made);
            }
        };

        await host.SyncLibraryAsync();

        Assert.NotEmpty(made);
        Assert.Contains(made.Replace('\\', '/'), LinksIn(host));
        Assert.DoesNotContain(old, LinksIn(host));
    }

    // Whisparr took no file of the scene, and it downloads a monitored one that has none.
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

    // The scene names its old file in both cases, and only the list of its files says whether the new one is
    // recorded.
    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public async Task ASceneIsMonitoredOnlyWhereWhisparrRecordsItsNewFile(bool recorded)
    {
        await using var host = await SyncedAsync();
        var old = Assert.Single(LinksIn(host));
        await ConvertAsync(host);
        host.Whisparr.FinishRefreshes();
        host.Whisparr.FailsImports = true;
        host.Whisparr.Arriving = sent =>
        {
            if (recorded && sent.Is(HttpMethod.Get, "command") && HandedOver(host).Any())
            {
                Records(host, [old, .. LinksIn(host).Where(link => link != old)]);
            }

            return Task.CompletedTask;
        };

        await host.SyncLibraryAsync(alsoMonitor: true);

        Assert.True(host.Whisparr.Scenes[0]["hasFile"]!.GetValue<bool>());
        Assert.Equal(recorded, host.Whisparr.Scenes[0]["monitored"]!.GetValue<bool>());
    }

    // Without them a sync links nothing, so it hands nothing over. An unanswered read is held for a while, and
    // the sync reads them again only for the scenes it adds.
    [Fact]
    public async Task TheOldLinkStaysInASyncThatDoesNotKnowTheRootFolders()
    {
        await using var host = await SyncedAsync();
        var old = Assert.Single(LinksIn(host));
        await ConvertAsync(host);
        host.Whisparr.LosesTheConnectionOn(HttpMethod.Post, "command");
        await host.SyncLibraryAsync();
        Assert.Equal(2, LinksIn(host).Count);
        ForgetsWhatWhisparrSaidAfterTheChecks(host);
        var reads = 0;
        host.Whisparr.AnswersAfterTheChecks(
            sent => sent.Is(HttpMethod.Get, "rootfolder") && ++reads == 1 ? WhisparrDouble.Error() : null);

        var said = (await host.SyncLibraryAsync()).Summaries[^1];

        Assert.Contains("1 waiting for a later job", said, StringComparison.Ordinal);
        Assert.Contains("Cove could not read Whisparr's root folders.", said, StringComparison.Ordinal);
        Assert.Contains(old, LinksIn(host));
    }

    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    // The clock stands two hours after the files, because a link whose file changed within the hour is kept.
    private static async Task<WhisparrSyncHost> SyncedAsync(TimeProvider? clock = null)
    {
        var host = await WhisparrSyncHost.StartAsync(
            clock: clock ?? new MovableClock(DateTimeOffset.UtcNow.AddHours(2)));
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

    // Cove holds the paths and the root folders for a while.
    private static void ForgetsWhatWhisparrSaidAfterTheChecks(WhisparrSyncHost host)
        => host.Whisparr.AtTheEndOfTheChecks(() =>
        {
            host.Clock.Advance(FolderAgreementCache.Lifetime);
            return Task.CompletedTask;
        });

    // The new file is written first, so that it cannot get the number of the old one. A torrent that seeds
    // holds the old one under a name of its own.
    private static async Task ConvertAsync(WhisparrSyncHost host, bool seeds = false)
    {
        var path = host.LibraryFolder + "/owned/scene.mp4";
        if (seeds)
        {
            WhisparrSyncHost.LinkAgain(path, host.LibraryFolder + "/seeding.mp4");
        }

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

    // As after the delete of another video, which leaves no link. The scan starts the job where the last
    // one read the folders a moment ago.
    private static async Task<string> CleanUpAsync(WhisparrSyncHost host)
    {
        await host.Extension.OnEventAsync(new ExtensionEvent("video.deleted", "video", 2), Ct);
        await host.EndLibraryScanAsync();
        return (await host.RunJobsAsync()).Summaries[^1];
    }

    // The scene's own row names the first one.
    private static void Records(WhisparrSyncHost host, params string[] files)
    {
        var scene = host.Whisparr.Scenes[0];
        var records = files
            .Select(file => host.Whisparr.HoldsFile(
                scene, InWhisparr(host, file), size: 7))
            .ToList();
        host.Whisparr.SceneFiles.Clear();
        host.Whisparr.SceneFiles.AddRange(records);
        scene["movieFile"] = records[0].DeepClone();
    }

    private static string InWhisparr(WhisparrSyncHost host, string link)
        => WhisparrDouble.RootFolder + link[host.LibraryFolder.Length..];

    private static IEnumerable<string> HandedOver(WhisparrSyncHost host)
        => host.Whisparr.Writes
            .Where(sent => sent.Route == "command")
            .SelectMany(sent => sent.Json!["files"]!.AsArray())
            .Select(file => file!["path"]!.GetValue<string>());

    private static IEnumerable<string> RecordedIn(WhisparrSyncHost host)
        => host.Whisparr.SceneFiles.Select(file => file["path"]!.GetValue<string>());

    private static IReadOnlyList<string> LinksIn(WhisparrSyncHost host)
        => WhisparrSyncHost.LinksIn(host.LibraryFolder);

    private static IEnumerable<string> Writes(WhisparrSyncHost host)
        => host.Whisparr.Writes.Select(sent => sent.ToString());
}
