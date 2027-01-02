using System.Net;
using Cove.Core.Auth;
using Cove.Core.Entities;
using Cove.Core.Interfaces;
using WhisparrSync.Api;
using WhisparrSync.Contracts;
using WhisparrSync.Jobs;
using WhisparrSync.Scene;
using WhisparrSync.Tests.TestSupport;

namespace WhisparrSync.Tests.Scene;

// Scene 1 is the owned scene and scene 2 the other one.
public sealed class SceneBatchJobTests
{
    private const string ThirdScene = "33333333-3333-4333-8333-333333333333";

    private const string FourthScene = "33333333-3333-4333-8333-333333333334";

    [Fact]
    public async Task EachSelectedSceneIsActedOnOnceInTheOrderItWasSelected()
    {
        await using var host = await StartAsync(held: true);

        var ran = await RunAsync(host, "unmonitor", [2, 1, 2]);

        Assert.Equal(["2", "1"], ran.Units.Select(unit => unit.UnitId));
        Assert.Equal(
            [Unmonitors(host, ExampleLibrary.OtherScene), Unmonitors(host, ExampleLibrary.OwnedScene)], Sent(host));
        Assert.Equal("2 scenes unmonitored.", Assert.Single(ran.Summaries));
        Assert.Equal([2], ran.DeclaredUnitCounts);
    }

    // What was sent before the stop stands, and the job is cancelled rather than failed.
    [Fact]
    public async Task AJobStoppedPartWayIsCancelledAndSaysWhatItDid()
    {
        await using var host = await StartAsync(held: true);
        var third = await HoldsAsync(host, ThirdScene);
        using var stopping = new CancellationTokenSource();
        host.Whisparr.Arriving = sent =>
        {
            if (sent.ToString() == Unmonitors(host, ExampleLibrary.OtherScene))
            {
                stopping.Cancel();
            }

            return Task.CompletedTask;
        };

        var ran = await RunAsync(host, "unmonitor", [1, 2, third], stopping);

        Assert.Equal(JobStatus.Cancelled, Assert.Single(host.Jobs.GetAllJobs()).Status);
        Assert.Equal("1 scene unmonitored, then cancelled.", Assert.Single(ran.Summaries));
        Assert.DoesNotContain(Unmonitors(host, ThirdScene), Sent(host));
    }

    // A scene Cove did not send is skipped. Where Whisparr did not say what it did, it can have added
    // the scene all the same.
    [Theory]
    [InlineData(400, "[]", RefusalKind.InstanceRefused, "refused")]
    [InlineData(400, null, RefusalKind.AnswerTooLargeToRead, "not confirmed")]
    [InlineData(0, "", RefusalKind.DidNotReachWhisparr, "not confirmed")]
    public async Task EachSceneIsCountedOnceForWhatCameOfIt(
        int status, string? body, RefusalKind refusal, string counted)
    {
        await using var host = await StartAsync(held: false);
        host.Whisparr.Holds(host.Whisparr.Knows(ExampleLibrary.OtherScene));
        host.Whisparr.Excludes(ThirdScene);
        var excluded = await host.Library.SceneAsync(ThirdScene);
        var failing = await host.Library.SceneAsync(FourthScene);
        host.Whisparr.Answering = sent =>
        {
            if (!sent.Is(HttpMethod.Post, "movie") || sent.Json!["foreignId"]!.GetValue<string>() != FourthScene)
            {
                return null;
            }

            return (status, body) switch
            {
                (0, _) => WhisparrDouble.Lost(),
                (_, null) => WhisparrDouble.TooLong((HttpStatusCode)status),
                _ => WhisparrDouble.Json((HttpStatusCode)status, body),
            };
        };

        var ran = await RunAsync(host, "sync", [1, 2, excluded, failing]);

        Assert.Equal(
            $"1 scene added, 1 file linked, 1 skipped (excluded), 1 {counted} by Whisparr."
                + (refusal is RefusalKind.InstanceRefused
                    ? " The reason is in Whisparr's System → Log Files."
                    : string.Empty),
            Assert.Single(ran.Summaries));
        Assert.Equal(JobStatus.Completed, Assert.Single(host.Jobs.GetAllJobs()).Status);
        Assert.Equal(
            [
                WhisparrSyncHost.Unit(1, JobUnitOutcome.Succeeded),
                WhisparrSyncHost.Unit(2, JobUnitOutcome.Succeeded),
                WhisparrSyncHost.Unit(excluded, JobUnitOutcome.Skipped, RefusalKind.SceneIsExcluded),
                WhisparrSyncHost.Unit(failing, JobUnitOutcome.Failed, refusal),
                new ReportedUnit("linking", JobUnitOutcome.Failed, Disposed: true),
            ],
            ran.Units);
    }

