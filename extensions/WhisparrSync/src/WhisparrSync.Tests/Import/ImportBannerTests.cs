using System.Text.Json.Nodes;
using Cove.Core.Auth;
using Cove.Core.Entities;
using Microsoft.EntityFrameworkCore;
using WhisparrSync.Addressing;
using WhisparrSync.Contracts;
using WhisparrSync.Import;
using WhisparrSync.Options;
using WhisparrSync.Tests.TestSupport;

namespace WhisparrSync.Tests.Import;

public sealed class ImportBannerTests
{
    private const string Root = WhisparrDouble.RootFolder;

    private const string Arrived = Root + "/arrived/scene.mp4";

    // The stored count is larger than the paths kept beside it. The line with no root is for a file
    // under none of Whisparr's root folders, and it is the only place that fault shows.
    [Fact]
    public async Task EachLineSaysTheStoredCountAndTheCauseOfEachPathItKeeps()
    {
        await using var host = await WhisparrSyncHost.StartAsync();
        await StoreAsync(
            host,
            recordsContained: 41,
            new ImportRootRefusals
            {
                Root = ImportRefusalProjector.NoReportedRoot,
                CountSinceLastSuccess = 4,
                NewestPaths = [new() { Path = "/x.mp4", Cause = ImportRefusalCause.OutsideWhisparrRootFolders }],
            },
            new ImportRootRefusals
            {
                Root = Root,
                CountSinceLastSuccess = 7,
                NewestPaths =
                [
                    new() { Path = Root + "/c.mp4", Cause = ImportRefusalCause.Unreadable },
                    new() { Path = Root + "/b.mp4", Cause = ImportRefusalCause.AmbiguousCandidates },
                    new() { Path = Root + "/a.mp4", Cause = ImportRefusalCause.NotFoundUnderAnyRoot },
                ],
            });

        var banner = await ReadAsync(host);

        Assert.Equal([("", 4), (Root, 7)], banner.Roots.Select(line => (line.Root, line.CountSinceLastSuccess)));
        Assert.Equal(
            [
                ("/x.mp4", ImportRefusalCause.OutsideWhisparrRootFolders),
                (Root + "/c.mp4", ImportRefusalCause.Unreadable),
                (Root + "/b.mp4", ImportRefusalCause.AmbiguousCandidates),
                (Root + "/a.mp4", ImportRefusalCause.NotFoundUnderAnyRoot),
            ],
            banner.Roots.SelectMany(line => line.NewestPaths).Select(path => (path.Path, path.Cause)));
        Assert.Equal(41, banner.RecordsContained);
    }

    // The page can stay open for hours before the press.
    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task ADismissClearsWhatThePageShowedAndKeepsWhatWasRecordedAfter(bool recordedAfter)
    {
        await using var host = await WhisparrSyncHost.StartSetUpAsync();
        await StoreAsync(host, recordsContained: 3);
        foreach (var path in new[] { "/1.mp4", "/2.mp4", "/3.mp4", "/4.mp4" })
        {
            await DeliverAsync(host, Root + path);
        }

        var shown = await ReadAsync(host);
        Assert.Equal(4, Assert.Single(shown.Roots).CountSinceLastSuccess);
        if (recordedAfter)
        {
            await DeliverAsync(host, Root + "/later.mp4");
            await DeliverAsync(host, "/elsewhere/a.mp4");
            await StoreAsync(
                host, recordsContained: 4, [.. (await host.StoredOptionsAsync()).InstanceSettings.ImportRefusals]);
        }

        var left = await host.PostAsync<ImportBannerView>("import/banner/dismiss", shown);

        Assert.Equal(
            recordedAfter ? [(Root, 1), ("", 1)] : [],
            left.Roots.Select(line => (line.Root, line.CountSinceLastSuccess)));
        Assert.Equal(
            recordedAfter ? [Root + "/later.mp4", "/elsewhere/a.mp4"] : [],
            left.Roots.SelectMany(line => line.NewestPaths).Select(path => path.Path));
        Assert.Equal(recordedAfter ? 1 : 0, left.RecordsContained);
        Assert.Equivalent(left, await ReadAsync(host), strict: true);
    }

    // The request names a path, so the scene comes from the delivery that was stored. The caller may see
    // no video. The other files of the root folder are still missing, on either side of this one and
    // whether or not the line still lists them.
    [Fact]
    public async Task TryAgainImportsTheFileAndLeavesTheOthersOfItsRootFolderListedAndCounted()
    {
        await using var host = await WhisparrSyncHost.StartSetUpAsync();
        await DeliverAsync(host, Root + "/unlisted.mp4", "44444444-4444-4444-8444-000000000001");
        await DeliverAsync(host, Root + "/older.mp4", "44444444-4444-4444-8444-000000000002");
        await DeliverAsync(host, Arrived);
        await DeliverAsync(host, Root + "/newer.mp4", "44444444-4444-4444-8444-000000000003");

        await PutFileAsync(host);
        host.Caller = WhisparrSyncHost.CallerHolding(Permissions.ExtensionsConfigure);

        var tried = await TryAgainAsync(host);

        Assert.Equal(ImportRetryOutcome.InLibrary, tried.Outcome);
        Assert.Equal((OnDisk(host), null), Assert.Single(host.Scans.Imported));
        await using (var db = host.NewContext())
        {
            var video = await db.Set<Video>().Include(row => row.RemoteIds).SingleAsync(Ct);
            Assert.Equal(ExampleLibrary.OtherScene, Assert.Single(video.RemoteIds).RemoteId);
        }

        var line = Assert.Single(tried.Banner.Roots);
        Assert.Equal((Root, 3), (line.Root, line.CountSinceLastSuccess));
        Assert.Equal([Root + "/newer.mp4", Root + "/older.mp4"], line.NewestPaths.Select(listed => listed.Path));
    }

