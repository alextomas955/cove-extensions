using Cove.Core.Interfaces;
using Cove.Plugins;
using Microsoft.Extensions.DependencyInjection;
using WhisparrSync.Setup;
using WhisparrSync.Tests.TestSupport;
using WhisparrSync.Whisparr;

namespace WhisparrSync.Tests.Monitoring;

// Driven through the scan hook the host calls, then the job it enqueued. The library root is spelled
// the same in Cove and on the instance, so where a scene is placed is the tree's own doing.
public sealed class AddedFilesLinkTests
{
    private const string CoveRoot = "/config/library";

    private const string SceneBefore = "7d1c2a4e-5b0f-4c55-9a3e-0e2f6a1b9c01";

    private const string SceneAfter = "023bacff-8d1d-4f27-bac5-bdaf833f5616";

    private const string Archive = "/config/archive";

    private const string ArchiveNotLinked =
        " 1 imported by Whisparr. Nothing under /config/archive was linked: Cove could not read "
            + "Whisparr's answer about /config/library/scene 3.mp4.";

    private static readonly string[] ArchivedScenes = [SceneBefore, "5f0e6a52-91c7-4d0b-8a43-6f1f0c2b7d11"];

    private const string HeldWithNoFile =
        """[{"id":31,"monitored":true,"hasFile":false,"path":"/config/library/elsewhere"}]""";

    private static readonly DateTimeOffset Mark = new(2026, 2, 1, 0, 0, 0, TimeSpan.Zero);

    private static CancellationToken TestCt => TestContext.Current.CancellationToken;

    [Theory]
    [InlineData(false, true, 0)]
    [InlineData(true, false, 0)]
    [InlineData(true, true, 1)]
    public async Task ScansEnqueueOneRunOnlyWhileTheSettingIsOnAndAFileFollowsTheMark(
        bool on, bool fileAfterMark, int enqueued)
    {
        await using var host = await LinkingHost();
        var scene = await host.SeedSceneUnderIdentifiedStudioAsync(
            MonitorHost.StoredEndpoint, SceneAfter);
        await host.SeedSceneFileAsync(
            scene,
            CoveRoot + "/vixen",
            fileAfterMark
                ? new DateTime(2026, 3, 1, 0, 0, 0, DateTimeKind.Utc)
                : new DateTime(2026, 1, 1, 0, 0, 0, DateTimeKind.Utc));
        if (on)
        {
            await MarkAsync(host, Mark);
        }

        await ScanAsync(host);
        await ScanAsync(host);

        Assert.Equal(
            enqueued,
            host.Jobs.Enqueued.Count(job =>
                job.Type == "ext:" + host.ExtensionId + ":link-added-files" && job.Exclusive));
    }

    [Fact]
    public async Task AScanBeforeSetupIsReadyEnqueuesNothingAndTheFirstScanAfterItLinksTheFile()
    {
        await using var host = await LinkingHost();
        var scene = await host.SeedSceneUnderIdentifiedStudioAsync(
            MonitorHost.StoredEndpoint, SceneAfter);
        await host.SeedSceneFileAsync(
            scene, CoveRoot + "/vixen", new DateTime(2026, 3, 1, 0, 0, 0, DateTimeKind.Utc));
        await MarkAsync(host, Mark);
        await host.ShareTheLibraryMountAsync();
        host.Setup = MonitorHost.NotReady;
        await host.Services.GetRequiredService<SetupReadingHold>()
            .ReadAsync(host.Services.GetRequiredService<IServiceScopeFactory>(), TestCt);

        await ScanAsync(host);

        Assert.Empty(host.Jobs.Enqueued);
        Assert.Equal((Mark, 0, 0), await StoredPositionAsync(host));

        // The save that completes setup drops the held reading.
        host.Setup = MonitorHost.Ready;
        host.Services.GetRequiredService<SetupReadingHold>().Drop();

        Assert.Equal(
            "1 folder created, 1 file linked, 1 imported by Whisparr.",
            await ScanAndRunAsync(host));
        Assert.Equal([SceneAfter], host.Client.SceneStatuses);
    }