    [Fact]
    public async Task SkippedScenesAreCountedByTheirReasonAndTheMostCommonOneIsFirst()
    {
        await using var host = await StartAsync(held: true);
        host.Whisparr.Scenes[0]["monitored"] = false;
        host.Whisparr.Excludes(ExampleLibrary.OtherScene);
        var notHeld = await host.Library.SceneAsync(ThirdScene);
        var notHeldEither = await host.Library.SceneAsync(FourthScene);
        var unnamed = await host.Library.SceneAsync();

        var ran = await RunAsync(host, "monitor", [1, 2, notHeld, notHeldEither, unnamed]);

        Assert.Equal(
            "1 scene monitored, 4 skipped (2 not in Whisparr, 1 excluded, 1 with no StashDB ID).",
            Assert.Single(ran.Summaries));
    }

    [Fact]
    public async Task ASelectionSkippedForOneReasonNamesItOnce()
    {
        await using var host = await StartAsync(held: false);

        var ran = await RunAsync(host, "monitor", [1, 2]);

        Assert.Equal("Nothing was monitored. 2 scenes skipped (not in Whisparr).", Assert.Single(ran.Summaries));
    }

    // The list can hold many thousands of entries, and each read takes it whole.
    [Theory]
    [InlineData("sync", false, true)]
    [InlineData("monitor", true, false)]
    [InlineData("search", true, true)]
    public async Task TheExclusionListIsReadOnceForTheWholeSelection(string verb, bool held, bool monitored)
    {
        await using var host = await StartAsync(held, monitored);

        var ran = await RunAsync(host, verb, [1, 2]);

        Assert.Equal(["1", "2"], ran.Units.Select(unit => unit.UnitId).Take(2));
        Assert.Single(host.Whisparr.Requests, sent => sent.Is(HttpMethod.Get, "exclusions"));
    }

    // Whisparr would take each of the three for an excluded scene.
    [Theory]
    [InlineData("sync", false, true)]
    [InlineData("monitor", true, false)]
    [InlineData("search", true, true)]
    public async Task AnExcludedSceneIsSentNothing(string verb, bool held, bool monitored)
    {
        await using var host = await StartAsync(held, monitored);
        host.Whisparr.Excludes(ExampleLibrary.OwnedScene);

        var ran = await RunAsync(host, verb, [1]);

        Assert.Empty(host.Whisparr.Writes);
        Assert.Equal(WhisparrSyncHost.Unit(1, JobUnitOutcome.Skipped, RefusalKind.SceneIsExcluded), ran.Units[0]);
    }

    [Theory]
    [InlineData("monitor", true, "Nothing was monitored. 1 scene already monitored.")]
    [InlineData("unmonitor", false, "Nothing was unmonitored. 1 scene already unmonitored.")]
    public async Task ASceneAlreadyInTheStateAskedForIsSentNothingAndCountedApart(
        string verb, bool monitored, string summary)
    {
        await using var host = await StartAsync(held: true, monitored);

        var ran = await RunAsync(host, verb, [1]);

        Assert.Empty(host.Whisparr.Writes);
        Assert.Equal(summary, Assert.Single(ran.Summaries));
        Assert.Equal(JobUnitOutcome.Succeeded, Assert.Single(ran.Units).Outcome);
    }

