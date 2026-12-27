using System.Net;
using Cove.Core.Entities;
using Cove.Core.Interfaces;
using Cove.Plugins;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using WhisparrSync.Contracts;
using WhisparrSync.Linking;
using WhisparrSync.Options;
using WhisparrSync.Tests.TestSupport;

namespace WhisparrSync.Tests.Linking;

// "Link after a scan": the job a library scan of Cove's starts for the files it added, and the one that
// saving a video starts when the video has got an id since. Both read on from a stored position.
public sealed class AddedFilesLinkTests
{
    private const string One = "00000000-0000-4000-8000-000000000001";

    private const string Two = "00000000-0000-4000-8000-000000000002";

    private const string Three = "00000000-0000-4000-8000-000000000003";

    private const string OneLinked = "1 folder created, 1 file linked, 1 imported by Whisparr.";

    private const string NoId =
        "Some files were not linked. Their videos have no ID from the metadata source Whisparr uses.";

    private const string TriedAgain =
        " Whisparr's answer about some scenes could not be read, so the job stopped. The job after the next "
            + "scan tries their files again.";

    private const string MoreFiles =
        " Cove added more files than one job takes. The job after each later scan takes the next ones.";

    // The files added before this day are not the setting's to link.
    private static readonly DateTime TurnedOn = Day(0);

    [Theory]
    [InlineData(false, 1, 0)]
    [InlineData(true, -1, 0)]
    [InlineData(true, 1, 1)]
    public async Task ScansStartOneJobOnlyWhileTheSettingIsOnAndAFileWasAddedSince(bool on, int added, int jobs)
    {
        await using var host = await StartAsync(on: on);
        await AddAsync(host, One, added);

        await host.EndLibraryScanAsync();
        await host.EndLibraryScanAsync();

        Assert.Equal(
            jobs,
            host.Jobs.Enqueued.Count(job =>
                job.Type == $"ext:{host.Extension.Id}:link-added-files" && job.Exclusive));
    }

    [Fact]
    public async Task AScanBeforeTheSetupIsFinishedStartsNoJobAndTheFirstOneAfterItLinksTheFile()
    {
        await using var host = await StartAsync();
        await AddAsync(host, One);
        var webhook = host.Whisparr.Notifications.ToList();
        host.Whisparr.Notifications.Clear();
        Assert.False((await host.PostAsync<SetupCheckView>("setup/check")).Ready);

        await host.EndLibraryScanAsync();

        Assert.Empty(host.Jobs.Enqueued);
        Assert.Equal((TurnedOn, 0), await PositionAsync(host));

        host.Whisparr.Notifications.AddRange(webhook);
        await host.HoldSetupAsync();

        Assert.Equal(OneLinked, await ScanAndRunAsync(host));
    }

    [Fact]
    public async Task OnlyTheFilesAddedSinceAreLinkedAndThePositionMovesPastThem()
    {
        await using var host = await StartAsync();
        await AddAsync(host, One, day: -1);
        await AddAsync(host, Two, day: 3);

        Assert.Equal(OneLinked, await ScanAndRunAsync(host));
        Assert.Equal([Two], ScenesRead(host));
        Assert.Equal((Day(3), 0), await PositionAsync(host));
    }

    [Fact]
    public async Task FilesAddedAtOneInstantAcrossTwoPagesAreEachHandedOverOnce()
    {
        await using var host = await StartAsync(filesInOnePage: () => 1);
        await AddAsync(host, One);
        await AddAsync(host, Two);

        await ScanAndRunAsync(host);

        Assert.Equal([One, Two], ScenesRead(host));
        Assert.Equal(2, host.Whisparr.SceneFiles.Count);
    }

