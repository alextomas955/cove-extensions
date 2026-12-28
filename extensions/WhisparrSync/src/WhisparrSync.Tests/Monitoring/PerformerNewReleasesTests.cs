using System.Text.Json.Nodes;
using Cove.Core.Interfaces;
using Microsoft.Extensions.DependencyInjection;
using WhisparrSync.Contracts;
using WhisparrSync.Monitoring;
using WhisparrSync.Tests.TestSupport;

namespace WhisparrSync.Tests.Monitoring;

public sealed class PerformerNewReleasesTests
{
    private const string Second = "22222222-2222-4222-8222-222222222224";

    private const string LaterScene = "33333333-3333-4333-8333-333333333339";

    private static readonly object FutureScenes = new { scope = "futureScenes" };

    private static readonly object AllScenes = new { scope = "allScenes" };

    [Fact]
    public async Task OnlyAScenePublishedAfterwardsIsMonitoredAndNothingIsExcluded()
    {
        await using var host = await StartAsync(held: false);

        var pressed = await host.PressEntityAsync("monitor", FutureScenes, "performer");
        Assert.Equal((false, RefusalKind.None), (pressed.Monitored, pressed.Refusal.Kind));
        Assert.NotNull(pressed.JobId);
        Assert.Empty(host.Whisparr.Writes);

        var progress = await host.RunJobsAsync();

        Assert.Equal("Monitored: new releases.", progress.Summaries[0]);
        var view = await host.ReadEntityAsync("performer");
        Assert.Equal((true, MonitorScope.FutureScenes), (view.Monitored, view.Scope));
        var add = Assert.Single(host.Whisparr.Writes, sent => sent.Is(HttpMethod.Post, "performer")).Json!.AsObject();
        Assert.False(add["whisparrMonitorNewItems"]!.GetValue<bool>());
        Assert.False(add["searchOnAdd"]!.GetValue<bool>());
        Assert.False(add.ContainsKey("afterDate"));

        host.Whisparr.Knows(LaterScene, performerIds: [ExampleLibrary.Performer], date: "2019-01-01");
        host.Whisparr.HoldsCommand("RefreshPerformers", "performerIds", PerformerId(host), "completed");

        Assert.Equal([LaterScene], Monitored(host));
        Assert.Equal(3, host.Whisparr.Scenes.Count);
        Assert.Empty(host.Whisparr.Exclusions);
    }

    // The flag would have Whisparr want the scene it does not list yet, however old. Whisparr ends the
    // read as successful all the same.
    [Theory]
    [InlineData(false, false)]
    [InlineData(true, false)]
    [InlineData(true, true)]
    public async Task ASceneThatWhisparrDoesNotListKeepsWhatThePerformerHad(bool held, bool monitored)
    {
        await using var host = await StartAsync(held, monitored);
        NeverLists(host);

        await PressAndRunAsync(host);

        host.AssertFailed(NotAllListed + (monitored ? StillAllScenes : ""));
        await AssertAllScenesAsync(host, monitored);
        Assert.Equal(monitored, Performer(host)["whisparrMonitorNewItems"]!.GetValue<bool>());
    }

    [Fact]
    public async Task APerformerThatCannotBeSetBackIsSaidToBeUnmonitored()
    {
        await using var host = await StartAsync(held: true);
        NeverLists(host);
        host.Whisparr.Answering = sent => SetsMonitored(sent) ? WhisparrDouble.Error() : null;

        await PressAndRunAsync(host);

        host.AssertFailed(NotAllListed + MaybeUnmonitored);
        Assert.False((await host.ReadEntityAsync("performer")).Monitored);
    }

