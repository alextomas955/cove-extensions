using System.Net;
using System.Net.Http.Json;
using System.Text;
using WhisparrSync.Contracts;
using WhisparrSync.Tests.TestSupport;

namespace WhisparrSync.Tests.Missing;

// Adding a studio or performer from its Missing tab, so that Whisparr lists its scenes. The three ways
// are told apart by what Whisparr then has.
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

        Assert.Equal(new MissingTrackResult(MissingTrackOutcome.Added, MonitorRefusalKind.None), result);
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
        Assert.Equal($"ext:{host.Extension.Id}:reflect-owned", Assert.Single(host.Jobs.Enqueued).Type);
    }

    [Theory]
    [InlineData("{}")]
    [InlineData(null)]
    public async Task AnAddThatNamesNoWayIsRefused(string? body)
    {
        await using var host = await ExampleLibrary.StartAsync(held: false);
        host.Whisparr.Forget();
        using var content = body is null ? null : new StringContent(body, Encoding.UTF8, "application/json");

        using var answered = await host.Http.PostAsync(
            host.Route("entity/studio/1/missing/track"), content, TestContext.Current.CancellationToken);

        Assert.Equal(HttpStatusCode.BadRequest, answered.StatusCode);
        Assert.Empty(host.Whisparr.Writes);
    }

    // Whisparr has the choice of new releases only for a studio alone.
    [Fact]
    public async Task APerformerCannotBeAddedForNewReleasesOnly()
    {
        await using var host = await ExampleLibrary.StartAsync(held: false);
        host.Whisparr.Forget();

        using var answered = await host.Http.PostAsJsonAsync(
            host.Route("entity/performer/1/missing/track"),
            new { mode = "monitorNewReleases" },
            TestContext.Current.CancellationToken);

        Assert.Equal(HttpStatusCode.BadRequest, answered.StatusCode);
        Assert.Empty(host.Whisparr.Writes);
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

        Assert.Equal(new MissingTrackResult(MissingTrackOutcome.Added, MonitorRefusalKind.None), result);
        Assert.Equal([$"PUT {kind}/editor", "POST command"], host.Whisparr.Writes.Select(sent => sent.ToString()));
        var card = Assert.Single(
            (await host.MissingPageAsync(kind)).Cards,
            card => card.ProviderSceneId == ExampleLibrary.OtherScene);
        Assert.Equal(MissingSceneState.Unmonitored, card.State);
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
    [InlineData("refused", MonitorRefusalKind.InstanceRefused)]
    [InlineData("no profile", MonitorRefusalKind.NoQualityProfile)]
    [InlineData("no identifier", MonitorRefusalKind.NoIdentityInThisNamespace)]
    public async Task AnAddThatWasNotTakenSaysWhyAndQueuesNoJob(string failure, MonitorRefusalKind refusal)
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
            new MissingTrackResult(MissingTrackOutcome.NotAdded, MonitorRefusalKind.MetadataSourceNotRead),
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

        Assert.Equal(new MissingTrackResult(MissingTrackOutcome.NotAdded, MonitorRefusalKind.DidNotReachWhisparr), result);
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
                MissingTrackOutcome.NotConfirmed, MonitorRefusalKind.InstanceDidNotReportTheChange),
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

        Assert.Equal(new MissingTrackResult(MissingTrackOutcome.NotAdded, MonitorRefusalKind.InstanceRefused), result);
        Assert.Empty(host.Jobs.Enqueued);
    }

    private static string Spelled(MissingEntryMode mode)
        => char.ToLowerInvariant(mode.ToString()[0]) + mode.ToString()[1..];
}
