using System.Net;
using System.Text.Json.Nodes;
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
        await using var host = await StartAsync(held, monitored: false);

        var said = await PressAsync(host, Exclude);

        Assert.Equal(new SceneActionResult(SceneRefusalKind.None, SearchIsWithWhisparr: false), said);
        var sent = Assert.Single(host.Whisparr.Writes);
        Assert.Equal("POST exclusions", sent.ToString());
        Assert.Equal(ExampleLibrary.OwnedScene, sent.Json!["foreignId"]!.GetValue<string>());
        Assert.Equal("Scene 3", sent.Json["movieTitle"]!.GetValue<string>());
    }

    // Whisparr downloads a monitored scene that is on the exclusion list too, and the tab offers no
    // Unmonitor for an excluded one. So the scene is unmonitored first.
    [Fact]
    public async Task ExcludingAMonitoredSceneUnmonitorsItFirst()
    {
        await using var host = await StartAsync(held: true, monitored: true);

        var said = await PressAsync(host, Exclude);

        Assert.Equal(SceneRefusalKind.None, said.Refusal);
        Assert.Equal([Unmonitors(host), "POST exclusions"], Sent(host));
        Assert.False(IsMonitored(host));
    }

    [Theory]
    [InlineData(true, SceneRefusalKind.None)]
    [InlineData(false, SceneRefusalKind.SceneIsAlreadyExcluded)]
    public async Task ExcludingAnExcludedSceneOnlyStopsItsMonitoring(bool monitored, SceneRefusalKind refusal)
    {
        await using var host = await StartAsync(held: true, monitored);
        host.Whisparr.Excludes(ExampleLibrary.OwnedScene);

        var said = await PressAsync(host, Exclude);

        Assert.Equal(refusal, said.Refusal);
        Assert.Equal(monitored ? [Unmonitors(host)] : [], Sent(host));
        Assert.False(IsMonitored(host));
    }

    [Fact]
    public async Task AMonitoredSceneWhisparrWillNotUnmonitorIsNotExcluded()
    {
        await using var host = await StartAsync(held: true, monitored: true);
        host.Whisparr.Answering = sent => sent.Method == HttpMethod.Patch ? Refusing() : null;

        var said = await PressAsync(host, Exclude);

        Assert.Equal(SceneRefusalKind.InstanceRefused, said.Refusal);
        Assert.Equal([Unmonitors(host)], Sent(host));
    }

    [Fact]
    public async Task AnExclusionThatFailsAfterTheUnmonitorIsFinishedByASecondPress()
    {
        await using var host = await StartAsync(held: true, monitored: true);
        host.Whisparr.Answering = sent => sent.Is(HttpMethod.Post, "exclusions") ? Refusing() : null;
        var first = await PressAsync(host, Exclude);
        host.Whisparr.Answering = null;

        var second = await PressAsync(host, Exclude);

        Assert.Equal(
            (SceneRefusalKind.InstanceRefused, SceneRefusalKind.None), (first.Refusal, second.Refusal));
        Assert.Equal([Unmonitors(host), "POST exclusions", "POST exclusions"], Sent(host));
    }

    // Whisparr made the entry itself, for the scene's release date. Such a scene is still added by Add
    // my scenes, so the entry becomes the person's own.
    [Fact]
    public async Task ExcludingASceneWhisparrExcludedForItsDateMakesTheEntryThePersonsOwn()
    {
        await using var host = await StartAsync(held: false);
        var entry = host.Whisparr.Excludes(ExampleLibrary.OwnedScene, "studioAfterDate")["id"]!.GetValue<int>();

        var said = await PressAsync(host, Exclude);

        Assert.Equal(SceneRefusalKind.None, said.Refusal);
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
        await using var host = await StartAsync(held: true, monitored: true);
        host.Whisparr.Answering = sent => sent.Is(HttpMethod.Post, "movie/list") ? Lost() : null;

        var said = await PressAsync(host, Exclude);

        Assert.Equal(SceneRefusalKind.DidNotReachWhisparr, said.Refusal);
        Assert.Empty(host.Whisparr.Writes);
    }

    // The entry has an id of its own, which is not the scene's.
    [Fact]
    public async Task RemovingAnExclusionRemovesTheEntryOfTheScene()
    {
        await using var host = await StartAsync(held: false);
        host.Whisparr.Excludes(ExampleLibrary.OtherScene);
        var entry = host.Whisparr.Excludes(ExampleLibrary.OwnedScene)["id"]!.GetValue<int>();

        var said = await PressAsync(host, RemoveExclusion);

        Assert.Equal(new SceneActionResult(SceneRefusalKind.None, SearchIsWithWhisparr: false), said);
        Assert.Equal([$"DELETE exclusions/{entry}"], Sent(host));
        Assert.Equal(
            ExampleLibrary.OtherScene, Assert.Single(host.Whisparr.Exclusions)["foreignId"]!.GetValue<string>());
    }

    [Fact]
    public async Task RemovingTheExclusionOfASceneThatHasNoneSendsNothing()
    {
        await using var host = await StartAsync(held: false);
        host.Whisparr.Excludes(ExampleLibrary.OtherScene);

        var said = await PressAsync(host, RemoveExclusion);

        Assert.Equal(SceneRefusalKind.SceneIsNotExcluded, said.Refusal);
        Assert.Empty(host.Whisparr.Writes);
    }

    // A list that was not read does not say that the scene is not on it.
    [Theory]
    [InlineData(Exclude)]
    [InlineData(RemoveExclusion)]
    public async Task NothingIsSentWhereTheExclusionListWasNotRead(string pressed)
    {
        await using var host = await StartAsync(held: true, monitored: true);
        host.Whisparr.Answering = sent => sent.Is(HttpMethod.Get, "exclusions") ? Lost() : null;

        var said = await PressAsync(host, pressed);

        Assert.Equal(SceneRefusalKind.DidNotReachWhisparr, said.Refusal);
        Assert.Empty(host.Whisparr.Writes);
    }

    private static async Task<WhisparrSyncHost> StartAsync(bool held, bool monitored = true)
    {
        var host = await ExampleLibrary.StartAsync(held, monitored);
        host.Whisparr.Forget();
        return host;
    }

    private static Task<SceneActionResult> PressAsync(WhisparrSyncHost host, string pressed)
        => host.PostAsync<SceneActionResult>(pressed);

    private static JsonObject OwnedIn(WhisparrSyncHost host)
        => host.Whisparr.Scenes.Single(row => row["foreignId"]!.GetValue<string>() == ExampleLibrary.OwnedScene);

    private static bool IsMonitored(WhisparrSyncHost host) => OwnedIn(host)["monitored"]!.GetValue<bool>();

    private static string Unmonitors(WhisparrSyncHost host) => $"PATCH movie/{OwnedIn(host)["id"]}";

    private static IEnumerable<string> Sent(WhisparrSyncHost host)
        => host.Whisparr.Writes.Select(sent => sent.ToString());

    private static HttpResponseMessage Refusing()
        => WhisparrDouble.Json(HttpStatusCode.InternalServerError, "{}");

    private static HttpResponseMessage Lost() => throw new HttpRequestException("The connection was lost.");
}