    [Theory]
    [InlineData(
        true, new[] { 1, 2 },
        "Nothing was monitored. Whisparr refused all 2 scenes. The reason is in Whisparr's System → Log Files.")]
    [InlineData(false, new[] { 1 }, "0 scenes monitored, 1 not confirmed by Whisparr.")]
    public async Task AJobWhoseEverySceneFailedIsAFailedJob(bool answered, int[] scenes, string line)
    {
        await using var host = await StartAsync(held: true, monitored: false);
        host.Whisparr.Answering = sent => (sent.Method == HttpMethod.Patch, answered) switch
        {
            (false, _) => null,
            (_, true) => WhisparrDouble.Json(HttpStatusCode.BadRequest, "{}"),
            _ => WhisparrDouble.Lost(),
        };

        var ran = await RunAsync(host, "monitor", scenes);

        var job = Assert.Single(host.Jobs.GetAllJobs());
        Assert.Equal((JobStatus.Failed, line), (job.Status, job.Error));
        Assert.Equal(job.Error, Assert.Single(ran.Summaries));
    }

    // Unlike the search on the scene's own tab, a selection searches only what Whisparr monitors.
    [Fact]
    public async Task ASearchOfASelectionLeavesOutTheScenesWhisparrDoesNotMonitor()
    {
        await using var host = await StartAsync(held: true);
        host.Whisparr.Scenes[1]["monitored"] = false;
        var notHeld = await host.Library.SceneAsync(ThirdScene);

        var ran = await RunAsync(host, "search", [1, 2, notHeld]);

        var search = Assert.Single(host.Whisparr.Writes);
        Assert.Equal(
            [host.Whisparr.Scenes[0]["id"]!.GetValue<int>()],
            search.Json!["movieIds"]!.AsArray().Select(id => id!.GetValue<int>()));
        Assert.Equal(
            "Whisparr is searching for 1 scene. 2 skipped (1 not monitored, 1 not in Whisparr).",
            Assert.Single(ran.Summaries));
        Assert.Equal(
            [
                WhisparrSyncHost.Unit(1, JobUnitOutcome.Succeeded),
                WhisparrSyncHost.Unit(2, JobUnitOutcome.Skipped, RefusalKind.WhisparrIsNotMonitoringThisScene),
                WhisparrSyncHost.Unit(notHeld, JobUnitOutcome.Skipped, RefusalKind.WhisparrHasNoEntryForScene),
            ],
            ran.Units);
    }

    // Whisparr can have the command from the moment it is sent, and it searches whatever becomes of the job.
    [Theory]
    [InlineData(1, "The job was cancelled. Whisparr can still start the search.")]
    [InlineData(
        2, "Whisparr is searching for 1 scene. The job was cancelled. Whisparr can still start 1 more search.")]
    public async Task ASearchCancelledOnceItIsSentSaysThatWhisparrCanStillStartIt(int stopsAt, string line)
    {
        await using var host = await StartAsync(held: true);
        using var stopping = new CancellationTokenSource();
        host.Whisparr.Arriving = _ => host.Whisparr.Writes.Count(sent => sent.ToString() == "POST command") == stopsAt
            ? stopping.CancelAsync()
            : Task.CompletedTask;

        var ran = await RunAsync(host, "search", [1, 2], stopping);

        Assert.Equal(stopsAt, host.Whisparr.Writes.Count);
        Assert.Equal(line, Assert.Single(ran.Summaries));
        Assert.Equal(JobStatus.Cancelled, Assert.Single(host.Jobs.GetAllJobs()).Status);
    }

    [Fact]
    public async Task ExcludingUnmonitorsWhatIsMonitoredAndExcludesWhatIsNotListedYet()
    {
        await using var host = await StartAsync(held: true);
        var done = await HoldsAsync(host, ThirdScene, monitored: false);
        host.Whisparr.Excludes(ExampleLibrary.OwnedScene);
        host.Whisparr.Excludes(ThirdScene);

        var ran = await RunAsync(host, "exclude", [1, 2, done]);

        Assert.Equal(
            [
                Unmonitors(host, ExampleLibrary.OwnedScene),
                Unmonitors(host, ExampleLibrary.OtherScene),
                "POST exclusions",
            ],
            Sent(host));
        var excluded = host.Whisparr.Writes[^1].Json!;
        Assert.Equal(
            (ExampleLibrary.OtherScene, "Scene 4"),
            (excluded["foreignId"]!.GetValue<string>(), excluded["movieTitle"]!.GetValue<string>()));
        Assert.Equal("2 scenes excluded, 1 already excluded.", Assert.Single(ran.Summaries));
        Assert.Equal(
            WhisparrSyncHost.Unit(done, JobUnitOutcome.Succeeded, RefusalKind.SceneIsAlreadyExcluded), ran.Units[^1]);
    }