    // The user chose again while the job waited for Whisparr. Where the job could finish and where
    // it could not, the later choice stays.
    [Theory]
    [InlineData("unmonitor", true)]
    [InlineData("unmonitor", false)]
    [InlineData("monitor", true)]
    [InlineData("monitor", false)]
    public async Task ALaterChoiceIsNotUndoneByTheJob(string verb, bool listsAll)
    {
        await using var host = await StartAsync(held: true);
        host.Whisparr.Knows(LaterScene, performerIds: [ExampleLibrary.Performer], date: "2019-01-01");
        if (!listsAll)
        {
            NeverLists(host);
        }

        WhileWhisparrReads(host, () => host.PressEntityAsync(verb, verb is "monitor" ? AllScenes : null, "performer"));

        var progress = await PressAndRunAsync(host);

        await AssertAllScenesAsync(host, monitored: verb is "monitor");
        Assert.Contains(ChangedSince, progress.Summaries);
    }

    [Theory]
    [InlineData("unmonitor")]
    [InlineData("monitor")]
    public async Task AChoiceMadeBeforeTheJobStartsStands(string verb)
    {
        await using var host = await StartAsync(held: true);
        await host.PressEntityAsync("monitor", FutureScenes, "performer");
        await host.PressEntityAsync(verb, verb is "monitor" ? AllScenes : null, "performer");

        var progress = await host.RunJobsAsync();

        await AssertAllScenesAsync(host, monitored: verb is "monitor");
        Assert.Equal(ChangedSince, progress.Summaries[0]);
    }