    // No later scan reports the file as new again, so the position stays before it.
    [Theory]
    [InlineData("GET movie", false)]
    [InlineData("GET movie", true)]
    [InlineData("PUT movie/", true)]
    [InlineData("GET manualimport", true)]
    [InlineData("POST command", true)]
    public async Task AFileWhisparrGaveNoAnswerAboutIsLinkedByTheJobAfterTheNextScan(string request, bool lost)
    {
        await using var host = await StartAsync();
        await AddAsync(host, One);
        host.Whisparr.Answering = sent => (sent.ToString().StartsWith(request, StringComparison.Ordinal), lost) switch
        {
            (true, true) => WhisparrDouble.Lost(),
            (true, false) => WhisparrDouble.Error(),
            _ => null,
        };
        await host.EndLibraryScanAsync();

        var stopped = await host.RunJobsAsync();

        Assert.EndsWith(TriedAgain, stopped.Summaries[^1], StringComparison.Ordinal);
        Assert.Equal(JobUnitOutcome.Failed, Assert.Single(stopped.Units).Outcome);
        Assert.Equal((TurnedOn, 1), await PositionAsync(host));

        host.Whisparr.Answering = null;
        Assert.EndsWith("1 file linked, 1 imported by Whisparr.", await ScanAndRunAsync(host), StringComparison.Ordinal);
    }

    [Fact]
    public async Task AFileWhisparrRefusedIsAFailureAndIsNotTriedAgain()
    {
        await using var host = await StartAsync();
        await AddAsync(host, One);
        host.Whisparr.Answering = sent => sent.Is(HttpMethod.Post, "command")
            ? WhisparrDouble.Json(HttpStatusCode.BadRequest, "[]")
            : null;
        await host.EndLibraryScanAsync();

        var progress = await host.RunJobsAsync();

        Assert.Equal(
            "1 folder created, 1 file linked, 0 imported by Whisparr, 1 not imported.",
            progress.Summaries[^1]);
        Assert.Equal(JobUnitOutcome.Failed, Assert.Single(progress.Units).Outcome);
        await host.EndLibraryScanAsync();
        Assert.Single(host.Jobs.Enqueued);
    }

    [Fact]
    public async Task AJobWhoseSetupIsNotFinishedWhenItStartsSendsNothingAndIsAFailure()
    {
        await using var host = await StartAsync();
        await AddAsync(host, One);
        await host.EndLibraryScanAsync();
        host.Whisparr.Notifications.Clear();

        var progress = await host.RunJobsAsync();

        Assert.Empty(host.Whisparr.Writes);
        Assert.Equal(JobUnitOutcome.Failed, Assert.Single(progress.Units).Outcome);
        Assert.StartsWith(
            "Nothing was changed. Whisparr Sync setup is not finished.",
            Assert.Single(progress.Summaries),
            StringComparison.Ordinal);
    }

    [Fact]
    public async Task AFileThreeScansFailedAtIsPassedAndTheFilesAfterItAreLinked()
    {
        await using var host = await StartAsync();
        await AddAsync(host, One, day: 1);
        await AddAsync(host, Two, day: 2);
        host.Whisparr.Answering = Unread(One);

        await ScanAndRunAsync(host);
        await ScanAndRunAsync(host);
        Assert.Equal([One], ScenesRead(host));
        Assert.Equal((TurnedOn, 2), await PositionAsync(host));

        Assert.Equal(
            "1 folder created, 1 file linked, 1 imported by Whisparr, 1 scene not confirmed by Whisparr.",
            await ScanAndRunAsync(host));
        Assert.Equal([One, Two], ScenesRead(host));
        Assert.Equal((Day(2), 0), await PositionAsync(host));
        Assert.Single(
            host.Log.Lines, line => line.Message.Contains("so the job moved past it", StringComparison.Ordinal));
    }

