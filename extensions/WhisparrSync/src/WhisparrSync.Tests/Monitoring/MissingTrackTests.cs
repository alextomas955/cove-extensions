using System.Net;
using WhisparrSync.Contracts;
using WhisparrSync.Tests.Missing;
using WhisparrSync.Tests.TestSupport;

namespace WhisparrSync.Tests.Monitoring;

// The three ways are told apart by what Whisparr then has.
public sealed class MissingTrackTests
{
    // Whisparr queues no read of the list on an add while it still has its data from an older Whisparr
    // to move, so the read is asked for each time.
    [Theory]
    [InlineData("studio", MissingEntryMode.TrackOnly, false, false)]
    [InlineData("studio", MissingEntryMode.MonitorNewReleases, true, true)]
    [InlineData("studio", MissingEntryMode.MonitorAllScenes, true, false)]
    [InlineData("performer", MissingEntryMode.TrackOnly, false, false)]
    [InlineData("performer", MissingEntryMode.MonitorAllScenes, true, false)]
    public async Task EachWayAddsItOnceAsksForItsScenesAndQueuesTheLinkingOfItsFiles(
        string kind, MissingEntryMode mode, bool wantsNew, bool hasDate)
    {
        await using var host = await ExampleLibrary.StartAsync(held: false);
        host.Whisparr.Forget();

        var result = await host.PostAsync<MissingTrackResult>($"entity/{kind}/1/missing/track", new { mode = Spelled(mode) });

        Assert.Equal(new MissingTrackResult(MissingTrackOutcome.Added, RefusalKind.None), result);
        var row = kind == "studio"
            ? Assert.Single(host.Whisparr.Studios)
            : Assert.Single(host.Whisparr.Performers, row => row["foreignId"]!.GetValue<string>() == ExampleLibrary.Performer);
        Assert.Equal(
            (true, wantsNew, hasDate),
            (row["monitored"]!.GetValue<bool>(), row["whisparrMonitorNewItems"]!.GetValue<bool>(), row["afterDate"] is not null));
        Assert.Equal(["POST " + kind, "POST command"], host.Whisparr.Writes.Select(sent => sent.ToString()));
        Assert.Equal(
            kind == "studio" ? "RefreshStudios" : "RefreshPerformers",
            host.Whisparr.Writes[^1].Json!["name"]!.GetValue<string>());
        Assert.Equal($"ext:{host.Extension.Id}:link-files", Assert.Single(host.Jobs.Enqueued).Type);
    }

    [Fact]
    public async Task AnAddWithNoBodyIsRefused()
    {
        await using var host = await ExampleLibrary.StartAsync(held: false);
        host.Whisparr.Forget();

        using var answered = await host.Http.PostAsync(
            host.Route("entity/studio/1/missing/track"), null, TestContext.Current.CancellationToken);

        Assert.Equal(HttpStatusCode.BadRequest, answered.StatusCode);
        Assert.Empty(host.Whisparr.Writes);
    }

    // Whisparr wants nothing of it until the job has seen that each older scene is listed.
    [Fact]
    public async Task APerformerAddedForNewReleasesListsItsScenesFirstAndTheJobMonitorsIt()
    {
        await using var host = await ExampleLibrary.StartAsync(held: false);
        host.Whisparr.Forget();

        var result = await host.PostAsync<MissingTrackResult>(
            "entity/performer/1/missing/track", new { mode = "monitorNewReleases" });

        Assert.Equal(new MissingTrackResult(MissingTrackOutcome.Added, RefusalKind.None, host.LastJob.Id), result);
        Assert.False((await host.ReadEntityAsync("performer")).Monitored);
        Assert.Equal(["POST performer", "POST command"], host.Whisparr.Writes.Select(sent => sent.ToString()));

        await host.RunJobsAsync();

        Assert.Equal(MonitorScope.FutureScenes, (await host.ReadEntityAsync("performer")).Scope);
        Assert.All(host.Whisparr.Scenes, scene => Assert.False(scene["monitored"]!.GetValue<bool>()));
    }