    // Whisparr excludes a scene itself for its release date, and Sync my scenes adds such a scene.
    // Once the user excludes it, Sync my scenes leaves it out.
    [Fact]
    public async Task ASyncLeavesOutASceneAPersonExcludedAfterWhisparrDid()
    {
        await using var host = await StartAsync(held: false);
        host.Whisparr.HoldsStudio(ExampleLibrary.Studio)["afterDate"] = "2021-01-01";
        host.Whisparr.Excludes(ExampleLibrary.OwnedScene, "studioAfterDate");

        var excluding = await RunAsync(host, "exclude", [1]);
        await host.PostAsync<SyncScenesEnqueued>("entity/studio/1/sync-scenes");
        var adding = await host.RunJobsAsync();

        Assert.Equal("1 scene excluded.", Assert.Single(excluding.Summaries));
        Assert.DoesNotContain(host.Whisparr.Writes, sent => sent.Is(HttpMethod.Post, "movie"));
        Assert.Equal("Nothing was added. 1 scene skipped (excluded).", adding.Summaries[^1]);
    }

    [Fact]
    public async Task RemovingExclusionsRemovesTheEntriesThereAreAndCountsTheOthersApart()
    {
        await using var host = await StartAsync(held: false);
        var entry = host.Whisparr.Excludes(ExampleLibrary.OwnedScene)["id"];

        var ran = await RunAsync(host, "removeExclusion", [1, 2]);

        Assert.Equal([$"DELETE exclusions/{entry}"], Sent(host));
        Assert.Equal(
            "1 scene removed from the exclusion list, 1 was not excluded.", Assert.Single(ran.Summaries));
        Assert.Equal(
            WhisparrSyncHost.Unit(2, JobUnitOutcome.Succeeded, RefusalKind.SceneIsNotExcluded), ran.Units[^1]);
    }

    // A scene that was excluded in Whisparr itself can still be monitored there.
    [Fact]
    public async Task RemovingTheExclusionOfAMonitoredSceneSaysThatWhisparrCanDownloadIt()
    {
        await using var host = await StartAsync(held: true);
        var unmonitored = await HoldsAsync(host, ThirdScene, monitored: false);
        var notExcluded = await HoldsAsync(host, FourthScene);
        host.Whisparr.Excludes(ExampleLibrary.OwnedScene);
        host.Whisparr.Excludes(ThirdScene);

        var ran = await RunAsync(host, "removeExclusion", [1, unmonitored, notExcluded]);

        Assert.Empty(host.Whisparr.Exclusions);
        Assert.Equal(
            "2 scenes removed from the exclusion list, 1 was not excluded. Whisparr still monitors 1 scene "
                + "and can download it.",
            Assert.Single(ran.Summaries));
        Assert.All(ran.Units, unit => Assert.Equal(JobUnitOutcome.Succeeded, unit.Outcome));
    }

    // The line could not say which of them Whisparr can download.
    [Fact]
    public async Task NoExclusionIsRemovedWhereWhisparrsScenesWereNotRead()
    {
        await using var host = await StartAsync(held: true);
        host.Whisparr.Excludes(ExampleLibrary.OwnedScene);
        host.Whisparr.Answering = sent => sent.Is(HttpMethod.Post, "movie/list") ? WhisparrDouble.Error() : null;

        var ran = await RunAsync(host, "removeExclusion", [1]);

        Assert.Single(host.Whisparr.Exclusions);
        Assert.Equal(
            "0 scenes removed from the exclusion list, 1 not confirmed by Whisparr.", Assert.Single(ran.Summaries));
    }