    [Fact]
    public async Task ARunLinksOnlyTheScenesWhoseFilesCoveAddedAfterTheMarkAndMovesTheMark()
    {
        await using var host = await LinkingHost();
        var before = await host.SeedSceneUnderIdentifiedStudioAsync(
            MonitorHost.StoredEndpoint, SceneBefore);
        await host.SeedSceneFileAsync(
            before, CoveRoot + "/blacked", new DateTime(2026, 1, 1, 0, 0, 0, DateTimeKind.Utc));
        var after = await host.SeedSceneUnderIdentifiedStudioAsync(
            MonitorHost.StoredEndpoint, SceneAfter);
        await host.SeedSceneFileAsync(
            after, CoveRoot + "/vixen", new DateTime(2026, 3, 1, 0, 0, 0, DateTimeKind.Utc));
        await MarkAsync(host, Mark);

        var line = await RunAsync(host);

        Assert.Equal("1 folder created, 1 file linked, 1 imported by Whisparr.", line);
        Assert.Equal([SceneAfter], host.Client.SceneStatuses);
        Assert.Equal(
            new DateTimeOffset(2026, 3, 1, 0, 0, 0, TimeSpan.Zero),
            (await host.Options.LoadAsync(TestCt)).LinkAfterScan!.AddedAtUtc);
    }

    [Fact]
    public async Task FilesCoveAddedAtOneInstantAcrossTwoPagesAreEachHandedOverOnce()
    {
        await using var host = await LinkingHost();
        host.Extension.AddedFilesPageSize = 1;
        var added = new DateTime(2026, 3, 1, 0, 0, 0, DateTimeKind.Utc);
        foreach (var remoteId in new[] { SceneBefore, SceneAfter })
        {
            var scene = await host.SeedSceneUnderIdentifiedStudioAsync(
                MonitorHost.StoredEndpoint, remoteId);
            await host.SeedSceneFileAsync(scene, CoveRoot + "/vixen", added);
        }

        await MarkAsync(host, Mark);

        await RunAsync(host);

        Assert.Equal([SceneBefore, SceneAfter], host.Client.SceneStatuses);
    }

    [Theory]
    [InlineData(nameof(IWhisparrClient.ReadSceneByRemoteIdAsync))]
    [InlineData(nameof(IWhisparrClient.MoveEntityFolderAsync))]
    public async Task AnAnswerThatCouldNotBeReadStopsTheRunAndLeavesTheMark(string failing)
    {
        await using var host = await LinkingHost();
        host.Client.Answering(failing, RecordingWhisparrClient.Json(500, "{}"));
        var scene = await host.SeedSceneUnderIdentifiedStudioAsync(
            MonitorHost.StoredEndpoint, SceneAfter);
        await host.SeedSceneFileAsync(
            scene, CoveRoot + "/vixen", new DateTime(2026, 3, 1, 0, 0, 0, DateTimeKind.Utc));
        await MarkAsync(host, Mark);

        var line = await RunAsync(host);

        Assert.EndsWith(
            " 1 folder refused. Whisparr's answer about some scenes could not be read, so the job "
                + "stopped. The job after the next scan tries their files again.",
            line);
        Assert.Equal((Mark, 0, 1), await StoredPositionAsync(host));
    }

    [Theory]
    [InlineData(
        nameof(IWhisparrClient.ReadSceneByRemoteIdAsync),
        500,
        "0 imported by Whisparr, 1 folder refused. Whisparr's answer about some scenes could not be "
            + "read, so the job stopped. The job after the next scan tries their files again.")]
    [InlineData(
        nameof(IWhisparrClient.AttachOwnedFilesAsync),
        400,
        "1 folder created, 1 file linked, 0 imported by Whisparr, 1 folder refused, 1 not imported.")]
    public async Task ARunThatLeftAFileUnlinkedReportsAFailure(string verb, int status, string expected)
    {
        await using var host = await LinkingHost();
        host.Client.Answering(verb, RecordingWhisparrClient.Json(status, "{}"));
        await SeedAddedFileAndScanAsync(host);

        var progress = new RecordingJobProgress();
        await host.Jobs.RunLastAsync(progress, TestCt);

        Assert.Equal(JobUnitOutcome.Failed, Assert.Single(progress.Units).Outcome);
        Assert.Equal(expected, Assert.Single(progress.Summaries));
    }

    [Fact]
    public async Task ARunWhoseSetupIsIncompleteWhenItStartsSendsNothingAndReportsAFailure()
    {
        await using var host = await LinkingHost();
        await SeedAddedFileAndScanAsync(host);
        host.Client.Verbs.Clear();
        host.Setup = MonitorHost.NotReady;

        var progress = new RecordingJobProgress();
        await host.Jobs.RunLastAsync(progress, TestCt);

        Assert.Empty(host.Client.Verbs);
        Assert.Equal(JobUnitOutcome.Failed, Assert.Single(progress.Units).Outcome);
        Assert.StartsWith(
            "Nothing was changed. Whisparr Sync setup is not finished.",
            Assert.Single(progress.Summaries),
            StringComparison.Ordinal);
    }