    [Fact]
    public async Task ABrowserThatLeavesAfterTheAddStillWithdrawsTheEarlierChoiceAndQueuesTheLinking()
    {
        await using var host = await ExampleLibrary.StartAsync(held: false, clock: new WakesAtOnce());
        await host.PressEntityAsync("monitor", new { scope = "futureScenes" }, "performer");
        using var left = new CancellationTokenSource();
        host.Whisparr.Arriving = sent => sent.Is(HttpMethod.Post, "performer") ? left.CancelAsync() : Task.CompletedTask;

        await host.RunRouteAsync(
            "missing/track", new { kind = "performer", coveId = "1" }, new { mode = "trackOnly" }, left.Token);

        Assert.True(left.IsCancellationRequested);
        Assert.Equal($"ext:{host.Extension.Id}:link-files", host.LastJob.Type);
        await host.RunJobsAsync();
        Assert.False((await host.ReadEntityAsync("performer")).Monitored);
    }

    // The job is queued only after Whisparr answered, which can take a while.
    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public async Task UnmonitorPressedBeforeTheJobIsQueuedIsTheLaterChoice(bool onTheMissingTab)
    {
        await using var host = await ExampleLibrary.StartAsync(held: false, clock: new WakesAtOnce());
        var pressed = false;
        host.Whisparr.Arriving = async sent =>
        {
            if (!pressed
                && (onTheMissingTab
                    ? sent.Is(HttpMethod.Post, "performer")
                    : sent.Is(HttpMethod.Get, "performer/" + ExampleLibrary.Performer)))
            {
                pressed = true;
                await host.PressEntityAsync("unmonitor", kind: "performer");
            }
        };

        if (onTheMissingTab)
        {
            await host.PostAsync<MissingTrackResult>(
                "entity/performer/1/missing/track", new { mode = "monitorNewReleases" });
        }
        else
        {
            await host.PressEntityAsync("monitor", new { scope = "futureScenes" }, "performer");
        }

        await host.RunJobsAsync();

        Assert.True(pressed);
        Assert.False((await host.ReadEntityAsync("performer")).Monitored);
    }

    // The add turns off the monitoring of a performer that Whisparr already has.
    [Fact]
    public async Task MonitorAllScenesPressedWhileAHeldPerformerIsReadIsTheLaterChoice()
    {
        await using var host = await ExampleLibrary.StartAsync(held: true, monitored: false, clock: new WakesAtOnce());
        var read = host.Whisparr.HoldBack(HttpMethod.Get, "performer/" + ExampleLibrary.Performer);
        var adding = host.PostAsync<MissingTrackResult>(
            "entity/performer/1/missing/track", new { mode = "monitorNewReleases" });
        await read.Asked;
        await host.PressEntityAsync("monitor", new { scope = "allScenes" }, "performer");
        read.Release();

        var result = await adding;
        await host.RunJobsAsync();

        Assert.Equal(
            new MissingTrackResult(MissingTrackOutcome.NotAdded, RefusalKind.MonitoringChangedSince), result);
        Assert.Equal(MonitorScope.AllScenes, (await host.ReadEntityAsync("performer")).Scope);
    }

    [Theory]
    [InlineData("performer", "monitorNewReleases", "monitor-new-releases")]
    [InlineData("studio", "trackOnly", "link-files")]
    public async Task ABrowserThatLeavesAfterTheAddStillQueuesTheJobThatFollows(string kind, string mode, string job)
    {
        await using var host = await ExampleLibrary.StartAsync(held: false, clock: new WakesAtOnce());
        using var left = new CancellationTokenSource();
        host.Whisparr.Arriving = sent => sent.Is(HttpMethod.Post, kind) ? left.CancelAsync() : Task.CompletedTask;

        await host.RunRouteAsync("missing/track", new { kind, coveId = "1" }, new { mode }, left.Token);

        Assert.True(left.IsCancellationRequested);
        Assert.Equal($"ext:{host.Extension.Id}:{job}", host.LastJob.Type);
    }