    // The job reads the library as System, so what the user who started it may see is decided
    // apart.
    [Fact]
    public async Task ASceneHiddenFromThePersonWhoStartedTheJobIsSentNothingAndTheOtherIsAdded()
    {
        await using var host = await StartAsync(held: false);
        host.Caller = WhisparrSyncHost.CallerHolding(RoutePermissions.UseKey, Permissions.VideosRead);
        host.Authorization.Denied.Add((EntityKinds.Video, 2));

        var ran = await RunAsync(host, "sync", [1, 2]);

        Assert.Equal(
            ExampleLibrary.OwnedScene, Assert.Single(host.Whisparr.Scenes)["foreignId"]!.GetValue<string>());
        Assert.Equal(
            "1 scene added, 1 file linked, 1 skipped (no access for your Cove account).",
            Assert.Single(ran.Summaries));
        Assert.Equal(
            WhisparrSyncHost.Unit(2, JobUnitOutcome.Skipped, RefusalKind.CallerMayNotReachThisEntity), ran.Units[1]);
        Assert.Equal("Adding scenes, 0 of 1.", ran.Reports[0].SubTask);
        Assert.Equal(
            [(Permissions.VideosRead, EntityKinds.Video, 1), (Permissions.VideosRead, EntityKinds.Video, 2)],
            host.Authorization.Asked);
    }

    [Fact]
    public async Task ThePersonWhoStartedTheJobIsAskedAboutAndNotTheOneTheJobRunsAs()
    {
        await using var host = await StartAsync(held: false);
        host.Caller = WhisparrSyncHost.CallerHolding(RoutePermissions.UseKey);

        var ran = await RunAsync(host, "sync", [1]);

        Assert.Empty(host.Whisparr.Writes);
        Assert.Equal(
            WhisparrSyncHost.Unit(1, JobUnitOutcome.Skipped, RefusalKind.CallerMayNotReachThisEntity), ran.Units[0]);
    }

    // Linking checks the setup again, and a check for each scene would read all of it a thousand times.
    [Fact]
    public async Task TheFilesOfEverySelectedSceneAreLinkedInOnePassAfterTheAdds()
    {
        await using var host = await StartAsync(held: false);
        host.Whisparr.Holds(host.Whisparr.Knows(ExampleLibrary.OtherScene), monitored: false);
        await host.AddFileAsync(host.LibraryFolder + "/other/scene.mp4", videoId: 2);

        var ran = await RunAsync(host, "sync", [1, 2]);

        Assert.Equal("1 scene added, 2 files linked.", Assert.Single(ran.Summaries));
        Assert.Equal([3], ran.DeclaredUnitCounts);
        Assert.Equal(2, host.Whisparr.SceneFiles.Count);
        Assert.Equal(2, host.Whisparr.Requests.Count(sent => sent.Is(HttpMethod.Get, "notification")));
        Assert.Equal("Linking files, 2 of 2 scenes.", ran.Reports[^1].SubTask);
    }

    [Theory]
    [InlineData("the second scene", 0, "1 scene added, then cancelled.")]
    [InlineData("the second file", 1, "2 scenes added, 1 file linked, then cancelled.")]
    public async Task ACancelledSyncSaysWhatItAddedAndLinked(string during, int files, string line)
    {
        await using var host = await StartAsync(held: false);
        host.Whisparr.Knows(ExampleLibrary.OtherScene);
        await host.AddFileAsync(host.LibraryFolder + "/other/scene.mp4", videoId: 2);
        using var stopping = new CancellationTokenSource();
        host.Whisparr.Arriving = sent =>
        {
            var isNext = during == "the second scene"
                ? host.Whisparr.Scenes.Count == 1
                : host.Whisparr.SceneFiles.Count == 1;
            return sent.Is(HttpMethod.Get, "movie") && isNext ? stopping.CancelAsync() : Task.CompletedTask;
        };

        var ran = await RunAsync(host, "sync", [1, 2], stopping);

        Assert.Equal(line, Assert.Single(ran.Summaries));
        Assert.Equal(files, host.Whisparr.SceneFiles.Count);
        Assert.Equal(JobStatus.Cancelled, Assert.Single(host.Jobs.GetAllJobs()).Status);
    }