    // Whisparr goes away part way through a scene. The mark must stay, because no later scan reports
    // that file as new again.
    [Theory]
    [InlineData(nameof(IWhisparrClient.ReadInstanceFolderAsync))]
    [InlineData(nameof(IWhisparrClient.ReadFileAsync))]
    [InlineData(nameof(IWhisparrClient.AttachOwnedFilesAsync))]
    public async Task AFileWhisparrGaveNoAnswerAboutIsLinkedByTheNextRun(string unanswered)
    {
        await using var host = await LinkingHost();
        host.Client.Unreachable.Add(unanswered);
        var scene = await host.SeedSceneUnderIdentifiedStudioAsync(
            MonitorHost.StoredEndpoint, SceneAfter);
        await host.SeedSceneFileAsync(
            scene, CoveRoot + "/vixen", new DateTime(2026, 3, 1, 0, 0, 0, DateTimeKind.Utc));
        await MarkAsync(host, Mark);

        Assert.EndsWith(
            " Whisparr's answer about some scenes could not be read, so the job stopped. The job "
                + "after the next scan tries their files again.",
            await RunAsync(host));
        Assert.Equal((Mark, 0, 1), await StoredPositionAsync(host));
    }

    [Fact]
    public async Task TheRunAfterTheThirdScanToFailAtOneFileStepsPastItAndLinksTheFilesAfterIt()
    {
        await using var host = await LinkingHost();
        host.Client.Answering(
            nameof(IWhisparrClient.ReadSceneByRemoteIdAsync),
            RecordingWhisparrClient.Json(500, "{}"),
            RecordingWhisparrClient.Json(500, "{}"),
            RecordingWhisparrClient.Json(500, "{}"),
            RecordingWhisparrClient.Json(200, HeldWithNoFile));
        var failing = await host.SeedSceneUnderIdentifiedStudioAsync(
            MonitorHost.StoredEndpoint, SceneBefore);
        await host.SeedSceneFileAsync(
            failing, CoveRoot + "/blacked", new DateTime(2026, 3, 1, 0, 0, 0, DateTimeKind.Utc));
        var later = await host.SeedSceneUnderIdentifiedStudioAsync(
            MonitorHost.StoredEndpoint, SceneAfter);
        await host.SeedSceneFileAsync(
            later, CoveRoot + "/vixen", new DateTime(2026, 3, 2, 0, 0, 0, DateTimeKind.Utc));
        await MarkAsync(host, Mark);

        await RunAsync(host);
        await ScanAndRunAsync(host);
        Assert.Equal((Mark, 0, 2), await StoredPositionAsync(host));

        var third = await ScanAndRunAsync(host);

        Assert.Equal("1 folder created, 1 file linked, 1 imported by Whisparr, 1 folder refused.", third);
        Assert.Equal([SceneBefore, SceneBefore, SceneBefore, SceneAfter], host.Client.SceneStatuses);
        Assert.Equal(
            new DateTimeOffset(2026, 3, 2, 0, 0, 0, TimeSpan.Zero),
            (await host.Options.LoadAsync(TestCt)).LinkAfterScan!.AddedAtUtc);
    }

    // Whisparr sends a folder listing too large to read. It sends the same one after every scan.
    [Fact]
    public async Task ALibraryPathWhoseAnswerCannotBeUsedHoldsBackNoFileInAnother()
    {
        await using var host = await HostWithAnArchiveAsync(RecordingWhisparrClient.Json(200, string.Empty));

        await ScanAsync(host);

        Assert.EndsWith(ArchiveNotLinked, await RerunAsync(host));
        Assert.Equal([ArchivedScenes[0], ArchivedScenes[1], SceneAfter], host.Client.SceneStatuses);
    }

    [Fact]
    public async Task ALibraryPathWhisparrNeverAnswersAboutHoldsBackTheFilesInAnotherForThreeScansOnly()
    {
        await using var host = await HostWithAnArchiveAsync(RecordingWhisparrClient.Json(500, string.Empty));

        await ScanAndRunAsync(host);
        await ScanAndRunAsync(host);
        Assert.Equal([ArchivedScenes[0], ArchivedScenes[0]], host.Client.SceneStatuses);

        Assert.EndsWith(ArchiveNotLinked, await ScanAndRunAsync(host));
        Assert.Equal(
            [ArchivedScenes[0], ArchivedScenes[0], .. ArchivedScenes, SceneAfter],
            host.Client.SceneStatuses);
        var enqueued = host.Jobs.Enqueued.Count;
        await ScanAsync(host);
        Assert.Equal(enqueued, host.Jobs.Enqueued.Count);
    }