    [Fact]
    public async Task TryAgainOnAFileStillMissingKeepsItsLine()
    {
        await using var host = await WhisparrSyncHost.StartSetUpAsync();
        await DeliverAsync(host, Arrived);

        var tried = await TryAgainAsync(host);

        Assert.Equal(ImportRetryOutcome.Refused, tried.Outcome);
        AssertListedOnce(tried.Banner, ImportRefusalCause.NotFoundUnderAnyRoot);
        Assert.Empty(host.Scans.Imported);
    }

    // The import reads the scene from the stored delivery alone, so the page has to say where it names none.
    [Fact]
    public async Task AFileWhoseDeliveryNamedNoSceneIsListedWithNoSceneId()
    {
        await using var host = await WhisparrSyncHost.StartSetUpAsync();
        var delivery = Reported(host, Arrived);
        delivery["movie"]!.AsObject().Remove("stashId");
        await host.DeliverTakenAsync(delivery);

        var listed = Assert.Single(Assert.Single((await ReadAsync(host)).Roots).NewestPaths);
        Assert.Equal((true, false), (listed.CanRetry, listed.HasSceneId));
    }

    [Fact]
    public async Task TryAgainWaitsWhereCoveHasNoMetadataServerOfThatSource()
    {
        await using var host = await WhisparrSyncHost.StartSetUpAsync();
        await DeliverAsync(host, Arrived);
        await PutFileAsync(host);
        host.Configuration.Scraping.MetadataServers.Clear();

        var tried = await TryAgainAsync(host);

        Assert.Equal(ImportRetryOutcome.Held, tried.Outcome);
        AssertListedOnce(tried.Banner, ImportRefusalCause.NotFoundUnderAnyRoot);
        Assert.Empty(host.Scans.Imported);
    }

    // Whisparr had no root folder when the file arrived, which is the fault of none of them. It has one
    // now, so the file belongs on the line of that root folder.
    [Fact]
    public async Task TryAgainRefusedForAnotherCauseMovesTheFileToTheLineOfThatCause()
    {
        var clock = new MovableClock(DateTimeOffset.UtcNow);
        await using var host = await WhisparrSyncHost.StartSetUpAsync(clock);
        var rootFolder = host.Whisparr.RootFolders[0]!.DeepClone();
        host.Whisparr.RootFolders.Clear();
        clock.Advance(ReportedRootCache.Lifetime);
        await DeliverAsync(host, Arrived);
        Assert.Equal("", Assert.Single((await ReadAsync(host)).Roots).Root);
        host.Whisparr.RootFolders.Add(rootFolder);

        var tried = await TryAgainAsync(host, root: "");

        Assert.Equal(ImportRetryOutcome.Refused, tried.Outcome);
        AssertListedOnce(tried.Banner, ImportRefusalCause.NotFoundUnderAnyRoot);
    }

    // The answer that refused the file is still held when the user presses.
    [Theory]
    [InlineData(true, ImportRefusalCause.NoWhisparrRootFolders)]
    [InlineData(false, ImportRefusalCause.WhisparrRootFoldersNotRead)]
    public async Task TryAgainImportsTheFileRightAfterTheRootFoldersAreFixed(
        bool answers, ImportRefusalCause cause)
    {
        var clock = new MovableClock(DateTimeOffset.UtcNow);
        await using var host = await WhisparrSyncHost.StartSetUpAsync(clock);
        clock.Advance(ReportedRootCache.Lifetime);
        var rootFolder = host.Whisparr.RootFolders[0]!.DeepClone();
        if (answers)
        {
            host.Whisparr.RootFolders.Clear();
        }
        else
        {
            host.Whisparr.LosesTheConnectionOn(HttpMethod.Get, "rootfolder");
        }

        await host.DeliverTakenAsync(
            host.Whisparr.Downloads(ExampleLibrary.OtherScene, Arrived, clock.GetUtcNow()));
        Assert.Equal([("", Arrived, cause)], await host.RefusedAsync());
        host.Whisparr.Answering = null;
        if (answers)
        {
            host.Whisparr.RootFolders.Add(rootFolder);
        }

        var tried = await TryAgainAsync(host, root: "");

        Assert.Equal(ImportRetryOutcome.InLibrary, tried.Outcome);
        Assert.Empty(tried.Banner.Roots);
    }

