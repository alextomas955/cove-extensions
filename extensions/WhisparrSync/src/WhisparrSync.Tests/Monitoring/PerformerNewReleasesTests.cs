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

    // Whisparr ends a read as successful also where it did not list every scene.
    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task ASceneThatWhisparrDoesNotListLeavesThePerformerUnmonitored(bool held)
    {
        await using var host = await StartAsync(held, monitored: false);
        host.Whisparr.Knows(LaterScene, performerIds: [ExampleLibrary.Performer], date: "2019-01-01");
        NeverLists(host);

        await PressAndRunAsync(host);

        host.AssertFailed(
            "Monitor new releases did not finish. Whisparr did not list all scenes of this performer. "
                + "Select Monitor new releases again later.");
        await AssertAllScenesAsync(host, monitored: false);
        Assert.False(Performer(host)["whisparrMonitorNewItems"]!.GetValue<bool>());
        Assert.Empty(Monitored(host));
        Assert.Equal(3, host.Whisparr.Scenes.Count);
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
        await using var host = await StartAsync(held: true, monitored: false);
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
    public async Task ALaterChoiceThatWhisparrRefusesLeavesTheJobToFinish(string verb)
    {
        await using var host = await StartAsync(held: true, monitored: verb is "unmonitor");
        await host.PressEntityAsync("monitor", FutureScenes, "performer");
        host.Whisparr.Answering =
            sent => sent.Is(HttpMethod.Put, "performer/editor") ? WhisparrDouble.Error() : null;
        var refused = await host.PressEntityAsync(verb, verb is "monitor" ? AllScenes : null, "performer");
        Assert.Equal(RefusalKind.InstanceRefused, refused.Refusal.Kind);
        host.Whisparr.Answering = null;

        var progress = await host.RunJobsAsync();

        Assert.StartsWith("Monitored: new releases.", progress.Summaries[0], StringComparison.Ordinal);
        Assert.Equal(MonitorScope.FutureScenes, (await host.ReadEntityAsync("performer")).Scope);
    }

    [Fact]
    public async Task TheJobDoesNotWriteWhileALaterChoiceIsCarriedOut()
    {
        await using var host = await StartAsync(held: true);
        using var scope = host.CreateScope();
        var presses = scope.ServiceProvider.GetRequiredService<NewReleasesPresses>();
        var press = await OpenPressAsync(host, presses);
        var answered = new TaskCompletionSource<RefusalKind>();
        using var page = new CancellationTokenSource();

        var choice = presses.ChooseOtherwiseAsync(
            WhisparrEntityKind.Performer, 1, answered.Task.WaitAsync, refusal => refusal, page.Token);
        var wrote = false;
        var write = presses.WriteAsync(
            press,
            1,
            _ =>
            {
                wrote = true;
                return Task.FromResult(RefusalKind.None);
            },
            TestContext.Current.CancellationToken);
        // The browser left the page after the choice was sent.
        await page.CancelAsync();
        answered.SetResult(RefusalKind.None);

        await choice;
        Assert.Equal(RefusalKind.MonitoringChangedSince, await write);
        Assert.False(wrote);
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

        var cancelled = await OpenPressAsync(host, presses);
        Assert.True(host.Jobs.Cancel(cancelled.JobId!));
        var waiting = await OpenPressAsync(host, presses);
        await host.PressEntityAsync("unmonitor", kind: "performer");

        Assert.Equal((true, false), (cancelled.Wants(1), waiting.Wants(1)));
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
        // ThePornDB lists scenes by an identifier of its own, and takes few requests in a short time.
        Assert.Equal(
            fromThePornDb ? 1 : 0,
            host.Whisparr.Requests.Count(sent
                => sent.Address is { Host: "api.theporndb.net", AbsolutePath: $"/performers/{ExampleLibrary.Performer}" }));

        host.Whisparr.OnlyProvidersList.Clear();
        host.Whisparr.Knows(last.ForeignId, performerIds: last.PerformerIds);
        await PressAndRunAsync(host);

        Assert.Equal(MonitorScope.FutureScenes, (await host.ReadEntityAsync("performer")).Scope);
        Assert.Equal(101, host.Whisparr.Scenes.Count);
        Assert.Empty(Monitored(host));
    }

    // No flag changes in Whisparr, so no answer about the older scenes could make a difference.
    [Fact]
    public async Task APerformerOnAllScenesIsSetWithNoWriteAndNoReadOfItsScenes()
    {
        await using var host = await StartAsync(held: true);
        NeverLists(host);
        host.Whisparr.Answering = sent => sent.Address.Host == "stashdb.org" ? WhisparrDouble.Error() : null;

        var progress = await PressAndRunAsync(host);

        Assert.Equal("Monitored: new releases." + OlderScenesCanDownload, progress.Summaries[0]);
        Assert.Equal(MonitorScope.FutureScenes, (await host.ReadEntityAsync("performer")).Scope);
        Assert.DoesNotContain(
            host.Whisparr.Writes,
            sent => sent.Json?["performerIds"]?.AsArray().Any(id => id!.GetValue<int>() == PerformerId(host)) is true);
        Assert.Equal(2, Monitored(host).Count);
    }

    [Fact]
    public async Task APerformerAlreadyOnNewReleasesIsCountedAsAlreadyMonitored()
    {
        await using var host = await StartAsync(held: true);
        await PressAndRunAsync(host);
        NeverLists(host);

        await BulkAsync(host, 1);
        var progress = await host.RunJobsAsync();

        Assert.StartsWith(
            "Nothing was monitored. 1 performer already monitored.", progress.Summaries[^1], StringComparison.Ordinal);
    }

    [Fact]
    public async Task AnOlderSceneThatWhisparrStillHadToListArrivesUnmonitored()
    {
        await using var host = await StartAsync(held: true, monitored: false);
        host.Whisparr.Knows(LaterScene, performerIds: [ExampleLibrary.Performer], date: "2019-01-01");

        var progress = await PressAndRunAsync(host);

        Assert.Equal("Monitored: new releases.", progress.Summaries[0]);
        Assert.Equal(MonitorScope.FutureScenes, (await host.ReadEntityAsync("performer")).Scope);
        Assert.Empty(Monitored(host));
        Assert.Equal(3, host.Whisparr.Scenes.Count);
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
        await using var host = await StartAsync(held: true, monitored: false);
        host.Whisparr.Answering = sent => sent.Address.Host == "stashdb.org" ? WhisparrDouble.Error() : null;

        await PressAndRunAsync(host);

        host.AssertFailed(
            "Monitor new releases did not finish. Cove could not read the scenes of this performer from the metadata "
                + "source. Check it in Settings → Data Sources & Data → Metadata Servers.");
        Assert.Empty(host.Whisparr.Writes);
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

    // The second row is the read back.
    [Theory]
    [InlineData("PUT performer/editor")]
    [InlineData("GET performer/" + ExampleLibrary.Performer)]
    public async Task ACancelThatComesWhileNewReleasesAreSetLeavesThemMonitoredAndSaysSo(string request)
    {
        await using var host = await StartAsync(held: false);
        using var stopping = new CancellationTokenSource();
        host.Whisparr.Arriving = sent
            => sent.ToString() == request && host.Whisparr.Writes.Any(write => write.Is(HttpMethod.Put, "performer/editor"))
                ? stopping.CancelAsync()
                : Task.CompletedTask;

        await host.PressEntityAsync("monitor", FutureScenes, "performer");
        var progress = await host.RunJobsAsync(stopping);

        Assert.True(stopping.IsCancellationRequested);
        Assert.Equal("Monitored: new releases.", progress.Summaries[0]);
        Assert.Equal(MonitorScope.FutureScenes, (await host.ReadEntityAsync("performer")).Scope);
        Assert.Equal($"ext:{host.Extension.Id}:link-files", host.LastJob.Type);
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

    // Once it is monitored for all scenes there, whichever way Cove added it.
    [Theory]
    [InlineData("monitor all scenes")]
    [InlineData("add without monitoring")]
    [InlineData("new releases that did not finish")]
    public async Task APerformerAddedAgainReadsAsAllScenesWhereWhisparrGivesItTheOldId(string added)
    {
        await using var host = await StartAsync(held: true);
        await PressAndRunAsync(host);
        var id = PerformerId(host);
        host.Whisparr.Performers.Clear();

        switch (added)
        {
            case "monitor all scenes":
                await host.PressEntityAsync("monitor", AllScenes, "performer");
                break;
            case "add without monitoring":
                await host.PostAsync<MissingTrackResult>(
                    "entity/performer/1/missing/track", new { mode = "trackOnly" });
                break;
            default:
                NeverLists(host);
                await PressAndRunAsync(host);
                break;
        }

        Performer(host)["id"] = id;
        Performer(host)["whisparrMonitorNewItems"] = true;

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
    public async Task ASelectionLeavesALaterChoiceAndSaysWhatStaysMonitored()
    {
        await using var host = await StartAsync(held: true);
        var second = await host.Library.PerformerAsync(Second);
        await BulkAsync(host, 1, second);
        await host.PressEntityAsync("unmonitor", kind: "performer", coveId: second);

        var progress = await host.RunJobsAsync();

        Assert.StartsWith(
            "1 performer monitored, 1 skipped (changed after the job was started).",
            progress.Summaries[^1],
            StringComparison.Ordinal);
        Assert.EndsWith(OlderScenesCanDownload, progress.Summaries[^1], StringComparison.Ordinal);
        Assert.DoesNotContain(host.Whisparr.Writes, sent => sent.Is(HttpMethod.Post, "performer"));
    }

    private const string WasCancelled = "Monitor new releases did not finish. The job was cancelled.";

    private const string OlderScenesCanDownload = " Older scenes that Whisparr monitors can still download.";

    private const string ChangedSince = "The monitoring of this performer was changed after this job was started.";

    private static async Task<NewReleasesPress> OpenPressAsync(WhisparrSyncHost host, NewReleasesPresses presses)
    {
        NewReleasesPress? opened = null;
        await presses.OpenAsync(
            [1],
            press =>
            {
                opened = press;
                return Task.FromResult(host.Jobs.Enqueue("test", "a job", (_, _) => Task.CompletedTask));
            },
            jobId => jobId);
        return opened!;
    }

    private static void NeverLists(WhisparrSyncHost host)
        => host.Whisparr.OnlyProvidersList.Add(new KnownScene(
            "33333333-3333-4333-8333-333333333338", "Unlisted", "2019-01-01", null, [ExampleLibrary.Performer]));

    // Once, at the first look at Whisparr's commands after the job asked it to read the performer.
    private static void WhileWhisparrReads(WhisparrSyncHost host, Func<Task> act)
    {
        var acted = false;
        host.Whisparr.Arriving = async sent =>
        {
            if (!acted
                && sent.Is(HttpMethod.Get, "command")
                && host.Whisparr.Writes.Any(write => write.Is(HttpMethod.Post, "command")))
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