    [Fact]
    public async Task ASceneIdentifiedAfterTheRunPassedItsFileIsLinkedOnceByTheRunItsUpdateStarts()
    {
        var clock = new WaitingClock();
        await using var host = await LinkingHost(clock);
        var (fresh, _) = await PassedUnidentifiedAsync(host);

        await host.AddSceneIdentityAsync(fresh, MonitorHost.StoredEndpoint, SceneAfter);
        await UpdatedAsync(host, fresh);

        Assert.Equal(2, host.Jobs.Enqueued.Count);
        clock.OnWait = () => UpdatedAsync(host, fresh);
        var line = await RerunAsync(host);
        Assert.Null(clock.OnWait);
        Assert.Equal(2, host.Jobs.Enqueued.Count);
        Assert.Equal("1 folder created, 1 file linked, 1 imported by Whisparr.", line);

        await UpdatedAsync(host, fresh);

        Assert.Equal(2, host.Jobs.Enqueued.Count);
        Assert.Equal([SceneAfter], host.Client.SceneStatuses);
    }

    [Fact]
    public async Task AnIdentifiedSceneWhoseAnswerCouldNotBeReadIsLinkedByTheRunAfterIt()
    {
        await using var host = await LinkingHost();
        var (fresh, other) = await TwoPassedUnidentifiedAsync(host);
        host.Client.Answering(
            nameof(IWhisparrClient.ReadSceneByRemoteIdAsync),
            RecordingWhisparrClient.Json(200, HeldWithNoFile),
            RecordingWhisparrClient.Json(500, "{}"),
            RecordingWhisparrClient.Json(200, HeldWithNoFile));
        await host.AddSceneIdentityAsync(fresh, MonitorHost.StoredEndpoint, SceneAfter);
        await host.AddSceneIdentityAsync(other, MonitorHost.StoredEndpoint, SceneBefore);
        await UpdatedAsync(host, other);

        Assert.Equal(
            "1 folder created, 1 file linked, 1 imported by Whisparr, 1 folder refused. Whisparr's "
                + "answer about some scenes could not be read, so the job stopped. The job after the "
                + "next scan tries their files again.",
            await RerunAsync(host));
        var enqueued = host.Jobs.Enqueued.Count;
        await UpdatedAsync(host, other);
        Assert.Equal(enqueued + 1, host.Jobs.Enqueued.Count);

        Assert.Equal(
            "1 folder created, 1 file linked, 1 imported by Whisparr.",
            await RerunAsync(host));
        Assert.Equal([SceneAfter, SceneBefore, SceneBefore], host.Client.SceneStatuses);
    }

