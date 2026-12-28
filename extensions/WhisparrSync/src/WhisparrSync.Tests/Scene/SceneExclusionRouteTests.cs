using Cove.Core.Entities;
using WhisparrSync.Contracts;
using WhisparrSync.Tests.TestSupport;

namespace WhisparrSync.Tests.Scene;

public sealed class SceneExclusionRouteTests
{
    private const string Exclude = "scene/1/exclude";

    private const string RemoveExclusion = "scene/1/remove-exclusion";

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public async Task ExcludingASceneWhisparrDoesNotMonitorSendsTheSceneAndItsTitleInCove(bool held)
    {
        await using var host = await WhisparrSyncHost.StartReadyAsync(held, monitored: false);

        var said = await PressAsync(host, Exclude);

        Assert.Equal(new SceneActionResult(RefusalKind.None, SearchIsWithWhisparr: false), said);
        var sent = Assert.Single(host.Whisparr.Writes);
        Assert.Equal("POST exclusions", sent.ToString());
        Assert.Equal(ExampleLibrary.OwnedScene, sent.Json!["foreignId"]!.GetValue<string>());
        Assert.Equal("Scene 3", sent.Json["movieTitle"]!.GetValue<string>());
    }

    // Whisparr takes no entry with an empty title.
    [Theory]
    [InlineData(true, "Owned Scene")]
    [InlineData(false, "Scene " + ExampleLibrary.OwnedScene)]
    public async Task AVideoWithNoTitleIsNamedAsWhisparrNamesItOrByItsId(bool held, string title)
    {
        await using var host = await WhisparrSyncHost.StartReadyAsync(held, monitored: false);
        await host.Library.ChangeAsync<Video>(1, video => video.Title = " ");

        await PressAsync(host, Exclude);

        Assert.Equal(title, Assert.Single(host.Whisparr.Writes).Json!["movieTitle"]!.GetValue<string>());
    }

    // Whisparr downloads a monitored scene that is on the exclusion list too, and the tab offers no
    // Unmonitor for an excluded one. So the scene is unmonitored first.
    [Fact]
    public async Task ExcludingAMonitoredSceneUnmonitorsItFirst()
    {
        await using var host = await WhisparrSyncHost.StartReadyAsync(held: true, monitored: true);

        var said = await PressAsync(host, Exclude);

        Assert.Equal(RefusalKind.None, said.Refusal.Kind);
        Assert.Equal([Unmonitors(host), "POST exclusions"], Sent(host));
        Assert.False(IsMonitored(host));
    }

    [Theory]
    [InlineData(true, RefusalKind.None)]
    [InlineData(false, RefusalKind.SceneIsAlreadyExcluded)]
    public async Task ExcludingAnExcludedSceneOnlyStopsItsMonitoring(bool monitored, RefusalKind refusal)
    {
        await using var host = await WhisparrSyncHost.StartReadyAsync(held: true, monitored);
        host.Whisparr.Excludes(ExampleLibrary.OwnedScene);

        var said = await PressAsync(host, Exclude);

        Assert.Equal(refusal, said.Refusal.Kind);
        Assert.Equal(monitored ? [Unmonitors(host)] : [], Sent(host));
        Assert.False(IsMonitored(host));
    }

    [Fact]
    public async Task AMonitoredSceneWhisparrWillNotUnmonitorIsNotExcluded()
    {
        await using var host = await WhisparrSyncHost.StartReadyAsync(held: true, monitored: true);
        host.Whisparr.Answering = sent => sent.Method == HttpMethod.Patch ? WhisparrDouble.Error() : null;

        var said = await PressAsync(host, Exclude);

        Assert.Equal(RefusalKind.InstanceRefused, said.Refusal.Kind);
        Assert.Equal([Unmonitors(host)], Sent(host));
    }

    [Fact]
    public async Task AnExclusionThatFailsAfterTheUnmonitorIsFinishedByASecondPress()
    {
        await using var host = await WhisparrSyncHost.StartReadyAsync(held: true, monitored: true);
        host.Whisparr.Answering = sent => sent.Is(HttpMethod.Post, "exclusions") ? WhisparrDouble.Error() : null;
        var first = await PressAsync(host, Exclude);
        host.Whisparr.Answering = null;

        var second = await PressAsync(host, Exclude);

        Assert.Equal(
            (RefusalKind.InstanceRefused, RefusalKind.None), (first.Refusal.Kind, second.Refusal.Kind));
        Assert.Equal([Unmonitors(host), "POST exclusions", "POST exclusions"], Sent(host));
    }

