using System.Globalization;
using Cove.Core.Auth;
using Cove.Core.Entities;
using Cove.Core.Interfaces;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging;
using WhisparrSync.Contracts;
using WhisparrSync.Import;
using WhisparrSync.Research;
using WhisparrSync.Tests.TestSupport;

namespace WhisparrSync.Tests.Research;

public sealed class DownloadResearchTests
{
    private const string Scan = "scan-1";

    // Research compares the hash that the scan makes.
    [Fact]
    public async Task ADownloadedVideoIsResearchedOnceItsScanIsOverAndItsGapsAreFilled()
    {
        await using var host = await StartAsync();
        await using var worker = await RunningWorker.StartWithAPassAsync(host);
        await DownloadAsync(host);
        var scan = host.Jobs.Holding(Scan, "scan");
        await worker.WakeAsync();
        Assert.Single(host.Scans.Started);

        host.Jobs.Holds(scan with { Status = JobStatus.Running });
        await worker.WakeAsync();
        Assert.Empty(host.Research.Started);

        host.Jobs.Holds(scan with { Status = JobStatus.Completed });
        await worker.WakeAsync();
        await worker.WakeAsync();

        var (options, principal) = Assert.Single(host.Research.Started);
        Assert.Equal([(await host.ArrivedAsync()).VideoId!.Value], options!.VideoIds);
        Assert.False(options.DryRun);
        Assert.Equal(PrincipalKind.System, principal);

        // Cove overwrites where it gets no strategies, and uses its scrapers where it gets no sources.
        Assert.Empty(options.FieldStrategies!);
        Assert.Equal(["https://stashdb.org/graphql"], options.Sources);
        Assert.Empty(await WaitingAsync(host));
    }

    // Cove adds to the ones that are there, so a tag that the user removed would come back.
    [Fact]
    public async Task AVideoThatHasTagsOrPerformersGetsNoMoreOfThem()
    {
        await using var host = await StartAsync();
        await using var worker = await RunningWorker.StartWithAPassAsync(host);
        var tagged = await DownloadAsync(host, 1);
        var cast = await DownloadAsync(host, 2);
        var blank = await DownloadAsync(host, 3);
        await using (var db = host.NewContext())
        {
            db.Add(new VideoTag { VideoId = tagged, Tag = new Tag { Name = "Outdoor" } });
            db.Add(new VideoPerformer { VideoId = cast, PerformerId = await host.Library.PerformerAsync() });
            await db.SaveChangesAsync(TestContext.Current.CancellationToken);
        }

        await worker.WakeAsync();
        await worker.WakeAsync();

        Assert.Equal(
            [(tagged, false, true), (cast, true, false), (blank, true, true)],
            host.Research.Started
                .Select(run => (Assert.Single(run.Options!.VideoIds!), run.Options.SetTags, run.Options.SetPerformers))
                .OrderBy(run => run.Item1));
    }

    // Below that, Cove puts the other scene in the place of the link and asks nobody.
    [Theory]
    [InlineData(60, 90)]
    [InlineData(97, 97)]
    public async Task ASceneIsAppliedOnlyWhereItIsSureEnoughForCoveToQuestionALink(int setInCove, int asked)
    {
        await using var host = await StartAsync();
        host.Configuration.Scraping.IdentifyDefaults.AutoApplyMinConfidence = setInCove;
        await using var worker = await RunningWorker.StartWithAPassAsync(host);
        await DownloadAsync(host);

        await worker.WakeAsync();
        await worker.WakeAsync();

        Assert.Equal(asked, Assert.Single(host.Research.Started).Options!.MinConfidence);
    }