    // Whisparr answers in the same way after every scan where a folder is too large to list.
    [Theory]
    [InlineData(true, 1)]
    [InlineData(false, 3)]
    public async Task ALibraryFolderWhisparrTellsNothingOfHoldsTheFilesInAnotherBackForThreeScansAtMost(
        bool answers, int scans)
    {
        await using var host = await StartAsync();
        var archive = host.AddLibraryFolder("/archive");
        await AddAsync(host, One, day: 1, archive + "/archived");
        await AddAsync(host, Two, day: 2, archive + "/archived");
        await AddAsync(host, Three, day: 3);
        host.Whisparr.Answering = sent => (sent.Is(HttpMethod.Get, "filesystem")
            && sent.Query("path")!.Contains("archived", StringComparison.Ordinal), answers) switch
        {
            (true, true) => WhisparrDouble.TooLong(),
            (true, false) => WhisparrDouble.Error(),
            _ => null,
        };

        for (var scan = 1; scan < scans; scan++)
        {
            await ScanAndRunAsync(host);
            Assert.Equal([One], ScenesRead(host));
        }

        Assert.Contains(
            $" 1 imported by Whisparr. Nothing under {archive} was linked: Cove could not read Whisparr's answer ",
            await ScanAndRunAsync(host),
            StringComparison.Ordinal);
        Assert.Equal([One, Two, Three], ScenesRead(host));
        await host.EndLibraryScanAsync();
        Assert.Equal(scans, host.Jobs.Enqueued.Count);
    }

    [Theory]
    [InlineData(10, NoId)]
    [InlineData(11, NoId + MoreFiles)]
    public async Task AJobReadsTenPagesAndTheNextOneGoesOnFromThere(int files, string said)
    {
        await using var host = await StartAsync(filesInOnePage: () => 1);
        for (var day = 1; day <= files; day++)
        {
            await AddAsync(host, null, day);
        }

        Assert.Equal(said, await ScanAndRunAsync(host));
        Assert.Equal((Day(10), 0), await PositionAsync(host));
    }

