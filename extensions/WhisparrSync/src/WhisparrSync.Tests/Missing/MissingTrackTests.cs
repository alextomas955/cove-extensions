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

        Assert.Equal(new MissingTrackResult(MissingTrackOutcome.Added), result);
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

    // A press that names no way asks for the list alone, and monitors nothing.
    [Theory]
    [InlineData("{}")]
    [InlineData(null)]
    public async Task AnAddThatNamesNoWayWantsNoScene(string? body)
    {
        await using var host = await ExampleLibrary.StartAsync(held: false);
        using var content = body is null ? null : new StringContent(body, Encoding.UTF8, "application/json");

        using var answered = await host.Http.PostAsync(
            host.Route("entity/studio/1/missing/track"), content, TestContext.Current.CancellationToken);

        answered.EnsureSuccessStatusCode();
        Assert.False(Assert.Single(host.Whisparr.Studios)["whisparrMonitorNewItems"]!.GetValue<bool>());
        Assert.All(host.Whisparr.Scenes, scene => Assert.False(scene["monitored"]!.GetValue<bool>()));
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

        Assert.Equal(new MissingTrackResult(MissingTrackOutcome.Added), result);
        Assert.Equal([$"PUT {kind}/editor", "POST command"], host.Whisparr.Writes.Select(sent => sent.ToString()));
        var card = Assert.Single(
            (await host.MissingPageAsync(kind)).Cards,
            card => card.ProviderSceneId == ExampleLibrary.OtherScene);
        Assert.Equal(MissingSceneState.Unmonitored, card.State);
        Assert.Single(host.Jobs.Enqueued);
    }

    // A press the route would refuse is not offered.
    [Theory]
    [InlineData("studio", true,
        MissingEntryMode.TrackOnly, MissingEntryMode.MonitorNewReleases, MissingEntryMode.MonitorAllScenes)]
    [InlineData("performer", true, MissingEntryMode.TrackOnly, MissingEntryMode.MonitorAllScenes)]
    [InlineData("studio", false)]
    public async Task TheTabOffersTheWaysThatWhisparrHas(string kind, bool connected, params MissingEntryMode[] offered)
    {
        await using var host = await WhisparrSyncHost.StartAsync(connected);

        Assert.Equal(offered, (await host.GetAsync<MissingEntryOffer>($"entity/{kind}/1/missing/entry")).Modes);
        Assert.Empty(host.Whisparr.Requests);
    }

    [Theory]
    [InlineData("refused", MissingTrackOutcome.Refused)]
    [InlineData("no profile", MissingTrackOutcome.NoAddDefaults)]
    [InlineData("no identifier", MissingTrackOutcome.NoIdentifier)]
    public async Task AnAddThatWasNotTakenSaysWhyAndQueuesNoJob(string failure, MissingTrackOutcome outcome)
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

        Assert.Equal(new MissingTrackResult(outcome), result);
        Assert.Empty(host.Jobs.Enqueued);
    }

    // Whisparr can go off, send its headers and then no more, or send nothing in time.
    [Theory]
    [InlineData("POST studio", "lost", nameof(HttpRequestException))]
    [InlineData("POST studio", "cut short", nameof(IOException))]
    [InlineData("POST studio", "too late", nameof(TaskCanceledException))]
    [InlineData("GET qualityprofile", "cut short", nameof(IOException))]
    [InlineData("GET qualityprofile", "too late", nameof(TaskCanceledException))]
    [InlineData("GET rootfolder", "cut short", nameof(IOException))]
    public async Task AnAddThatGetsNoWholeAnswerIsNotStartedAndIsLoggedOnce(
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

        Assert.Equal(new MissingTrackResult(MissingTrackOutcome.NotStarted), result);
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

        Assert.Equal(new MissingTrackResult(MissingTrackOutcome.NotConfirmed), result);
        Assert.Single(host.Whisparr.Studios);
    }

    [Fact]
    public async Task OneWhisparrHasThatItWouldNotChangeSaysSoAndQueuesNoJob()
    {
        await using var host = await ExampleLibrary.StartAsync(held: false);
        host.Whisparr.Holds(host.Whisparr.Knows("another", ExampleLibrary.Studio));
        host.Whisparr.Answering = sent => sent.Method == HttpMethod.Put ? WhisparrDouble.Error() : null;

        var result = await host.PostAsync<MissingTrackResult>("entity/studio/1/missing/track", new { mode = "trackOnly" });

        Assert.Equal(new MissingTrackResult(MissingTrackOutcome.Refused), result);
        Assert.Empty(host.Jobs.Enqueued);
    }

    private static string Spelled(MissingEntryMode mode)
        => char.ToLowerInvariant(mode.ToString()[0]) + mode.ToString()[1..];
}