    [Fact]
    public async Task ASetupThatIsUndoneAfterTheAddsLeavesTheFilesAloneAndSaysSo()
    {
        await using var host = await StartAsync(held: false);
        host.Whisparr.AnsweringAfter = sent =>
        {
            if (sent.Is(HttpMethod.Post, "movie"))
            {
                host.Whisparr.Notifications.Clear();
            }

            return null;
        };

        var ran = await RunAsync(host, "sync", [1]);

        Assert.Equal(
            "1 scene added.\nNo files were linked. Whisparr Sync setup is not finished. Fix the Import webhook "
                + "check in Settings → Extensions → Whisparr Sync.",
            Assert.Single(ran.Summaries));
        Assert.Equal(JobUnitOutcome.Failed, ran.Units[^1].Outcome);
        Assert.Empty(host.Whisparr.SceneFiles);
    }

    // An exclusion list that was not read names no entry, so the scenes after it would be asked about
    // in vain.
    [Fact]
    public async Task AJobStopsWhereTheExclusionListIsNotRead()
    {
        await using var host = await StartAsync(held: true);
        var scenes = await FiveScenesAsync(host);
        host.Whisparr.Answering = sent => sent.Is(HttpMethod.Get, "exclusions") ? WhisparrDouble.Error() : null;

        var ran = await RunAsync(host, "removeExclusion", scenes);

        Assert.Equal(
            "0 scenes removed from the exclusion list, 3 not confirmed by Whisparr, then Whisparr stopped "
                + "answering. Check that Whisparr is running.",
            Assert.Single(ran.Summaries));
        Assert.Equal(3, ran.Units.Count(unit => unit.Outcome == JobUnitOutcome.Failed));
    }

    [Theory]
    [InlineData("POST", "movie/list")]
    [InlineData("GET", "exclusions")]
    public async Task AnExcludeStopsWhereOneOfItsReadsIsLost(string method, string path)
    {
        await using var host = await StartAsync(held: true);
        var scenes = await FiveScenesAsync(host);
        host.Whisparr.LosesTheConnectionOn(new HttpMethod(method), path);

        var ran = await RunAsync(host, "exclude", scenes);

        Assert.Equal(
            "0 scenes excluded, 3 not confirmed by Whisparr, then Whisparr stopped answering. Check that "
                + "Whisparr is running.",
            Assert.Single(ran.Summaries));
    }

    [Fact]
    public async Task AJobStopsAskingAWhisparrThatStoppedAnsweringAndSaysSo()
    {
        await using var host = await StartAsync(held: true);
        var scenes = await FiveScenesAsync(host);
        host.Whisparr.LosesTheConnectionOn(HttpMethod.Get, "movie");

        var ran = await RunAsync(host, "unmonitor", scenes);

        Assert.Equal(
            3,
            host.Whisparr.Requests.Where(sent => sent.Is(HttpMethod.Get, "movie"))
                .Select(sent => sent.Query("foreignId")).Distinct().Count());
        Assert.Equal(
            "0 scenes unmonitored, 3 not confirmed by Whisparr, then Whisparr stopped answering. Check that "
                + "Whisparr is running.",
            Assert.Single(ran.Summaries));
        var job = Assert.Single(host.Jobs.GetAllJobs());
        Assert.Equal(
            (JobStatus.Failed,
                "Whisparr stopped answering. Check that Whisparr is running, then run this again."),
            (job.Status, job.Error));
    }