    [Fact]
    public async Task TheRunAfterTheThirdScanToFailAtOneIdentifiedSceneStepsPastItAndCountsTheNextSceneFromOne()
    {
        await using var host = await LinkingHost();
        var (fresh, other) = await TwoPassedUnidentifiedAsync(host);
        host.Client.Answering(
            nameof(IWhisparrClient.ReadSceneByRemoteIdAsync),
            RecordingWhisparrClient.Json(500, "{}"),
            RecordingWhisparrClient.Json(500, "{}"),
            RecordingWhisparrClient.Json(500, "{}"),
            RecordingWhisparrClient.Json(500, "{}"),
            RecordingWhisparrClient.Json(200, HeldWithNoFile));
        await host.AddSceneIdentityAsync(fresh, MonitorHost.StoredEndpoint, SceneAfter);
        await host.AddSceneIdentityAsync(other, MonitorHost.StoredEndpoint, SceneBefore);
        await UpdatedAsync(host, fresh);

        await ScanAndRunAsync(host);
        await ScanAndRunAsync(host);
        Assert.Equal([SceneAfter, SceneAfter], host.Client.SceneStatuses);

        Assert.StartsWith("0 imported by Whisparr, 2 folders refused. ", await ScanAndRunAsync(host));
        Assert.Equal([SceneAfter, SceneAfter, SceneAfter, SceneBefore], host.Client.SceneStatuses);

        Assert.Equal(
            "1 folder created, 1 file linked, 1 imported by Whisparr.",
            await RerunAsync(host));
        Assert.Equal(
            [SceneAfter, SceneAfter, SceneAfter, SceneBefore, SceneBefore], host.Client.SceneStatuses);
        var enqueued = host.Jobs.Enqueued.Count;
        await ScanAsync(host);
        Assert.Equal(enqueued, host.Jobs.Enqueued.Count);
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public async Task RunsOnlyUpdatesStartedNeverStepPastASceneHoweverManyFail(bool passedByAnEarlierRun)
    {
        await using var host = await LinkingHost();
        var (fresh, other) = await TwoPassedUnidentifiedAsync(host);
        var unread = RecordingWhisparrClient.Json(500, "{}");
        host.Client.Answering(
            nameof(IWhisparrClient.ReadSceneByRemoteIdAsync),
            unread, unread, unread, unread, RecordingWhisparrClient.Json(200, HeldWithNoFile));
        if (passedByAnEarlierRun)
        {
            await host.AddSceneIdentityAsync(other, MonitorHost.StoredEndpoint, SceneBefore);
        }
        else
        {
            await host.SeedSceneFileAsync(
                await host.SeedSceneUnderIdentifiedStudioAsync(MonitorHost.StoredEndpoint, SceneBefore),
                CoveRoot + "/blacked",
                new DateTime(2026, 3, 3, 0, 0, 0, DateTimeKind.Utc));
        }

        await host.AddSceneIdentityAsync(fresh, MonitorHost.StoredEndpoint, SceneAfter);
        for (var failures = 1; failures <= 4; failures++)
        {
            var enqueued = host.Jobs.Enqueued.Count;
            await UpdatedAsync(host, fresh);
            Assert.Equal(enqueued + 1, host.Jobs.Enqueued.Count);
            await RerunAsync(host);
        }

        Assert.Equal(Enumerable.Repeat(SceneBefore, 4), host.Client.SceneStatuses);

        await ScanAndRunAsync(host);

        Assert.Equal([.. Enumerable.Repeat(SceneBefore, 5), SceneAfter], host.Client.SceneStatuses);
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public async Task ASceneThatTakesAFailingScenesPlaceIsCountedFromOne(bool passedByAnEarlierRun)
    {
        await using var host = await LinkingHost();
        var (fresh, _) = await TwoPassedUnidentifiedAsync(host);
        var unread = RecordingWhisparrClient.Json(500, "{}");
        host.Client.Answering(
            nameof(IWhisparrClient.ReadSceneByRemoteIdAsync),
            unread, unread, unread, RecordingWhisparrClient.Json(200, HeldWithNoFile));
        var failing = fresh;
        if (!passedByAnEarlierRun)
        {
            failing = await host.SeedSceneUnderIdentifiedStudioAsync(null, null);
            await host.SeedSceneFileAsync(
                failing, CoveRoot + "/blacked", new DateTime(2026, 3, 3, 0, 0, 0, DateTimeKind.Utc));
            await host.ShareTheLibraryMountAsync();
        }

        await host.AddSceneIdentityAsync(failing, MonitorHost.StoredEndpoint, SceneBefore);
        await ScanAndRunAsync(host);
        await ScanAndRunAsync(host);
        await host.RemoveSceneIdentitiesAsync(failing);
        await host.AddSceneIdentityAsync(failing, MonitorHost.StoredEndpoint, SceneAfter);

        await ScanAndRunAsync(host);
        Assert.Equal(
            "1 folder created, 1 file linked, 1 imported by Whisparr.",
            await ScanAndRunAsync(host));

        Assert.Equal([SceneBefore, SceneBefore, SceneAfter, SceneAfter], host.Client.SceneStatuses);
    }

    // The second update reaches the enqueue after the first has found no job waiting and before the
    // first one's job is listed. It ends inside the wait only where nothing holds it back.
    [Fact]
    public async Task AnUpdateThatArrivesWhileAnotherEnqueuesTheRunStartsNoSecondRun()
    {
        await using var host = await LinkingHost();
        var (fresh, other) = await TwoPassedUnidentifiedAsync(host);
        await host.AddSceneIdentityAsync(fresh, MonitorHost.StoredEndpoint, SceneAfter);
        await host.AddSceneIdentityAsync(other, MonitorHost.StoredEndpoint, SceneBefore);
        var before = host.Jobs.Enqueued.Count;
        Task? second = null;
        host.Jobs.OnEnqueue = () =>
        {
            second = Task.Run(() => UpdatedAsync(host, other), TestCt);
            SpinWait.SpinUntil(() => second.IsCompleted, TimeSpan.FromSeconds(1));
        };

        await UpdatedAsync(host, fresh);
        await second!;

        Assert.Equal(before + 1, host.Jobs.Enqueued.Count);
    }

    [Theory]
    [InlineData(true, false)]
    [InlineData(false, true)]
    public async Task AnUpdateStartsNoRunForAFileBeforeTheSettingOrWhileTheSettingIsOff(
        bool fileBeforeSetting, bool off)
    {
        await using var host = await LinkingHost();
        var (fresh, old) = await PassedUnidentifiedAsync(host);
        if (off)
        {
            await host.Options.SaveAsync(
                await host.Options.LoadAsync(TestCt) with { LinkAfterScan = null }, TestCt);
        }

        var identified = fileBeforeSetting ? old : fresh;
        await host.AddSceneIdentityAsync(identified, MonitorHost.StoredEndpoint, SceneBefore);
        await UpdatedAsync(host, identified);

        Assert.Single(host.Jobs.Enqueued);
    }

    [Fact]
    public async Task ManyScenesIdentifiedAtOnceStartOneRunAndTheRunAfterALaterScanTakesTheRest()
    {
        await using var host = await LinkingHost();
        var (fresh, _) = await PassedUnidentifiedAsync(host);
        List<int> scenes = [fresh];
        for (var minute = 1; minute <= 10; minute++)
        {
            var scene = await host.SeedSceneUnderIdentifiedStudioAsync(null, null);
            await host.SeedSceneFileAsync(
                scene, CoveRoot + "/vixen", new DateTime(2026, 3, 1, 0, minute, 0, DateTimeKind.Utc));
            scenes.Add(scene);
        }

        await ScanAsync(host);
        await RerunAsync(host);
        Assert.Equal(2, host.Jobs.Enqueued.Count);

        host.Extension.AddedFilesPageSize = 1;
        foreach (var scene in scenes)
        {
            await host.AddSceneIdentityAsync(
                scene,
                MonitorHost.StoredEndpoint,
                $"00000000-0000-4000-8000-0000000000{scenes.IndexOf(scene):x2}");
        }

        foreach (var scene in scenes)
        {
            await UpdatedAsync(host, scene);
        }

        Assert.Equal(3, host.Jobs.Enqueued.Count);
        Assert.EndsWith(
            " Cove added more files than one job takes. The job after each later scan takes the "
                + "next ones.",
            await RerunAsync(host));
        Assert.Equal(10, host.Client.SceneStatuses.Count);

        await ScanAsync(host);
        Assert.Equal(4, host.Jobs.Enqueued.Count);
        await RerunAsync(host);
        Assert.Equal(11, host.Client.SceneStatuses.Distinct().Count());
        Assert.Equal(11, host.Client.SceneStatuses.Count);
    }

    // The scan's own file is identified before its run, so that run has a row to wait at and both of
    // its passes reach that scene.
    [Fact]
    public async Task ASceneIdentifiedWhileARunGoesIsLinkedByTheRunItsUpdateStarts()
    {
        var clock = new WaitingClock();
        await using var host = await LinkingHost(clock);
        var (fresh, _) = await PassedUnidentifiedAsync(host);
        await host.SeedSceneFileAsync(
            await host.SeedSceneUnderIdentifiedStudioAsync(MonitorHost.StoredEndpoint, SceneBefore),
            CoveRoot + "/blacked",
            new DateTime(2026, 3, 2, 0, 0, 0, DateTimeKind.Utc));
        await ScanAsync(host);
        clock.OnWait = async () =>
        {
            await host.AddSceneIdentityAsync(fresh, MonitorHost.StoredEndpoint, SceneAfter);
            await UpdatedAsync(host, fresh);
        };

        await RerunAsync(host);

        Assert.Equal([SceneBefore], host.Client.SceneStatuses);
        Assert.Equal(3, host.Jobs.Enqueued.Count);
        await RerunAsync(host);
        Assert.Equal([SceneBefore, SceneAfter], host.Client.SceneStatuses);
    }

    [Fact]
    public async Task ARunCancelledBeforeItLinksAnIdentifiedSceneEndsCancelledAndTheNextScanStartsItAgain()
    {
        var clock = new WaitingClock();
        await using var host = await LinkingHost(clock);
        var (fresh, _) = await PassedUnidentifiedAsync(host);
        await host.AddSceneIdentityAsync(fresh, MonitorHost.StoredEndpoint, SceneAfter);
        await UpdatedAsync(host, fresh);
        using var cancelling = CancellationTokenSource.CreateLinkedTokenSource(TestCt);
        clock.OnWait = cancelling.CancelAsync;

        await Assert.ThrowsAnyAsync<OperationCanceledException>(
            () => host.Jobs.RunLastAsync(new RecordingJobProgress(), cancelling.Token));

        await ScanAsync(host);
        Assert.Equal(3, host.Jobs.Enqueued.Count);
        await RerunAsync(host);
        Assert.Equal([SceneAfter], host.Client.SceneStatuses);
    }

    [Fact]
    public async Task AnIdentifierSavedAfterOneWithAHigherRowNumberIsStillLinked()
    {
        var clock = new WaitingClock();
        await using var host = await LinkingHost(clock);
        var (fresh, _) = await PassedUnidentifiedAsync(host);
        var other = await host.SeedSceneUnderIdentifiedStudioAsync(null, null);
        await host.SeedSceneFileAsync(
            other, CoveRoot + "/blacked", new DateTime(2026, 2, 15, 0, 0, 0, DateTimeKind.Utc));
        await host.AddSceneIdentityAsync(other, MonitorHost.StoredEndpoint, SceneBefore, row: 900);
        await UpdatedAsync(host, other);
        clock.OnWait = async () =>
        {
            await host.AddSceneIdentityAsync(fresh, MonitorHost.StoredEndpoint, SceneAfter, row: 899);
            await UpdatedAsync(host, fresh);
        };

        await RerunAsync(host);

        Assert.Equal([SceneAfter, SceneBefore], host.Client.SceneStatuses);
    }

    [Theory]
    [InlineData(
        10,
        "Some files were not linked. Their videos have no ID from the metadata source "
            + "Whisparr uses.")]
    [InlineData(
        11,
        "Some files were not linked. Their videos have no ID from the metadata source "
            + "Whisparr uses. Cove added more files than one job takes. The job after each "
            + "later scan takes the next ones.")]
    public async Task ARunStopsAtItsPageLimitAndTheMarkStaysAtTheLastPageItRead(
        int files, string expected)
    {
        await using var host = await LinkingHost();
        host.Extension.AddedFilesPageSize = 1;
        for (var minute = 1; minute <= files; minute++)
        {
            var scene = await host.SeedSceneUnderIdentifiedStudioAsync(null, null);
            await host.SeedSceneFileAsync(
                scene,
                CoveRoot + "/vixen",
                new DateTime(2026, 3, 1, 0, minute, 0, DateTimeKind.Utc));
        }

        await MarkAsync(host, Mark);

        var line = await RunAsync(host);

        Assert.Equal(expected, line);
        Assert.Equal(
            new DateTimeOffset(2026, 3, 1, 0, 10, 0, TimeSpan.Zero),
            (await host.Options.LoadAsync(TestCt)).LinkAfterScan!.AddedAtUtc);
    }

    private static async Task SeedAddedFileAndScanAsync(MonitorHost host)
    {
        var scene = await host.SeedSceneUnderIdentifiedStudioAsync(
            MonitorHost.StoredEndpoint, SceneAfter);
        await host.SeedSceneFileAsync(
            scene, CoveRoot + "/vixen", new DateTime(2026, 3, 1, 0, 0, 0, DateTimeKind.Utc));
        await MarkAsync(host, Mark);
        await host.ShareTheLibraryMountAsync();
        await ScanAsync(host);
    }

    private static async Task MarkAsync(MonitorHost host, DateTimeOffset mark)
        => await host.Options.SaveAsync(
            await host.Options.LoadAsync(TestCt) with { LinkAfterScan = new() { AddedAtUtc = mark } },
            TestCt);

    private static async Task<(DateTimeOffset AddedAtUtc, int FileId, int FailedRuns)> StoredPositionAsync(
        MonitorHost host)
    {
        var mark = (await host.Options.LoadAsync(TestCt)).LinkAfterScan!;
        return (mark.AddedAtUtc, mark.FileId, mark.FailedRuns);
    }

    // Two files Cove added under a library path Whisparr answers about as given, then one under the
    // library path it answers about in full.
    private static async Task<MonitorHost> HostWithAnArchiveAsync(WhisparrResponse aboutTheArchive)
    {
        var host = await LinkingHost(roots: [Archive, CoveRoot]);
        var day = 0;
        foreach (var (remoteId, folder) in new[]
        {
            (ArchivedScenes[0], Archive), (ArchivedScenes[1], Archive), (SceneAfter, CoveRoot + "/vixen"),
        })
        {
            var scene = await host.SeedSceneUnderIdentifiedStudioAsync(
                MonitorHost.StoredEndpoint, remoteId);
            await host.SeedSceneFileAsync(
                scene, folder, new DateTime(2026, 3, ++day, 0, 0, 0, DateTimeKind.Utc));
        }

        await MarkAsync(host, Mark);
        host.Client.Answering(
            nameof(IWhisparrClient.ReadInstanceFolderAsync),
            aboutTheArchive,
            RecordingWhisparrClient.Json(200, await host.SharedMountListingAsync()));
        return host;
    }

    // Two scenes with no identifier: one whose file Cove added before the setting was turned on,
    // and one whose file a run then passed.
    private static async Task<(int Fresh, int Old)> PassedUnidentifiedAsync(MonitorHost host)
    {
        var old = await host.SeedSceneUnderIdentifiedStudioAsync(null, null);
        await host.SeedSceneFileAsync(
            old, CoveRoot + "/blacked", new DateTime(2026, 1, 1, 0, 0, 0, DateTimeKind.Utc));
        var fresh = await host.SeedSceneUnderIdentifiedStudioAsync(null, null);
        await host.SeedSceneFileAsync(
            fresh, CoveRoot + "/vixen", new DateTime(2026, 3, 1, 0, 0, 0, DateTimeKind.Utc));
        await MarkAsync(host, Mark);

        Assert.Equal(
            "Some files were not linked. Their videos have no ID from the metadata source "
                + "Whisparr uses.",
            await RunAsync(host));
        await host.Extension.InitializeAsync(host.Services, TestCt);
        return (fresh, old);
    }

    // Two scenes with no identifier whose files a run passed.
    private static async Task<(int First, int Second)> TwoPassedUnidentifiedAsync(MonitorHost host)
    {
        var (fresh, _) = await PassedUnidentifiedAsync(host);
        var other = await host.SeedSceneUnderIdentifiedStudioAsync(null, null);
        await host.SeedSceneFileAsync(
            other, CoveRoot + "/blacked", new DateTime(2026, 3, 2, 0, 0, 0, DateTimeKind.Utc));
        await ScanAsync(host);
        await RerunAsync(host);
        return (fresh, other);
    }

    // What the host dispatches after the identify job or the Tagger saves a video.
    private static Task UpdatedAsync(MonitorHost host, int videoId)
        => host.Extension.OnEventAsync(new ExtensionEvent("video.updated", "video", videoId), TestCt);

    private static Task ScanAsync(MonitorHost host)
        => host.Extension.ScanAsync(
            new ScanContext([], new NoProgress(), host.Services), TestCt);

    private static async Task<string> RunAsync(MonitorHost host)
    {
        await host.ShareTheLibraryMountAsync();
        await ScanAsync(host);
        Assert.Single(host.Jobs.Enqueued);

        return await RerunAsync(host);
    }

    private static async Task<string> ScanAndRunAsync(MonitorHost host)
    {
        await ScanAsync(host);
        return await RerunAsync(host);
    }

    // The last job enqueued, run again where it already ran.
    private static async Task<string> RerunAsync(MonitorHost host)
    {
        var progress = new RecordingJobProgress();
        await host.Jobs.RunLastAsync(progress, TestCt);
        Assert.Empty(host.Client.UnexpectedCalls);

        return progress.Summaries[^1];
    }

    private static async Task<MonitorHost> LinkingHost(
        TimeProvider? clock = null, string[]? roots = null)
    {
        var host = await MonitorHost.CreateAsync(
            libraryConfig: new CoveConfiguration
            {
                CovePaths = [.. (roots ?? [CoveRoot]).Select(root => new CovePath { Path = root })],
            },
            clock: clock ?? new WaitingClock());
        host.Client
            .AnsweringThatScenesAreHeldElsewhere()
            .Answering(
                nameof(IWhisparrClient.ReadSceneByRemoteIdAsync),
                RecordingWhisparrClient.Json(200, HeldWithNoFile));
        return host;
    }

    // Ends every wait at once, after what a case says happens during it.
    private sealed class WaitingClock : TimeProvider
    {
        public Func<Task>? OnWait { get; set; }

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

    // The hook reports no progress of its own, so nothing reads what it was handed.
    private sealed class NoProgress : Cove.Plugins.IJobProgress
    {
        public void Report(double percent, string? message = null)
        {
        }
    }
}