    // Whisparr made the entry itself, for the scene's release date. Such a scene is still added by
    // Add my scenes, so the entry becomes the user's own.
    [Fact]
    public async Task ExcludingASceneWhisparrExcludedForItsDateMakesTheEntryThePersonsOwn()
    {
        await using var host = await WhisparrSyncHost.StartReadyAsync(held: false);
        var entry = host.Whisparr.Excludes(ExampleLibrary.OwnedScene, "studioAfterDate")["id"]!.GetValue<int>();

        var said = await PressAsync(host, Exclude);

        Assert.Equal(RefusalKind.None, said.Refusal.Kind);
        Assert.Equal([$"PUT exclusions/{entry}"], Sent(host));
        var kept = Assert.Single(host.Whisparr.Exclusions);
        Assert.Equal(
            (ExampleLibrary.OwnedScene, "manual"),
            (kept["foreignId"]!.GetValue<string>(), kept["reason"]!.GetValue<string>()));
    }

    // To exclude the scene and say that it worked would leave a monitored one downloading.
    [Fact]
    public async Task ASceneIsNotExcludedWhereCoveCannotReadWhetherItIsMonitored()
    {
        await using var host = await WhisparrSyncHost.StartReadyAsync(held: true, monitored: true);
        host.Whisparr.LosesTheConnectionOn(HttpMethod.Post, "movie/list");

        var said = await PressAsync(host, Exclude);

        Assert.Equal(RefusalKind.DidNotReachWhisparr, said.Refusal.Kind);
        Assert.Empty(host.Whisparr.Writes);
    }

    // The entry has an id of its own, which is not the scene's.
    [Fact]
    public async Task RemovingAnExclusionRemovesTheEntryOfTheScene()
    {
        await using var host = await WhisparrSyncHost.StartReadyAsync(held: false);
        host.Whisparr.Excludes(ExampleLibrary.OtherScene);
        var entry = host.Whisparr.Excludes(ExampleLibrary.OwnedScene)["id"]!.GetValue<int>();

        var said = await PressAsync(host, RemoveExclusion);

        Assert.Equal(new SceneActionResult(RefusalKind.None, SearchIsWithWhisparr: false), said);
        Assert.Equal([$"DELETE exclusions/{entry}"], Sent(host));
        Assert.Equal(
            ExampleLibrary.OtherScene, Assert.Single(host.Whisparr.Exclusions)["foreignId"]!.GetValue<string>());
    }

    [Fact]
    public async Task RemovingTheExclusionOfASceneThatHasNoneSendsNothing()
    {
        await using var host = await WhisparrSyncHost.StartReadyAsync(held: false);
        host.Whisparr.Excludes(ExampleLibrary.OtherScene);

        var said = await PressAsync(host, RemoveExclusion);

        Assert.Equal(RefusalKind.SceneIsNotExcluded, said.Refusal.Kind);
        Assert.Empty(host.Whisparr.Writes);
    }

    // A list that was not read does not say that the scene is not on it.
    [Theory]
    [InlineData(Exclude)]
    [InlineData(RemoveExclusion)]
    public async Task NothingIsSentWhereTheExclusionListWasNotRead(string pressed)
    {
        await using var host = await WhisparrSyncHost.StartReadyAsync(held: true, monitored: true);
        host.Whisparr.LosesTheConnectionOn(HttpMethod.Get, "exclusions");

        var said = await PressAsync(host, pressed);

        Assert.Equal(RefusalKind.DidNotReachWhisparr, said.Refusal.Kind);
        Assert.Empty(host.Whisparr.Writes);
    }

    private static Task<SceneActionResult> PressAsync(WhisparrSyncHost host, string pressed)
        => host.PostAsync<SceneActionResult>(pressed);

    private static bool IsMonitored(WhisparrSyncHost host)
        => host.Whisparr.SceneRow(ExampleLibrary.OwnedScene)["monitored"]!.GetValue<bool>();

    private static string Unmonitors(WhisparrSyncHost host)
        => $"PATCH movie/{host.Whisparr.SceneRow(ExampleLibrary.OwnedScene)["id"]}";

    private static IEnumerable<string> Sent(WhisparrSyncHost host)
        => host.Whisparr.Writes.Select(sent => sent.ToString());
}