    [Theory]
    [InlineData(
        SceneBatchVerb.Monitor,
        "2 scenes monitored, 1 already monitored, 3 skipped, 1 refused by Whisparr, 3 not confirmed by Whisparr.")]
    [InlineData(
        SceneBatchVerb.Unmonitor,
        "2 scenes unmonitored, 1 already unmonitored, 3 skipped, 1 refused by Whisparr, 3 not confirmed by Whisparr.")]
    [InlineData(
        SceneBatchVerb.SearchBetterFiles,
        "Whisparr is searching for 2 scenes. 1 already at the wanted quality, 3 skipped, 1 refused by Whisparr, "
            + "3 not confirmed by Whisparr.")]
    [InlineData(
        SceneBatchVerb.Exclude,
        "2 scenes excluded, 1 already excluded, 3 skipped, 1 refused by Whisparr, 3 not confirmed by Whisparr.")]
    [InlineData(
        SceneBatchVerb.RemoveExclusion,
        "2 scenes removed from the exclusion list, 1 was not excluded, 3 skipped, 1 refused by Whisparr, "
            + "3 not confirmed by Whisparr.")]
    public void TheLineNamesTheVerbItCarriedOut(SceneBatchVerb verb, string expected)
        => Assert.Equal(
            expected + " The reason is in Whisparr's System → Log Files.",
            SceneBatchJob.SummaryOf(
                new SceneBatchRun(new SelectionCounts(RunEnding.Reached, 3, 3, 4), AlreadyInThatState: 1, Refused: 1),
                verb));

    [Fact]
    public void TheReasonOfARefusalStandsDirectlyAfterTheFigures()
        => Assert.Equal(
            "1 scene removed from the exclusion list, 2 were not excluded, 1 refused by Whisparr. The reason is in "
                + "Whisparr's System → Log Files. Whisparr still monitors 1 scene and can download it.",
            SceneBatchJob.SummaryOf(
                new SceneBatchRun(new SelectionCounts(RunEnding.Reached, 3, 0, 1), AlreadyInThatState: 2, Refused: 1)
                {
                    StillMonitored = 1,
                },
                SceneBatchVerb.RemoveExclusion));

    [Theory]
    [InlineData(RunEnding.Reached, 6, 0, 0, 0, "Whisparr is searching for 6 scenes.")]
    [InlineData(
        RunEnding.Reached, 2, 1, 0, 1,
        "Whisparr is searching for 2 scenes. 1 skipped, 1 not confirmed by Whisparr.")]
    [InlineData(
        RunEnding.Cancelled, 2, 0, 0, 0,
        "Whisparr is searching for 2 scenes. The job was cancelled.")]
    [InlineData(
        RunEnding.StoppedAnswering, 2, 0, 3, 0,
        "Whisparr is searching for 2 scenes. 3 refused by Whisparr, then Whisparr stopped answering. Check that "
            + "Whisparr is running.")]
    public void ASearchSaysWhatIsSearchedForAndNeverThatItIsDone(
        object ending, int applied, int skipped, int refused, int unconfirmed, string expected)
        => Assert.Equal(
            expected,
            SceneBatchJob.SummaryOf(
                new SceneBatchRun(
                    new SelectionCounts((RunEnding)ending, applied, skipped, refused + unconfirmed),
                    Refused: refused),
                SceneBatchVerb.Search));

    private static async Task<WhisparrSyncHost> StartAsync(bool held, bool monitored = true)
    {
        var host = await ExampleLibrary.StartAsync(held, monitored);
        await host.Library.SceneAsync(ExampleLibrary.OtherScene);
        return host;
    }

    private static async Task<int[]> FiveScenesAsync(WhisparrSyncHost host)
    {
        var scenes = new List<int> { 1, 2 };
        for (var more = 0; more < 3; more++)
        {
            scenes.Add(await host.Library.SceneAsync($"44444444-4444-4444-8444-44444444444{more}"));
        }

        return [.. scenes];
    }

    private static Task<int> HoldsAsync(WhisparrSyncHost host, string scene, bool monitored = true)
    {
        host.Whisparr.Holds(host.Whisparr.Knows(scene), monitored);
        return host.Library.SceneAsync(scene);
    }

    private static async Task<RecordingJobProgress> RunAsync(
        WhisparrSyncHost host, string verb, int[] scenes, CancellationTokenSource? stopping = null)
    {
        await host.PostAsync<JobEnqueued>("scenes/batch", new { entityType = "video", verb, coveIds = scenes });
        host.Whisparr.Forget();
        return await host.RunJobsAsync(stopping);
    }

    private static string Unmonitors(WhisparrSyncHost host, string scene)
        => $"PATCH movie/{host.Whisparr.SceneRow(scene)["id"]}";

    private static IEnumerable<string> Sent(WhisparrSyncHost host)
        => host.Whisparr.Writes.Select(sent => sent.ToString());
}