    // Whisparr adds a studio itself with a scene of it, and reads in none of its other scenes.
    [Theory]
    [InlineData("studio")]
    [InlineData("performer")]
    public async Task OneWhisparrAddedItselfListsItsScenesAndTheTabShowsThem(string kind)
    {
        await using var host = await ExampleLibrary.StartAsync(held: false);
        host.Whisparr.Holds(host.Whisparr.Knows("another", ExampleLibrary.Studio, [ExampleLibrary.Performer]));
        await host.MissingPageAsync(kind);
        host.Whisparr.Forget();

        var result = await host.PostAsync<MissingTrackResult>($"entity/{kind}/1/missing/track", new { mode = "trackOnly" });

        Assert.Equal(new MissingTrackResult(MissingTrackOutcome.Added, RefusalKind.None), result);
        Assert.Equal([$"PUT {kind}/editor", "POST command"], host.Whisparr.Writes.Select(sent => sent.ToString()));
        var card = Assert.Single(
            (await host.MissingPageAsync(kind)).Cards,
            card => card.ProviderSceneId == ExampleLibrary.OtherScene);
        Assert.Equal(WhisparrEntityState.Unmonitored, card.State);
        Assert.Single(host.Jobs.Enqueued);
    }

    // Whisparr took the change in both cases, so the list held from before it is out of date.
    [Theory]
    [InlineData(MissingTrackOutcome.Added)]
    [InlineData(MissingTrackOutcome.NotConfirmed)]
    public async Task ThePageAfterOneIsMonitoredReadsTheListOfWhisparrAgain(MissingTrackOutcome outcome)
    {
        await using var host = await ExampleLibrary.StartAsync(held: false);
        host.Whisparr.Holds(host.Whisparr.Knows("another", ExampleLibrary.Studio));
        await host.MissingPageAsync();
        host.Whisparr.Forget();
        if (outcome is MissingTrackOutcome.NotConfirmed)
        {
            host.Whisparr.AnswersAfterAWrite("studio/" + ExampleLibrary.Studio, WhisparrDouble.CutShort);
        }

        var result = await host.PostAsync<MissingTrackResult>(
            "entity/studio/1/missing/track", new { mode = "monitorNewReleases" });
        host.Whisparr.Forget();
        await host.MissingPageAsync();

        Assert.Equal(outcome, result.Outcome);
        Assert.Contains(host.Whisparr.Requests, MissingJobs.IsWorks);
    }

    [Theory]
    [InlineData("refused", RefusalKind.InstanceRefused)]
    [InlineData("no profile", RefusalKind.NoQualityProfile)]
    [InlineData("no identifier", RefusalKind.NoIdentityInThisNamespace)]
    public async Task AnAddThatWasNotTakenSaysWhyAndQueuesNoJob(string failure, RefusalKind refusal)
    {
        await using var host = await ExampleLibrary.StartAsync(held: false);
        var id = failure == "no identifier" ? await host.Library.StudioAsync() : 1;
        host.Whisparr.Answering = sent => failure == "refused" && sent.Is(HttpMethod.Post, "studio")
            ? WhisparrDouble.Error()
            : null;
        if (failure == "no profile")
        {
            host.Whisparr.QualityProfiles.Clear();
        }

        var result = await host.PostAsync<MissingTrackResult>(
            $"entity/studio/{id}/missing/track", new { mode = "trackOnly" });

        Assert.Equal(new MissingTrackResult(MissingTrackOutcome.NotAdded, refusal), result);
        Assert.Empty(host.Jobs.Enqueued);
    }

