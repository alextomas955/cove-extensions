using Cove.Core.Auth;
using Cove.Core.Entities;
using Microsoft.EntityFrameworkCore;
using WhisparrSync.Contracts;
using WhisparrSync.Import;
using WhisparrSync.Options;
using WhisparrSync.Tests.TestSupport;

namespace WhisparrSync.Tests.Api;

// The files that were not imported, as the settings page lists them, dismisses them and tries them again.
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

    [Fact]
    public async Task HistoryRowsThatCouldNotBeReadAreCountedWithNoFileListed()
    {
        await using var host = await WhisparrSyncHost.StartAsync();
        await StoreAsync(host, recordsContained: 3);

        var banner = await ReadAsync(host);

        Assert.Empty(banner.Roots);
        Assert.Equal(3, banner.RecordsContained);
    }

    // The page can stay open for hours before the press.
    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task ADismissClearsWhatThePageShowedAndKeepsWhatWasRecordedAfter(bool recordedAfter)
    {
        await using var host = await StartAsync();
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
        await using var host = await StartAsync();
        foreach (var path in new[] { Root + "/unlisted.mp4", Root + "/older.mp4", Arrived, Root + "/newer.mp4" })
        {
            await DeliverAsync(host, path);
        }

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
        await using var host = await StartAsync();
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
        await using var host = await StartAsync();

        await DeliverAsync(host, Arrived, scene: null);

        var listed = Assert.Single(Assert.Single((await ReadAsync(host)).Roots).NewestPaths);
        Assert.Equal((true, false), (listed.CanRetry, listed.HasSceneId));
    }

    [Fact]
    public async Task TryAgainWaitsWhereCoveHasNoMetadataServerOfThatSource()
    {
        await using var host = await StartAsync();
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
        await using var host = await StartAsync(clock);
        var rootFolder = host.Whisparr.RootFolders[0]!.DeepClone();
        host.Whisparr.RootFolders.Clear();
        clock.Advance(ReportedRootCache.Lifetime);
        await DeliverAsync(host, Arrived);
        Assert.Equal("", Assert.Single((await ReadAsync(host)).Roots).Root);
        host.Whisparr.RootFolders.Add(rootFolder);
        clock.Advance(ReportedRootCache.Lifetime);

        var tried = await TryAgainAsync(host, root: "");

        Assert.Equal(ImportRetryOutcome.Refused, tried.Outcome);
        AssertListedOnce(tried.Banner, ImportRefusalCause.NotFoundUnderAnyRoot);
    }

    // An entry stored before deliveries were kept has none to run again.
    [Fact]
    public async Task AnEntryStoredWithoutItsDeliveryCannotBeTriedAgain()
    {
        await using var host = await StartAsync();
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
        await using var host = await StartAsync();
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

    private static async Task<WhisparrSyncHost> StartAsync(TimeProvider? clock = null)
    {
        var host = await WhisparrSyncHost.StartAsync(clock: clock);
        await host.FinishSetupAsync();
        return host;
    }

    private static string OnDisk(WhisparrSyncHost host)
        => host.Configuration.CovePaths.Single().Path + Arrived[Root.Length..];

    // Written and not recorded, so Cove does not know the file yet.
    private static async Task PutFileAsync(WhisparrSyncHost host)
    {
        Directory.CreateDirectory(Path.GetDirectoryName(OnDisk(host))!);
        await File.WriteAllTextAsync(OnDisk(host), "an invented download", Ct);
    }

    private static async Task DeliverAsync(
        WhisparrSyncHost host, string path, string? scene = ExampleLibrary.OtherScene)
    {
        using var answered = await host.DeliverAsync(new
        {
            eventType = "Download",
            movie = new { stashId = scene, itemType = "Scene" },
            movieFile = new { path, size = "an invented download".Length },
        });
        answered.EnsureSuccessStatusCode();
    }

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
            ImportHealth = new ImportHealthAggregate { RecordsContained = recordsContained },
            InstanceSettings = stored.InstanceSettings with { ImportRefusals = [.. refusals] },
        });
    }
}