    // The history is empty, so nothing but the stored row brings the file back.
    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task ARestartBeforeTheResearchLosesNoVideo(bool scanHadStarted)
    {
        await using var host = await StartAsync();
        await using (var worker = await RunningWorker.StartWithAPassAsync(host))
        {
            await DownloadAsync(host);
            host.Whisparr.History.Clear();
            host.Jobs.Holding(Scan, "scan");
            if (scanHadStarted)
            {
                await worker.WakeAsync();
                await worker.WakeAsync();
            }
        }

        Assert.Equal(scanHadStarted ? 1 : 0, host.Scans.Started.Count);
        Assert.Empty(host.Research.Started);
        await host.RestartAsync();

        await using var next = await RunningWorker.StartWithAPassAsync(host);
        await next.WakeAsync();
        await next.WakeAsync();

        var arrived = await host.ArrivedAsync();
        Assert.Equal(scanHadStarted ? 2 : 1, host.Scans.Started.Count);
        Assert.Equal([arrived.Path], host.Scans.Started[^1]!.Paths);
        Assert.Equal([arrived.VideoId!.Value], Assert.Single(host.Research.Started).Options!.VideoIds);
        Assert.Empty(await WaitingAsync(host));
    }

    [Fact]
    public async Task ARestartTakesUpEveryFileThatWaitsAndForgetsOneThatIsGone()
    {
        const int Files = FollowUpScanCoalescer.PendingCeiling + 1;
        await using var host = await StartAsync();
        var scene = await host.Library.UntitledSceneAsync();
        await using (var db = host.NewContext())
        {
            for (var file = 0; file < Files; file++)
            {
                db.Add(new FileToResearchEntity
                {
                    FileId = await host.Library.FileAsync($"{host.LibraryFolder}/waiting/{file}.mp4", scene),
                });
            }

            db.Add(new FileToResearchEntity { FileId = int.MaxValue });
            await db.SaveChangesAsync(TestContext.Current.CancellationToken);
        }

        await using var worker = await RunningWorker.StartWithAPassAsync(host);
        for (var wake = 0; wake < 3; wake++)
        {
            await worker.WakeAsync();
        }

        Assert.Equal(
            [FollowUpScanCoalescer.PendingCeiling, 1], host.Scans.Started.Select(scan => scan!.Paths!.Count));
        Assert.Empty(await WaitingAsync(host));
    }

    // A change to the video has Renamer rename the file, and Whisparr loses a file that Renamer moves
    // before it is linked.
    [Fact]
    public async Task WithRenamerADownloadIsChangedOnlyOnceItIsLinked()
    {
        await using var host = await StartAsync();
        host.Renamer.Install();
        await using var worker = await RunningWorker.StartWithAPassAsync(host);
        host.Whisparr.MediaManagement["copyUsingHardlinks"] = false;
        Assert.False((await host.GetAsync<SetupCheckView>("setup")).Ready);
        await DownloadAsync(host);
        for (var wake = 0; wake < 3; wake++)
        {
            await worker.WakeAsync();
        }

        Assert.True(Assert.Single(host.Research.Started).Options!.DryRun);

        host.Whisparr.MediaManagement["copyUsingHardlinks"] = true;
        await worker.PassAsync();
        await worker.WakeAsync();
        await host.RunJobsAsync();
        await worker.WakeAsync();
        await worker.WakeAsync();

        Assert.Single(WhisparrSyncHost.LinksIn(host.LibraryFolder));
        Assert.Equal([true, false], host.Research.Started.Select(run => run.Options!.DryRun));
    }

    // The history is empty here too. The Research before the link changed nothing, so it has to run again.
    [Fact]
    public async Task ARestartAfterThatLosesNoDownloadThatWaitsForItsLink()
    {
        await using var host = await StartAsync();
        host.Renamer.Install();
        host.Whisparr.MediaManagement["copyUsingHardlinks"] = false;
        await using (var worker = await RunningWorker.StartWithAPassAsync(host))
        {
            Assert.False((await host.GetAsync<SetupCheckView>("setup")).Ready);
            await DownloadAsync(host);
            host.Whisparr.History.Clear();
            for (var wake = 0; wake < 3; wake++)
            {
                await worker.WakeAsync();
            }

            Assert.True(Assert.Single(host.Research.Started).Options!.DryRun);
        }

        await host.RestartAsync();
        host.Whisparr.MediaManagement["copyUsingHardlinks"] = true;
        await using var next = await RunningWorker.StartWithAPassAsync(host);
        for (var wake = 0; wake < 3; wake++)
        {
            await next.WakeAsync();
            await host.RunJobsAsync();
        }

        Assert.Single(WhisparrSyncHost.LinksIn(host.LibraryFolder));
        Assert.Equal([true, false], host.Research.Started.Select(run => run.Options!.DryRun));
        Assert.Empty(await WaitingAsync(host));
    }