    // The setup was read while Whisparr still named its source.
    [Fact]
    public async Task AnAddWhileWhisparrNamesNoKnownSourceSaysSoAndAddsNothing()
    {
        await using var host = await ExampleLibrary.StartAsync(held: false);
        host.Whisparr.MetadataSource["locked"] = false;
        await host.HoldSetupAsync();
        host.Whisparr.MetadataSource["sceneMetadataSource"] = "somewhereElse";
        host.Whisparr.Forget();

        var result = await host.PostAsync<MissingTrackResult>(
            "entity/studio/1/missing/track", new { mode = "trackOnly" });

        Assert.Equal(
            new MissingTrackResult(MissingTrackOutcome.NotAdded, RefusalKind.MetadataSourceNotRead),
            result);
        Assert.Empty(host.Whisparr.Writes);
    }

    // Whisparr can go off, send its headers and then no more, or send nothing in time.
    [Theory]
    [InlineData("POST studio", "lost", nameof(HttpRequestException))]
    [InlineData("POST studio", "cut short", "HttpRequestException caused by IOException")]
    [InlineData("POST studio", "too late", nameof(TaskCanceledException))]
    [InlineData("GET qualityprofile", "cut short", "HttpRequestException caused by IOException")]
    [InlineData("GET qualityprofile", "too late", nameof(TaskCanceledException))]
    [InlineData("GET rootfolder", "cut short", "HttpRequestException caused by IOException")]
    public async Task AnAddThatGetsNoWholeAnswerDidNotReachWhisparrAndIsLoggedOnce(
        string request, string failure, string logged)
    {
        await using var host = await WhisparrSyncHost.StartReadyAsync(held: false);
        var before = host.Log.Lines.Count;
        host.Whisparr.Answering = sent => sent.ToString() != request ? null : failure switch
        {
            "lost" => WhisparrDouble.Lost(),
            "cut short" => WhisparrDouble.CutShort(),
            _ => throw new TaskCanceledException("No answer in time.", new TimeoutException()),
        };

        var result = await host.PostAsync<MissingTrackResult>(
            "entity/studio/1/missing/track", new { mode = "trackOnly" });

        Assert.Equal(new MissingTrackResult(MissingTrackOutcome.NotAdded, RefusalKind.DidNotReachWhisparr), result);
        Assert.Empty(host.Jobs.Enqueued);
        var line = Assert.Single(host.Log.Lines.Skip(before)).Message;
        Assert.Contains("(" + logged, line, StringComparison.Ordinal);
        Assert.DoesNotContain('\n', line);
    }

    // Whisparr took the add, so a sentence that says nothing was done would be wrong.
    [Fact]
    public async Task AnAddThatIsNotReadBackWholeIsNotConfirmed()
    {
        await using var host = await WhisparrSyncHost.StartReadyAsync(held: false);
        host.Whisparr.AnswersAfterAWrite("studio/" + ExampleLibrary.Studio, WhisparrDouble.CutShort);

        var result = await host.PostAsync<MissingTrackResult>(
            "entity/studio/1/missing/track", new { mode = "monitorAllScenes" });

        Assert.Equal(
            new MissingTrackResult(
                MissingTrackOutcome.NotConfirmed, RefusalKind.InstanceDidNotReportTheChange),
            result);
        Assert.Single(host.Whisparr.Studios);
    }

    [Fact]
    public async Task OneWhisparrHasThatItWouldNotChangeSaysSoAndQueuesNoJob()
    {
        await using var host = await ExampleLibrary.StartAsync(held: false);
        host.Whisparr.Holds(host.Whisparr.Knows("another", ExampleLibrary.Studio));
        host.Whisparr.Answering = sent => sent.Method == HttpMethod.Put ? WhisparrDouble.Error() : null;

        var result = await host.PostAsync<MissingTrackResult>("entity/studio/1/missing/track", new { mode = "trackOnly" });

        Assert.Equal(new MissingTrackResult(MissingTrackOutcome.NotAdded, RefusalKind.InstanceRefused), result);
        Assert.Empty(host.Jobs.Enqueued);
    }

    private static string Spelled(MissingEntryMode mode)
        => char.ToLowerInvariant(mode.ToString()[0]) + mode.ToString()[1..];
}
