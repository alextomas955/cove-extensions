using System.Net;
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

    // Whisparr adds a studio itself with a scene of it, and reads in none of its other scenes.
    [Theory]
    [InlineData("studio")]
    [InlineData("performer")]
    public async Task OneWhisparrAddedItselfListsItsScenesAndTheTabShowsThem(string kind)
    {
        await using var host = await ExampleLibrary.StartAsync(held: false);
        host.Whisparr.Holds(host.Whisparr.Knows("another", ExampleLibrary.Studio, [ExampleLibrary.Performer]));
        await host.GetAsync<MissingPageView>($"entity/{kind}/1/missing");
        host.Whisparr.Forget();

        var result = await host.PostAsync<MissingTrackResult>($"entity/{kind}/1/missing/track", new { mode = "trackOnly" });

        Assert.Equal(new MissingTrackResult(MissingTrackOutcome.Added), result);
        Assert.Equal([$"PUT {kind}/editor", "POST command"], host.Whisparr.Writes.Select(sent => sent.ToString()));
        var card = Assert.Single(
            (await host.GetAsync<MissingPageView>($"entity/{kind}/1/missing")).Cards,
            card => card.ProviderSceneId == ExampleLibrary.OtherScene);
        Assert.Equal(MissingSceneState.Unmonitored, card.State);
        Assert.Single(host.Jobs.Enqueued);
    }

    // Whisparr has no tags to add.
    [Fact]
    public async Task ATagIsRefusedAndNothingIsSent()
    {
        await using var host = await ExampleLibrary.StartAsync(held: false);
        await host.GetAsync<SetupCheckView>("setup");
        host.Whisparr.Forget();

        using var answered = await MissingJobs.PostAsync(host, "entity/tag/1/missing/track", new { mode = "trackOnly" });

        Assert.Equal(HttpStatusCode.BadRequest, answered.StatusCode);
        Assert.Empty(host.Whisparr.Requests);
    }

    // A press the route would refuse is not offered.
    [Theory]
    [InlineData("studio", true,
        MissingEntryMode.TrackOnly, MissingEntryMode.MonitorNewReleases, MissingEntryMode.MonitorAllScenes)]
    [InlineData("performer", true, MissingEntryMode.TrackOnly, MissingEntryMode.MonitorAllScenes)]
    [InlineData("tag", true)]
    [InlineData("studio", false)]
    public async Task TheTabOffersTheWaysThatWhisparrHas(string kind, bool connected, params MissingEntryMode[] offered)
    {
        await using var host = await WhisparrSyncHost.StartAsync(connected);

        Assert.Equal(offered, (await host.GetAsync<MissingEntryOffer>($"entity/{kind}/1/missing/entry")).Modes);
        Assert.Empty(host.Whisparr.Requests);
    }

    [Theory]
    [InlineData("lost", MissingTrackOutcome.NotStarted)]
    [InlineData("refused", MissingTrackOutcome.Refused)]
    [InlineData("no profile", MissingTrackOutcome.NoAddDefaults)]
    [InlineData("no identifier", MissingTrackOutcome.NoIdentifier)]
    public async Task AnAddThatWasNotTakenSaysWhyAndQueuesNoJob(string failure, MissingTrackOutcome outcome)
    {
        await using var host = await ExampleLibrary.StartAsync(held: false);
        var id = failure == "no identifier" ? await host.Library.StudioAsync() : 1;
        host.Whisparr.Answering = sent => sent.Is(HttpMethod.Post, "studio") ? failure switch
        {
            "lost" => MissingJobs.Lost(),
            "refused" => MissingJobs.Error(),
            _ => null,
        } : null;
        if (failure == "no profile")
        {
            host.Whisparr.QualityProfiles.Clear();
        }

        var result = await host.PostAsync<MissingTrackResult>(
            $"entity/studio/{id}/missing/track", new { mode = "trackOnly" });

        Assert.Equal(new MissingTrackResult(outcome), result);
        Assert.Empty(host.Jobs.Enqueued);
    }

    [Fact]
    public async Task OneWhisparrHasThatItWouldNotChangeSaysSoAndQueuesNoJob()
    {
        await using var host = await ExampleLibrary.StartAsync(held: false);
        host.Whisparr.Holds(host.Whisparr.Knows("another", ExampleLibrary.Studio));
        host.Whisparr.Answering = sent => sent.Method == HttpMethod.Put ? MissingJobs.Error() : null;

        var result = await host.PostAsync<MissingTrackResult>("entity/studio/1/missing/track", new { mode = "trackOnly" });

        Assert.Equal(new MissingTrackResult(MissingTrackOutcome.Refused), result);
        Assert.Empty(host.Jobs.Enqueued);
    }

    private static string Spelled(MissingEntryMode mode)
        => char.ToLowerInvariant(mode.ToString()[0]) + mode.ToString()[1..];
}