    // Only the path that the user entered for the library says where a root folder inside it is, and it counts
    // once Whisparr has shown a file there.
    [Fact]
    public async Task TryAgainAsksWhisparrAgainForALibraryPathThatItCouldNotShow()
    {
        var clock = new MovableClock(DateTimeOffset.UtcNow);
        await using var host = await WhisparrSyncHost.StartSetUpAsync(clock);
        host.Whisparr.RootFolders.Clear();
        host.Whisparr.HoldsRootFolder(Root + "/arrived", accessible: true);
        await host.PutAsync<FolderMappingSaveResult>(
            "addressing/folder-mappings", new { coveRoot = host.LibraryFolder, instancePath = Root });
        clock.Advance(FolderAgreementCache.Lifetime);
        host.Whisparr.LosesTheConnectionOn(HttpMethod.Get, "filesystem");
        await host.DeliverTakenAsync(
            host.Whisparr.Downloads(ExampleLibrary.OtherScene, Arrived, clock.GetUtcNow()));
        Assert.Equal(
            [(Root + "/arrived", Arrived, ImportRefusalCause.NotFoundUnderAnyRoot)], await host.RefusedAsync());
        host.Whisparr.Answering = null;

        var tried = await TryAgainAsync(host, root: Root + "/arrived");

        Assert.Equal(ImportRetryOutcome.InLibrary, tried.Outcome);
        Assert.Equal((OnDisk(host), null), Assert.Single(host.Scans.Imported));
    }

    // A delivery whose path is too long to keep has nothing to run again.
    [Fact]
    public async Task AnEntryStoredWithoutItsDeliveryCannotBeTriedAgain()
    {
        await using var host = await WhisparrSyncHost.StartSetUpAsync();
        await StoreAsync(host, recordsContained: 0, new ImportRootRefusals
        {
            Root = Root,
            CountSinceLastSuccess = 1,
            NewestPaths = [new() { Path = Arrived, Cause = ImportRefusalCause.NotFoundUnderAnyRoot }],
        });
        await PutFileAsync(host);

        var tried = await TryAgainAsync(host);

        Assert.Equal(ImportRetryOutcome.NotRetryable, tried.Outcome);
        Assert.False(Assert.Single(Assert.Single(tried.Banner.Roots).NewestPaths).CanRetry);
        Assert.Empty(host.Scans.Imported);
    }

    [Fact]
    public async Task APathThatIsNotListedUnderThatRootFolderRunsNothing()
    {
        await using var host = await WhisparrSyncHost.StartSetUpAsync();
        await DeliverAsync(host, Arrived);
        await PutFileAsync(host);

        var tried = await TryAgainAsync(host, root: "/elsewhere");

        Assert.Equal(ImportRetryOutcome.NotRetryable, tried.Outcome);
        AssertListedOnce(tried.Banner, ImportRefusalCause.NotFoundUnderAnyRoot);
        Assert.Empty(host.Scans.Imported);
    }

    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    private static void AssertListedOnce(ImportBannerView banner, ImportRefusalCause cause)
    {
        var line = Assert.Single(banner.Roots);
        Assert.Equal((Root, 1), (line.Root, line.CountSinceLastSuccess));
        Assert.Equal(
            new ImportBannerPathLine(Arrived, cause, CanRetry: true, HasSceneId: true),
            Assert.Single(line.NewestPaths));
    }

    private static string OnDisk(WhisparrSyncHost host)
        => host.LibraryFolder + Arrived[Root.Length..];

    // Written and not recorded, so Cove does not know the file yet.
    private static async Task PutFileAsync(WhisparrSyncHost host)
    {
        Directory.CreateDirectory(Path.GetDirectoryName(OnDisk(host))!);
        await File.WriteAllTextAsync(OnDisk(host), "an invented download", Ct);
    }

    private static Task DeliverAsync(WhisparrSyncHost host, string path, string scene = ExampleLibrary.OtherScene)
        => host.DeliverTakenAsync(Reported(host, path, scene));

    private static JsonObject Reported(
        WhisparrSyncHost host, string path, string scene = ExampleLibrary.OtherScene)
        => host.Whisparr.Reports(
            scene, path, "an invented download".Length, DateTimeOffset.UtcNow);

    private static Task<ImportBannerView> ReadAsync(WhisparrSyncHost host)
        => host.GetAsync<ImportBannerView>("import/banner");

    private static Task<ImportRetryResult> TryAgainAsync(WhisparrSyncHost host, string root = Root)
        => host.PostAsync<ImportRetryResult>("import/banner/retry", new ImportRetryRequest(root, Arrived));

    private static async Task StoreAsync(
        WhisparrSyncHost host, int recordsContained, params ImportRootRefusals[] refusals)
    {
        var stored = await host.StoredOptionsAsync();
        await host.StoreOptionsAsync(stored with
        {
            RecordsContained = recordsContained,
            InstanceSettings = stored.InstanceSettings with { ImportRefusals = [.. refusals] },
        });
    }
}