    [Fact]
    public async Task TrackingFromTheMissingTabIsALaterChoiceToo()
    {
        await using var host = await StartAsync(held: false);
        await host.PressEntityAsync("monitor", FutureScenes, "performer");
        await host.PostAsync<MissingTrackResult>("entity/performer/1/missing/track", new { mode = "trackOnly" });

        await host.RunJobsAsync();

        Assert.False((await host.ReadEntityAsync("performer")).Monitored);
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task ASecondPressDoesNotStopTheFirst(bool cancelled)
    {
        await using var host = await StartAsync(held: false);
        await host.PressEntityAsync("monitor", FutureScenes, "performer");
        var again = await host.PressEntityAsync("monitor", FutureScenes, "performer");
        if (cancelled)
        {
            Assert.True(host.Jobs.Cancel(again.JobId!));
            await host.PressEntityAsync(
                "monitor", FutureScenes, "performer", await host.Library.PerformerAsync(Second));
        }

        var progress = await host.RunJobsAsync();

        Assert.Equal("Monitored: new releases.", progress.Summaries[0]);
        Assert.Equal(MonitorScope.FutureScenes, (await host.ReadEntityAsync("performer")).Scope);
    }

    // What is kept no longer hears of a later choice. Cove never calls the body of a job cancelled
    // before it started.
    [Fact]
    public async Task APressIsKeptOnlyUntilTheNextOneAfterItsJobIsOver()
    {
        await using var host = await StartAsync(held: true);
        using var scope = host.CreateScope();
        var presses = scope.ServiceProvider.GetRequiredService<NewReleasesPresses>();
        List<NewReleasesPress> pressed = [];

        Assert.True(host.Jobs.Cancel(await presses.EnqueueAsync([1], Enqueue)));
        await presses.EnqueueAsync([1], Enqueue);
        await presses.ChooseOtherwiseAsync(1, TestContext.Current.CancellationToken);

        Assert.Equal([true, false], pressed.Select(press => press.Wants(1)));

        Task<string> Enqueue(NewReleasesPress press)
        {
            pressed.Add(press);
            return Task.FromResult(host.Jobs.Enqueue("test", "a job", (_, _) => Task.CompletedTask));
        }
    }

    [Fact]
    public async Task AnExcludedSceneIsNotMissedInTheList()
    {
        await using var host = await StartAsync(held: false);
        host.Whisparr.Excludes(ExampleLibrary.OtherScene);

        await PressAndRunAsync(host);

        Assert.Equal(MonitorScope.FutureScenes, (await host.ReadEntityAsync("performer")).Scope);
    }

    // The absent scene is the last one of the second page.
    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task EveryPageOfTheSourceIsCompared(bool fromThePornDb)
    {
        await using var host = await WhisparrSyncHost.StartAsync(clock: new WakesAtOnce());
        if (fromThePornDb)
        {
            host.TakeScenesFromThePornDb();
        }

        await host.FinishSetupAsync();
        await host.Library.AddAsync(
            "performer", ExampleLibrary.Performer, fromThePornDb ? "theporndb.net/graphql" : LibrarySeed.StashDb);
        host.Whisparr.ProvidersKnow(WhisparrEntityKind.Performer, "Example", ExampleLibrary.Performer);
        for (var scene = 0; scene < 100; scene++)
        {
            host.Whisparr.Knows($"44444444-4444-4444-8444-{scene:D12}", performerIds: [ExampleLibrary.Performer]);
        }

        var last = new KnownScene(LaterScene, "Last", "2019-01-01", null, [ExampleLibrary.Performer]);
        host.Whisparr.OnlyProvidersList.Add(last);

        await PressAndRunAsync(host);
        Assert.False((await host.ReadEntityAsync("performer")).Monitored);

        host.Whisparr.OnlyProvidersList.Clear();
        host.Whisparr.Knows(last.ForeignId, performerIds: last.PerformerIds);
        await PressAndRunAsync(host);

        Assert.Equal(MonitorScope.FutureScenes, (await host.ReadEntityAsync("performer")).Scope);
        Assert.Equal(101, host.Whisparr.Scenes.Count);
        Assert.Empty(Monitored(host));
    }

    [Fact]
    public async Task APerformerWhoseScenesAreAllListedKeepsWhatIsMonitoredAndSendsNoWrite()
    {
        await using var host = await StartAsync(held: true);

        await PressAndRunAsync(host);

        Assert.Equal(MonitorScope.FutureScenes, (await host.ReadEntityAsync("performer")).Scope);
        Assert.DoesNotContain(
            host.Whisparr.Writes,
            sent => sent.Is(HttpMethod.Put, "performer/editor") && sent.Json!["monitored"] is not null);
        Assert.Equal(2, Monitored(host).Count);
    }

    // Monitored for all scenes, so the older one would have arrived monitored.
    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public async Task AnOlderSceneThatWhisparrStillHadToListArrivesUnmonitored(bool monitored)
    {
        await using var host = await StartAsync(held: true, monitored);
        host.Whisparr.Knows(LaterScene, performerIds: [ExampleLibrary.Performer], date: "2019-01-01");

        await PressAndRunAsync(host);

        Assert.Equal(MonitorScope.FutureScenes, (await host.ReadEntityAsync("performer")).Scope);
        Assert.False(host.Whisparr.SceneRow(LaterScene)["monitored"]!.GetValue<bool>());
        Assert.Equal(monitored ? 2 : 0, Monitored(host).Count);
        Assert.Contains("PUT performer/editor", host.Whisparr.Writes.Select(sent => sent.ToString()));
    }

    // A read under way saves its older copy of the performer over the flag.
    [Fact]
    public async Task TheFlagIsSetOnlyAfterWhisparrFinishedReading()
    {
        await using var host = await StartAsync(held: false);
        var asked = 0;
        host.Whisparr.AnsweringAfter = sent =>
        {
            if (sent.Is(HttpMethod.Post, "command"))
            {
                host.Whisparr.Commands[^1]["status"] = "started";
            }

            if (sent.Is(HttpMethod.Get, "command") && ++asked == 3)
            {
                host.Whisparr.Commands.ForEach(command => command["status"] = "completed");
            }

            return null;
        };

        var progress = await PressAndRunAsync(host);

        var sent = host.Whisparr.Requests.Select(one => one.ToString()).ToList();
        // The third answer still names the read as started.
        Assert.Equal(4, sent.Take(sent.IndexOf("PUT performer/editor")).Count(one => one == "GET command"));
        Assert.Equal("Waiting for Whisparr to finish reading this performer's scene list.", progress.Reports[0].SubTask);
        Assert.Equal(MonitorScope.FutureScenes, (await host.ReadEntityAsync("performer")).Scope);
    }

    [Fact]
    public async Task ASourceCoveCannotReadLeavesWhisparrAsItIs()
    {
        await using var host = await StartAsync(held: true);
        host.Whisparr.Answering = sent => sent.Address.Host == "stashdb.org" ? WhisparrDouble.Error() : null;

        await PressAndRunAsync(host);

        host.AssertFailed(
            "Monitor new releases did not finish. Cove could not read the scenes of this performer from the metadata "
                + "source. Check it in Settings → Data Sources & Data → Metadata Servers." + StillAllScenes);
        Assert.Empty(host.Whisparr.Writes);
        Assert.Equal(MonitorScope.AllScenes, (await host.ReadEntityAsync("performer")).Scope);
    }

    [Fact]
    public async Task AWhisparrThatStopsAnsweringLeavesNewReleasesOff()
    {
        await using var host = await StartAsync(held: false);
        host.Whisparr.Answering = sent => sent.Is(HttpMethod.Get, "command") ? WhisparrDouble.Lost() : null;

        await PressAndRunAsync(host);

        host.AssertFailed(
            "Monitor new releases did not finish. Cove could not reach Whisparr. Check that Whisparr is running.");
        Assert.False(Performer(host)["whisparrMonitorNewItems"]!.GetValue<bool>());
    }

    [Fact]
    public async Task ACancelledJobSaysThatNewReleasesAreOff()
    {
        await using var host = await StartAsync(held: false);
        using var stopping = new CancellationTokenSource();
        host.Whisparr.Arriving = sent => sent.Is(HttpMethod.Get, "command") ? stopping.CancelAsync() : Task.CompletedTask;

        await host.PressEntityAsync("monitor", FutureScenes, "performer");
        var progress = await host.RunJobsAsync(stopping);

        Assert.Equal(WasCancelled, progress.Summaries[^1]);
        Assert.Equal(JobStatus.Cancelled, host.LastJob.Status);
        Assert.False((await host.ReadEntityAsync("performer")).Monitored);
    }

    [Fact]
    public async Task ACancelledJobSetsThePerformerBackToAllScenes()
    {
        await using var host = await StartAsync(held: true);
        host.Whisparr.Knows(LaterScene, performerIds: [ExampleLibrary.Performer], date: "2019-01-01");
        using var stopping = new CancellationTokenSource();
        WhileWhisparrReads(host, stopping.CancelAsync);

        await host.PressEntityAsync("monitor", FutureScenes, "performer");
        var progress = await host.RunJobsAsync(stopping);

        Assert.Equal(WasCancelled + StillAllScenes, progress.Summaries[^1]);
        Assert.Equal(JobStatus.Cancelled, host.LastJob.Status);
        await AssertAllScenesAsync(host, monitored: true);
    }

    // A wrong ID in Cove reads like a performer without scenes.
    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task APerformerWithoutScenesAtTheSourceIsSetAndSaidSo(bool selected)
    {
        await using var host = await StartAsync(held: true);
        var second = await host.Library.PerformerAsync(Second);
        if (selected)
        {
            await BulkAsync(host, second);
        }
        else
        {
            await host.PressEntityAsync("monitor", FutureScenes, "performer", second);
        }

        var progress = await host.RunJobsAsync();

        Assert.Contains(
            selected
                ? "StashDB lists no scenes for 1 performer. Check the ID in Cove."
                : "Monitored: new releases. StashDB lists no scenes for this performer. Check the ID in Cove.",
            progress.Summaries[0],
            StringComparison.Ordinal);
        Assert.Equal(MonitorScope.FutureScenes, (await host.ReadEntityAsync("performer", second)).Scope);
    }

    // Whisparr's fields are the same for both choices, so what Cove remembers has to go with the
    // choice, and with Whisparr's entry.
    [Theory]
    [InlineData("monitor all scenes")]
    [InlineData("unmonitor, then monitor in Whisparr")]
    [InlineData("add again in Whisparr")]
    public async Task ThePerformerReadsAsAllScenesOnceTheChoiceIsGone(string change)
    {
        await using var host = await StartAsync(held: true);
        await PressAndRunAsync(host);

        switch (change)
        {
            case "monitor all scenes":
                Assert.Equal(
                    MonitorScope.AllScenes, (await host.PressEntityAsync("monitor", AllScenes, "performer")).Scope);
                break;
            case "add again in Whisparr":
                Performer(host)["id"] = 9000;
                break;
            default:
                Assert.False((await host.PressEntityAsync("unmonitor", kind: "performer")).Monitored);
                host.Whisparr.HoldsPerformer(ExampleLibrary.Performer);
                break;
        }

        Assert.Equal(MonitorScope.AllScenes, (await host.ReadEntityAsync("performer")).Scope);
    }

    [Fact]
    public async Task ANewApiKeyOfTheSameWhisparrKeepsTheChoice()
    {
        await using var host = await StartAsync(held: true);
        await PressAndRunAsync(host);

        host.Whisparr.KeyInUse = "a-new-key-of-the-same-whisparr";
        await host.PutAsync<WhisparrSyncSettingsSaveResult>("settings", new
        {
            connection = new { address = WhisparrDouble.Address, keyWrite = "replace", apiKey = host.Whisparr.KeyInUse },
        });

        Assert.Equal(MonitorScope.FutureScenes, (await host.ReadEntityAsync("performer")).Scope);
    }

    [Fact]
    public async Task APerformerAddedForAllScenesReadsSoWhereWhisparrGivesItTheOldId()
    {
        await using var host = await StartAsync(held: true);
        await PressAndRunAsync(host);
        var id = PerformerId(host);
        host.Whisparr.Performers.Clear();

        await host.PressEntityAsync("monitor", AllScenes, "performer");
        Performer(host)["id"] = id;

        Assert.Equal(MonitorScope.AllScenes, (await host.ReadEntityAsync("performer")).Scope);
    }

    // Set in Whisparr itself. It keeps older scenes out, which is what new releases means there.
    [Fact]
    public async Task ADateSetInWhisparrReadsAsNewReleasesAndMonitorAllScenesTakesItOff()
    {
        await using var host = await StartAsync(held: true);
        Performer(host)["afterDate"] = "2026-09-03";

        Assert.Equal(MonitorScope.FutureScenes, (await host.ReadEntityAsync("performer")).Scope);
        var view = await host.PressEntityAsync("monitor", AllScenes, "performer");

        Assert.Equal(MonitorScope.AllScenes, view.Scope);
        Assert.Null(Performer(host)["afterDate"]);
    }

    [Fact]
    public async Task ASelectionCountsThePerformersWhoseScenesAreNotAllListed()
    {
        await using var host = await StartAsync(held: false);
        var second = await host.Library.PerformerAsync(Second);
        host.Whisparr.OnlyProvidersList.Add(new KnownScene(LaterScene, "Unlisted", "2019-01-01", null, [Second]));

        await BulkAsync(host, 1, second);
        var progress = await host.RunJobsAsync();

        Assert.StartsWith(
            "1 performer monitored, 1 not set to new releases (Whisparr did not list all its scenes). "
                + "Try that one again later. ",
            progress.Summaries[^1],
            StringComparison.Ordinal);
        Assert.Contains(
            WhisparrSyncHost.Unit(second, JobUnitOutcome.Failed, RefusalKind.ScenesNotAllListed), progress.Units);
        Assert.Equal(MonitorScope.FutureScenes, (await host.ReadEntityAsync("performer")).Scope);
        Assert.False((await host.ReadEntityAsync("performer", second)).Monitored);
        Assert.Empty(Monitored(host));
    }

    [Fact]
    public async Task ASelectionSaysWhatItCouldNotSetBackAndLeavesALaterChoice()
    {
        await using var host = await StartAsync(held: true);
        NeverLists(host);
        var second = await host.Library.PerformerAsync(Second);
        host.Whisparr.Answering = sent => SetsMonitored(sent) ? WhisparrDouble.Error() : null;
        await BulkAsync(host, 1, second);
        await host.PressEntityAsync("unmonitor", kind: "performer", coveId: second);

        var progress = await host.RunJobsAsync();

        Assert.Equal(
            "Nothing was monitored. 1 performer skipped (changed after the job was started), 1 not set to new "
                + "releases (Whisparr did not list all its scenes). Try that one again later. 1 performer can now be "
                + "unmonitored. Select Monitor all scenes to monitor it again.",
            progress.Summaries[^1]);
        Assert.DoesNotContain(host.Whisparr.Writes, sent => sent.Is(HttpMethod.Post, "performer"));
    }

    private const string NotAllListed =
        "Monitor new releases did not finish. Whisparr did not list all scenes of this performer. "
            + "Select Monitor new releases again later.";

    private const string WasCancelled = "Monitor new releases did not finish. The job was cancelled.";

    private const string StillAllScenes = " All scenes are still monitored.";

    private const string MaybeUnmonitored =
        " This performer can now be unmonitored. Select Monitor all scenes to monitor it again.";

    private const string ChangedSince = "The monitoring of this performer was changed after this job was started.";

    private static void NeverLists(WhisparrSyncHost host)
        => host.Whisparr.OnlyProvidersList.Add(new KnownScene(
            "33333333-3333-4333-8333-333333333338", "Unlisted", "2019-01-01", null, [ExampleLibrary.Performer]));

    private static bool SetsMonitored(SentRequest sent)
        => sent.Is(HttpMethod.Put, "performer/editor")
            && sent.Json!["whisparrMonitorNewItems"]?.GetValue<bool>() is true;

    // Once, at the first look at Whisparr's commands after the job took the performer off all scenes.
    private static void WhileWhisparrReads(WhisparrSyncHost host, Func<Task> act)
    {
        var acted = false;
        host.Whisparr.Arriving = async sent =>
        {
            if (!acted
                && sent.Is(HttpMethod.Get, "command")
                && host.Whisparr.Writes.Any(write => write.Is(HttpMethod.Put, "performer/editor")))
            {
                acted = true;
                await act();
            }
        };
    }

    private static async Task AssertAllScenesAsync(WhisparrSyncHost host, bool monitored)
    {
        var view = await host.ReadEntityAsync("performer");
        Assert.Equal((monitored, monitored ? MonitorScope.AllScenes : null), (view.Monitored, view.Scope));
    }

    private static Task<JobEnqueued> BulkAsync(WhisparrSyncHost host, params int[] performers)
        => host.PostAsync<JobEnqueued>("entities/bulk-monitor", new
        {
            entityType = "performers",
            verb = "monitor",
            scope = "futureScenes",
            entityIds = performers,
        });

    private static Task<WhisparrSyncHost> StartAsync(bool held, bool monitored = true)
        => WhisparrSyncHost.StartReadyAsync(held, monitored, new WakesAtOnce());

    private static async Task<RecordingJobProgress> PressAndRunAsync(WhisparrSyncHost host)
    {
        await host.PressEntityAsync("monitor", FutureScenes, "performer");
        return await host.RunJobsAsync();
    }

    private static JsonObject Performer(WhisparrSyncHost host)
        => host.Whisparr.Performers.Single(row => row["foreignId"]!.GetValue<string>() == ExampleLibrary.Performer);

    private static int PerformerId(WhisparrSyncHost host) => Performer(host)["id"]!.GetValue<int>();

    private static List<string> Monitored(WhisparrSyncHost host)
        => [.. host.Whisparr.Scenes
            .Where(scene => scene["monitored"]!.GetValue<bool>())
            .Select(scene => scene["foreignId"]!.GetValue<string>())];
}
