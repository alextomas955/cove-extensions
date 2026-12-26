using WhisparrSync.Contracts;
using WhisparrSync.Tests.TestSupport;

namespace WhisparrSync.Tests.Scene;

// Add, Monitor and Unmonitor on the scene's own tab. None of them makes Whisparr search.
public sealed class SceneAddAndMonitorRouteTests
{
    [Fact]
    public async Task AddSendsTheSceneOnceAndUnmonitored()
    {
        await using var host = await StartAsync(held: false);

        var said = await host.PostAsync<SceneActionResult>("scene/1/add");

        Assert.Equal(new SceneActionResult(SceneRefusalKind.None, SearchIsWithWhisparr: false), said);
        Assert.Equal(["POST movie"], Sent(host));
        var added = Assert.Single(host.Whisparr.Scenes);
        Assert.Equal(
            (ExampleLibrary.OwnedScene, false),
            (added["foreignId"]!.GetValue<string>(), added["monitored"]!.GetValue<bool>()));
    }

    // Whisparr turns down the first add of a scene older than the studio's date and excludes it. A
    // reader who removed the exclusion and pressed Add again would meet the same refusal every time.
    [Fact]
    public async Task ASceneOlderThanItsStudiosDateIsAddedByOnePress()
    {
        await using var host = await StartAsync(held: false);
        host.Whisparr.HoldsStudio(ExampleLibrary.Studio)["afterDate"] = "2021-01-01";

        var said = await host.PostAsync<SceneActionResult>("scene/1/add");

        Assert.Equal(SceneRefusalKind.None, said.Refusal);
        Assert.Equal(["POST movie", "POST movie"], Sent(host));
        Assert.Single(host.Whisparr.Scenes);
        Assert.Empty(host.Whisparr.Exclusions);
    }

    // Whisparr may have done the work, so a second request could do it twice.
    [Theory]
    [InlineData("add", false)]
    [InlineData("monitor", true)]
    public async Task ARequestWhoseAnswerIsLostIsNotSentAgain(string pressed, bool held)
    {
        await using var host = await StartAsync(held, monitored: false);
        host.Whisparr.AnsweringAfter = sent => host.Whisparr.Writes.Contains(sent)
            ? throw new HttpRequestException("The connection was lost.")
            : null;

        var said = await host.PostAsync<SceneActionResult>("scene/1/" + pressed);

        Assert.Equal(SceneRefusalKind.DidNotReachWhisparr, said.Refusal);
        Assert.Single(host.Whisparr.Writes);
    }

    [Theory]
    [InlineData("monitor", true)]
    [InlineData("unmonitor", false)]
    public async Task MonitorAndUnmonitorSetTheFlagOfTheSceneAndSendNothingElse(string pressed, bool monitored)
    {
        await using var host = await StartAsync(held: true, monitored: !monitored);
        var scene = host.Whisparr.Scenes[0];

        var said = await host.PostAsync<SceneActionResult>("scene/1/" + pressed);

        Assert.Equal(new SceneActionResult(SceneRefusalKind.None, SearchIsWithWhisparr: false), said);
        Assert.Equal([$"PATCH movie/{scene["id"]}"], Sent(host));
        Assert.Equal(
            [monitored, !monitored], host.Whisparr.Scenes.Select(row => row["monitored"]!.GetValue<bool>()));
    }

    [Theory]
    [InlineData("add", true, SceneRefusalKind.WhisparrAlreadyHoldsThisScene)]
    [InlineData("monitor", true, SceneRefusalKind.SceneIsAlreadyInThatState)]
    [InlineData("monitor", false, SceneRefusalKind.WhisparrHasNoEntryForScene)]
    [InlineData("unmonitor", false, SceneRefusalKind.WhisparrHasNoEntryForScene)]
    public async Task NothingIsSentWhereThereIsNothingToChange(string pressed, bool held, SceneRefusalKind refusal)
    {
        await using var host = await StartAsync(held);

        var said = await host.PostAsync<SceneActionResult>("scene/1/" + pressed);

        Assert.Equal(refusal, said.Refusal);
        Assert.Empty(host.Whisparr.Writes);
    }

    private static async Task<WhisparrSyncHost> StartAsync(bool held, bool monitored = true)
    {
        var host = await ExampleLibrary.StartAsync(held, monitored);
        host.Whisparr.Forget();
        return host;
    }

    private static IEnumerable<string> Sent(WhisparrSyncHost host)
        => host.Whisparr.Writes.Select(sent => sent.ToString());
}