    // Cove raises the event for every save of a video. The second save comes while the job waits for the
    // id to be stored.
    [Fact]
    public async Task ASceneThatGotItsIdAfterItsFileWasPassedIsLinkedOnce()
    {
        var clock = new WaitingClock();
        await using var host = await StartAsync(clock);
        var (scene, _) = await PassedAsync(host);
        await IdentifyAsync(host, scene, One);
        await SaveAsync(host, scene);
        clock.OnWait = () => SaveAsync(host, scene);

        Assert.Equal(OneLinked, await RunAsync(host));
        await SaveAsync(host, scene);

        Assert.Null(clock.OnWait);
        Assert.Equal(2, host.Jobs.Enqueued.Count);
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public async Task ASaveStartsNoJobForAFileFromBeforeTheSettingOrWhileTheSettingIsOff(bool off)
    {
        await using var host = await StartAsync();
        var (scene, earlier) = await PassedAsync(host);
        if (off)
        {
            await host.StoreOptionsAsync(await host.StoredOptionsAsync() with { LinkAfterScan = null });
        }

        await IdentifyAsync(host, off ? scene : earlier, One);
        await SaveAsync(host, off ? scene : earlier);

        Assert.Single(host.Jobs.Enqueued);
    }

    [Fact]
    public async Task ASceneWhoseAnswerCouldNotBeReadIsLinkedByTheJobOfItsNextSave()
    {
        await using var host = await StartAsync();
        var (first, second) = await TwoPassedAsync(host);
        await IdentifyAsync(host, first, One);
        await IdentifyAsync(host, second, Two);
        await SaveAsync(host, second);
        host.Whisparr.Answering = Unread(Two);

        Assert.Equal(
            "1 folder created, 1 file linked, 1 imported by Whisparr, 1 scene not confirmed by Whisparr." + TriedAgain,
            await RunAsync(host));

        host.Whisparr.Answering = null;
        await SaveAsync(host, second);
        Assert.Equal(OneLinked, await RunAsync(host));
        Assert.Equal([Two], ScenesRead(host));
    }

    // The count of failures is of one scene, so the next one that fails starts from one.
    [Fact]
    public async Task ASceneThreeScansFailedAtIsPassedAndTheNextOneIsCountedFromOne()
    {
        await using var host = await StartAsync();
        var (first, second) = await TwoPassedAsync(host);
        await IdentifyAsync(host, first, One);
        await IdentifyAsync(host, second, Two);
        host.Whisparr.Answering = Unread(One, Two);
        await ScanAndRunAsync(host);
        await ScanAndRunAsync(host);
        Assert.Equal([One], ScenesRead(host));

        Assert.StartsWith(
            "0 imported by Whisparr, 2 scenes not confirmed by Whisparr. ", await ScanAndRunAsync(host), StringComparison.Ordinal);
        Assert.Equal([One, Two], ScenesRead(host));

        host.Whisparr.Answering = null;
        Assert.Equal(OneLinked, await ScanAndRunAsync(host));
        Assert.Equal([Two], ScenesRead(host));
        var jobs = host.Jobs.Enqueued.Count;
        await host.EndLibraryScanAsync();
        Assert.Equal(jobs, host.Jobs.Enqueued.Count);
    }

    // Many saves can fail within one short outage.
    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public async Task TheJobsOfSavesPassNoSceneHoweverManyOfThemFail(bool passedBefore)
    {
        await using var host = await StartAsync();
        var (first, second) = await TwoPassedAsync(host);
        if (passedBefore)
        {
            await IdentifyAsync(host, second, Two);
        }
        else
        {
            await AddAsync(host, Two, day: 5);
        }

        await IdentifyAsync(host, first, One);
        host.Whisparr.Answering = Unread(Two);
        for (var failures = 1; failures <= 4; failures++)
        {
            await SaveAsync(host, first);
            await RunAsync(host);
            Assert.Equal([Two], ScenesRead(host));
        }

        host.Whisparr.Answering = null;
        await ScanAndRunAsync(host);

        Assert.Equal([Two, One], ScenesRead(host));
    }

    // A save starts the job first each time, and the scan finds it waiting.
    [Fact]
    public async Task AScanThatFindsTheJobOfASaveWaitingCountsAsAScan()
    {
        await using var host = await StartAsync();
        var (scene, _) = await PassedAsync(host);
        await IdentifyAsync(host, scene, One);
        await AddAsync(host, Two, day: 5);
        host.Whisparr.Answering = Unread(Two);

        for (var failures = 1; failures <= 3; failures++)
        {
            await SaveAsync(host, scene);
            await ScanAndRunAsync(host);
        }

        Assert.Equal([Two, One], ScenesRead(host));
        Assert.Equal(4, host.Jobs.Enqueued.Count);
    }

    [Fact]
    public async Task ALibraryPathWhisparrDoesNotSeeIsRememberedForTheSettingsPage()
    {
        await using var host = await StartAsync();
        var unseen = host.AddLibraryFolder("/not/a/root/folder");
        await AddAsync(host, One, folder: unseen + "/unseen");

        await ScanAndRunAsync(host);

        Assert.Equal(
            unseen, Assert.Single((await host.StoredOptionsAsync()).InstanceSettings.OutboundRefusals).Root);
        Assert.Empty(host.Whisparr.Writes);
    }

    // An import made without comparing the root folders can copy the files. They stay for the next job.
    [Fact]
    public async Task WhereTheRootFoldersAreNotReadNoFileIsLinkedAndThePositionStays()
    {
        var clock = new WaitingClock();
        await using var host = await StartAsync(clock);
        await AddAsync(host, One);
        await host.EndLibraryScanAsync();
        host.Whisparr.Forget();
        host.Whisparr.Answering = sent => sent.Is(HttpMethod.Get, "rootfolder")
            && host.Whisparr.Requests.Count(earlier => earlier.Is(HttpMethod.Get, "rootfolder")) > 1
                ? WhisparrDouble.Json(HttpStatusCode.OK, "{}")
                : null;
        host.Whisparr.Arriving = sent =>
        {
            clock.Ahead += sent.Is(HttpMethod.Get, "config/host") ? TimeSpan.FromMinutes(5) : TimeSpan.Zero;
            return Task.CompletedTask;
        };

        var said = (await host.RunJobsAsync()).Summaries[^1];

        Assert.Equal("No files were linked. Cove could not read Whisparr's root folders.", said);
        Assert.Empty(host.Whisparr.Writes);
        Assert.Equal((TurnedOn, 0), await PositionAsync(host));
    }

    // The files before the new day are not the setting's to link any more.
    [Fact]
    public async Task ASettingTurnedOffAndOnWhileAJobRunsKeepsItsNewPosition()
    {
        await using var host = await StartAsync();
        await AddAsync(host, One);
        host.Whisparr.Arriving = async sent =>
        {
            if (sent.Is(HttpMethod.Get, "movie"))
            {
                await host.StoreOptionsAsync(await host.StoredOptionsAsync() with
                {
                    LinkAfterScan = LinkAfterScanMark.TurnedOnAt(Day(9)),
                });
            }
        };

        await ScanAndRunAsync(host);

        Assert.Equal((Day(9), 0), await PositionAsync(host));
    }

    [Fact]
    public async Task AJobCancelledPartWaySaysWhatItLinkedAndThatItWasCancelled()
    {
        await using var host = await StartAsync();
        await AddAsync(host, One, day: 1);
        await AddAsync(host, Two, day: 2);
        await host.EndLibraryScanAsync();
        using var stopping = new CancellationTokenSource();
        host.Whisparr.Arriving = sent => sent.Is(HttpMethod.Get, "movie") && sent.Query("stashId") == Two
            ? stopping.CancelAsync()
            : Task.CompletedTask;

        var ran = await host.RunJobsAsync(stopping);

        Assert.Equal(
            "1 folder created, 1 file linked, 1 imported by Whisparr, then cancelled.", ran.Summaries[^1]);
        Assert.Equal(JobStatus.Cancelled, host.Jobs.GetAllJobs()[^1].Status);
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public async Task ASceneThatGetsAnotherIdIsCountedFromOne(bool passedBefore)
    {
        await using var host = await StartAsync();
        var (scene, _) = await TwoPassedAsync(host);
        if (!passedBefore)
        {
            scene = await AddAsync(host, null, day: 5);
        }

        await IdentifyAsync(host, scene, One);
        host.Whisparr.Answering = Unread(One, Two);
        await ScanAndRunAsync(host);
        await ScanAndRunAsync(host);
        await using (var db = host.NewContext())
        {
            await db.Set<VideoRemoteId>().Where(row => row.VideoId == scene).ExecuteDeleteAsync(Ct);
        }

        await IdentifyAsync(host, scene, Two);
        await ScanAndRunAsync(host);
        host.Whisparr.Answering = null;

        Assert.Equal(OneLinked, await ScanAndRunAsync(host));
        Assert.Equal([Two], ScenesRead(host));
    }

    // The second save arrives after the first has found no job and before the first one's job is listed. It
    // ends there where nothing holds it back, and waits for the lock where something does.
    [Fact]
    public async Task TwoSavesAtOnceStartOneJob()
    {
        await using var host = await StartAsync();
        var (first, second) = await TwoPassedAsync(host);
        await IdentifyAsync(host, first, One);
        await IdentifyAsync(host, second, Two);
        var jobs = host.Jobs.Enqueued.Count;
        Task? other = null;
        host.Jobs.OnEnqueue = () =>
        {
            var waiting = Monitor.LockContentionCount;
            other = Task.Run(() => SaveAsync(host, second), Ct);
            SpinWait.SpinUntil(
                () => other.IsCompleted || Monitor.LockContentionCount > waiting, TimeSpan.FromSeconds(10));
        };

        await SaveAsync(host, first);
        await other!;

        Assert.Equal(jobs + 1, host.Jobs.Enqueued.Count);
    }

    [Fact]
    public async Task ManyScenesThatGetAnIdAtOnceStartOneJobAndALaterScanTakesTheRest()
    {
        var filesInOnePage = new LinkingSizes().AddedFilesInOnePage;
        await using var host = await StartAsync(filesInOnePage: () => filesInOnePage);
        List<int> scenes = [];
        for (var day = 1; day <= 11; day++)
        {
            scenes.Add(await AddAsync(host, null, day));
        }

        await ScanAndRunAsync(host);
        filesInOnePage = 1;
        foreach (var scene in scenes)
        {
            await IdentifyAsync(host, scene, $"00000000-0000-4000-8000-0000000000{scene:x2}");
        }

        foreach (var scene in scenes)
        {
            await SaveAsync(host, scene);
        }

        Assert.Equal(2, host.Jobs.Enqueued.Count);
        Assert.EndsWith(MoreFiles, await RunAsync(host), StringComparison.Ordinal);
        Assert.Equal(10, host.Whisparr.SceneFiles.Count);

        await ScanAndRunAsync(host);

        Assert.Equal(11, host.Whisparr.SceneFiles.Count);
        Assert.Single(ScenesRead(host));
    }

    // The job has read the ids by then, and is at the scene of the scan.
    [Fact]
    public async Task ASceneThatGetsItsIdWhileAJobRunsIsLinkedByTheJobOfItsSave()
    {
        await using var host = await StartAsync();
        var (scene, _) = await PassedAsync(host);
        await AddAsync(host, Two, day: 5);
        await host.EndLibraryScanAsync();
        host.Whisparr.Forget();
        host.Whisparr.Arriving = async sent =>
        {
            if (sent.Is(HttpMethod.Get, "movie"))
            {
                host.Whisparr.Arriving = _ => Task.CompletedTask;
                await IdentifyAsync(host, scene, One);
                await SaveAsync(host, scene);
            }
        };

        await host.RunJobsAsync();

        Assert.Equal(3, host.Jobs.Enqueued.Count);
        Assert.Equal([Two, One], ScenesRead(host));
        Assert.Equal(2, host.Whisparr.SceneFiles.Count);
    }

    [Fact]
    public async Task AJobCancelledBeforeItLinksAnythingIsStartedAgainByTheNextScan()
    {
        var clock = new WaitingClock();
        await using var host = await StartAsync(clock);
        var (scene, _) = await PassedAsync(host);
        await IdentifyAsync(host, scene, One);
        await SaveAsync(host, scene);
        using var stopping = new CancellationTokenSource();
        clock.OnWait = stopping.CancelAsync;

        await host.RunJobsAsync(stopping);

        Assert.Equal(JobStatus.Cancelled, host.Jobs.GetAllJobs()[^1].Status);
        Assert.Equal(OneLinked, await ScanAndRunAsync(host));
    }

    // Cove gives a row its number before the save ends, so the lower number can come later.
    [Fact]
    public async Task AnIdStoredAfterOneWithAHigherRowNumberIsStillLinked()
    {
        var clock = new WaitingClock();
        await using var host = await StartAsync(clock);
        var (first, second) = await TwoPassedAsync(host);
        await IdentifyAsync(host, second, Two, row: 900);
        await SaveAsync(host, second);
        clock.OnWait = () => IdentifyAsync(host, first, One, row: 899);

        await RunAsync(host);

        Assert.Equal([One, Two], ScenesRead(host));
        Assert.Equal(2, host.Whisparr.SceneFiles.Count);
    }

    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    private static DateTime Day(int day) => new DateTime(2026, 2, 10, 0, 0, 0, DateTimeKind.Utc).AddDays(day);

    private static async Task<WhisparrSyncHost> StartAsync(
        WaitingClock? clock = null, bool on = true, Func<int>? filesInOnePage = null)
    {
        var host = await WhisparrSyncHost.StartSetUpAsync(
            clock ?? new WaitingClock(),
            services =>
            {
                if (filesInOnePage is not null)
                {
                    services.AddTransient(_ => new LinkingSizes { AddedFilesInOnePage = filesInOnePage() });
                }
            });
        await using (var db = host.NewContext())
        {
            await db.VideoFiles.ExecuteUpdateAsync(file => file.SetProperty(row => row.CreatedAt, Day(-5)), Ct);
        }

        if (on)
        {
            await host.StoreOptionsAsync(await host.StoredOptionsAsync() with
            {
                LinkAfterScan = LinkAfterScanMark.TurnedOnAt(TurnedOn),
            });
        }

        await host.HoldSetupAsync();
        return host;
    }

    // A scene with a file that Cove added on that day. Whisparr has the scene where it has an id.
    private static async Task<int> AddAsync(
        WhisparrSyncHost host, string? remoteId, int day = 1, string? folder = null)
    {
        var scene = await host.Library.SceneAsync();
        var path = await host.AddFileAsync(
            $"{folder ?? host.LibraryFolder + "/added"}/{scene}.mp4", scene);
        await using (var db = host.NewContext())
        {
            await db.VideoFiles.Where(file => file.Path == path)
                .ExecuteUpdateAsync(file => file.SetProperty(row => row.CreatedAt, Day(day)), Ct);
        }

        if (remoteId is not null)
        {
            await IdentifyAsync(host, scene, remoteId);
        }

        return scene;
    }

    private static async Task IdentifyAsync(WhisparrSyncHost host, int scene, string remoteId, int row = 0)
    {
        host.Whisparr.Holds(host.Whisparr.Knows(remoteId));
        await using var db = host.NewContext();
        db.Add(new VideoRemoteId { Id = row, VideoId = scene, Endpoint = LibrarySeed.StashDb, RemoteId = remoteId });
        await db.SaveChangesAsync(Ct);
    }

    // Two scenes with no id, whose files a job has passed. The setting was turned on after the second file.
    private static async Task<(int Scene, int Earlier)> PassedAsync(WhisparrSyncHost host)
    {
        var earlier = await AddAsync(host, null, day: -1);
        var scene = await AddAsync(host, null);
        Assert.Equal(NoId, await ScanAndRunAsync(host));
        return (scene, earlier);
    }

    private static async Task<(int First, int Second)> TwoPassedAsync(WhisparrSyncHost host)
    {
        var (first, _) = await PassedAsync(host);
        var second = await AddAsync(host, null, day: 2);
        Assert.Equal(NoId, await ScanAndRunAsync(host));
        return (first, second);
    }

    // What Cove raises after the identify job or the Tagger saves a video.
    private static Task SaveAsync(WhisparrSyncHost host, int scene)
        => host.Extension.OnEventAsync(new ExtensionEvent("video.updated", "video", scene), Ct);

    private static async Task<string> RunAsync(WhisparrSyncHost host)
    {
        host.Whisparr.Forget();
        return (await host.RunJobsAsync()).Summaries[^1];
    }

    private static async Task<string> ScanAndRunAsync(WhisparrSyncHost host)
    {
        await host.EndLibraryScanAsync();
        return await RunAsync(host);
    }

    private static Func<SentRequest, HttpResponseMessage?> Unread(params string[] scenes)
        => sent => sent.Is(HttpMethod.Get, "movie") && scenes.Contains(sent.Query("stashId"))
            ? WhisparrDouble.Error()
            : null;

    // A read that failed is sent a second time, and no job hands one scene over twice.
    private static IEnumerable<string> ScenesRead(WhisparrSyncHost host)
        => host.Whisparr.Requests.Where(sent => sent.Is(HttpMethod.Get, "movie"))
            .Select(sent => sent.Query("stashId")!)
            .Distinct();

    private static async Task<(DateTime AddedAt, int FailedRuns)> PositionAsync(WhisparrSyncHost host)
    {
        var files = (await host.StoredOptionsAsync()).LinkAfterScan!.Files;
        return (files.AddedAtUtc.UtcDateTime, files.FailedAt?.Runs ?? 0);
    }

    // Ends every wait at once, after what a case says happens during it.
    private sealed class WaitingClock : TimeProvider
    {
        public Func<Task>? OnWait { get; set; }

        public TimeSpan Ahead { get; set; }

        public override DateTimeOffset GetUtcNow() => base.GetUtcNow() + Ahead;

        public override ITimer CreateTimer(
            TimerCallback callback, object? state, TimeSpan dueTime, TimeSpan period)
            => base.CreateTimer(
                state => _ = EndAsync(callback, state), state, TimeSpan.Zero, Timeout.InfiniteTimeSpan);

        private async Task EndAsync(TimerCallback callback, object? state)
        {
            if (OnWait is { } onWait)
            {
                OnWait = null;
                await onWait();
            }

            callback(state);
        }
    }
}