    // The stored file still says that it waits for its link, so its Research changes nothing.
    [Fact]
    public async Task ALinkThatCouldNotBeStoredIsMadeAndResearchedAgainAfterARestart()
    {
        await using var host = await StartAsync();
        host.Renamer.Install();
        await using (var worker = await RunningWorker.StartWithAPassAsync(host))
        {
            await DownloadAsync(host);
            host.Whisparr.History.Clear();
            await worker.WakeAsync();
            using (new WatchedQueries(
                host,
                "UPDATE \"whisparrsync_files_to_research\"",
                () => throw new InvalidOperationException("The database gave no answer.")))
            {
                await host.RunJobsAsync();
            }

            for (var wake = 0; wake < 3; wake++)
            {
                await worker.WakeAsync();
            }

            Assert.True(Assert.Single(host.Research.Started).Options!.DryRun);
            Assert.Single(await WaitingAsync(host));
        }

        await host.RestartAsync();
        await using var next = await RunningWorker.StartWithAPassAsync(host);
        for (var wake = 0; wake < 3; wake++)
        {
            await next.WakeAsync();
            await host.RunJobsAsync();
        }

        Assert.False(host.Research.Started[^1].Options!.DryRun);
        Assert.Empty(await WaitingAsync(host));
    }

    // The scan began before the link job, and its Research starts while that job works. The history is empty,
    // so nothing but the stored row brings the file back.
    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task ACancelledLinkLosesNoDownloadWhoseResearchStartedMeanwhile(bool coveGoesOn)
    {
        await using var host = await StartAsync();
        host.Renamer.Install();
        host.Whisparr.MediaManagement["copyUsingHardlinks"] = false;
        await using (var worker = await RunningWorker.StartWithAPassAsync(host))
        {
            Assert.False((await host.GetAsync<SetupCheckView>("setup")).Ready);
            await DownloadAsync(host);
            host.Whisparr.History.Clear();
            var scan = host.Jobs.Holding(Scan, "scan");
            await worker.WakeAsync();
            await worker.WakeAsync();
            Assert.Single(host.Scans.Started);

            host.Whisparr.MediaManagement["copyUsingHardlinks"] = true;
            await worker.PassAsync();
            await worker.WakeAsync();
            using var cancelled = new CancellationTokenSource();
            host.Whisparr.Arriving = async sent =>
            {
                if (sent.Is(HttpMethod.Post, "command") && !cancelled.IsCancellationRequested)
                {
                    host.Jobs.Holds(scan with { Status = JobStatus.Completed });
                    await worker.WakeAsync();
                    Assert.True(Assert.Single(host.Research.Started).Options!.DryRun);
                    await cancelled.CancelAsync();
                }
            };
            await host.RunJobsAsync(cancelled);

            Assert.True(cancelled.IsCancellationRequested);
            for (var wake = 0; coveGoesOn && wake < 3; wake++)
            {
                await worker.WakeAsync();
            }

            Assert.Equal(coveGoesOn ? 2 : 1, host.Research.Started.Count);
            Assert.Single(await WaitingAsync(host));
        }

        host.Whisparr.Arriving = _ => Task.CompletedTask;
        await host.RestartAsync();
        await using var next = await RunningWorker.StartWithAPassAsync(host);
        for (var wake = 0; wake < 3; wake++)
        {
            await next.WakeAsync();
            await host.RunJobsAsync();
        }

        Assert.False(host.Research.Started[^1].Options!.DryRun);
        Assert.Empty(await WaitingAsync(host));
    }

    // Cove takes a request without a video as one for the whole library.
    [Fact]
    public async Task AFileThatBelongsToNoVideoWhenItIsScannedStartsNoResearch()
    {
        await using var host = await StartAsync();
        await using var worker = await RunningWorker.StartWithAPassAsync(host);
        await DownloadAsync(host);
        await host.Library.ChangeAsync<VideoFile>(
            (await host.Library.FileAtAsync((await host.ArrivedAsync()).Path))!.Value, file => file.VideoId = null);

        await worker.WakeAsync();
        await worker.WakeAsync();

        Assert.Single(host.Scans.Started);
        Assert.Empty(host.Research.Started);
    }

    // Cove fails the job of such a run, which the user never started.
    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task WithoutAMetadataServerNoResearchIsStarted(bool hasABlankOne)
    {
        await using var host = await StartAsync();
        await using var worker = await RunningWorker.StartWithAPassAsync(host);
        await DownloadAsync(host);
        var servers = host.Configuration.Scraping.MetadataServers.ToList();
        host.Configuration.Scraping.MetadataServers.Clear();
        if (hasABlankOne)
        {
            host.Configuration.Scraping.MetadataServers.AddRange(TestProviderCatalogues.Configured(" ").Scraping.MetadataServers);
        }

        await worker.WakeAsync();
        await worker.WakeAsync();
        Assert.Single(host.Scans.Started);

        // The batch was dropped, so a server that is set up later starts nothing for it.
        host.Configuration.Scraping.MetadataServers.Clear();
        host.Configuration.Scraping.MetadataServers.AddRange(servers);
        await worker.WakeAsync();

        Assert.Empty(host.Research.Started);
    }

    [Fact]
    public async Task AResearchThatCannotBeStartedIsLoggedAndStartedAtALaterWake()
    {
        await using var host = await StartAsync();
        await using var worker = await RunningWorker.StartWithAPassAsync(host);
        await DownloadAsync(host);
        host.Research.Refusing = new InvalidOperationException("Cove takes no job now.");
        await worker.WakeAsync();
        await worker.WakeAsync();
        Assert.Contains(host.Log.Lines, line => line.Level == LogLevel.Warning
            && line.Message.Contains("Research", StringComparison.Ordinal));

        host.Research.Refusing = null;
        await worker.WakeAsync();

        Assert.Single(host.Research.Started);
    }

    private static Task<WhisparrSyncHost> StartAsync()
        => WhisparrSyncHost.StartSetUpAsync(new MovableClock(new DateTimeOffset(2026, 12, 12, 9, 30, 0, TimeSpan.Zero)));

    private static async Task<List<FileToResearchEntity>> WaitingAsync(WhisparrSyncHost host)
    {
        await using var db = host.NewContext();
        return await db.Set<FileToResearchEntity>().ToListAsync(TestContext.Current.CancellationToken);
    }

    // One of several scenes, and the video it became.
    private static async Task<int> DownloadAsync(WhisparrSyncHost host, int scene)
    {
        var name = string.Create(CultureInfo.InvariantCulture, $"/arrived/scene{scene}.mp4");
        await host.DeliverTakenAsync(host.Whisparr.Downloads(
            string.Create(CultureInfo.InvariantCulture, $"44444444-4444-4444-8444-{scene:D12}"),
            WhisparrDouble.RootFolder + name,
            host.Clock.GetUtcNow()));
        return (await host.FilesAsync()).Single(file => file.Path.EndsWith(name, StringComparison.Ordinal)).VideoId!.Value;
    }

    private static Task DownloadAsync(WhisparrSyncHost host)
        => host.DeliverTakenAsync(host.Whisparr.Downloads(
            ExampleLibrary.OwnedScene, WhisparrDouble.RootFolder + "/arrived/scene.mp4", host.Clock.GetUtcNow()));
}
