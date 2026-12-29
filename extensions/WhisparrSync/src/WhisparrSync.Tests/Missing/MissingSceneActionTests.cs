using System.Net;
using Cove.Core.Auth;
using Cove.Core.Entities;
using WhisparrSync.Api;
using WhisparrSync.Contracts;
using WhisparrSync.Tests.TestSupport;

namespace WhisparrSync.Tests.Missing;

// Whisparr has a row for the scene, which is changed, or it has none, and then only monitoring adds
// it.
public sealed class MissingSceneActionTests
{
    private const string Scene = ExampleLibrary.OtherScene;

    [Theory]
    [InlineData("studio", "monitor", WhisparrEntityState.Monitored)]
    [InlineData("studio", "unmonitor", WhisparrEntityState.Unmonitored)]
    [InlineData("performer", "monitor", WhisparrEntityState.Monitored)]
    public async Task ASceneWhisparrHasIsChangedInItsOwnRowAndNothingElseIsWritten(
        string kind, string verb, WhisparrEntityState expected)
    {
        await using var host = await WhisparrSyncHost.StartReadyAsync(held: true, monitored: verb == "unmonitor");

        var result = await ActAsync(host, verb, kind);

        Assert.Equal(new MissingSceneActionResult(expected, RefusalKind.None, SearchIsWithWhisparr: false), result);
        var row = host.Whisparr.SceneRow(Scene);
        Assert.Equal($"PATCH movie/{row["id"]}", Assert.Single(host.Whisparr.Writes).ToString());
        Assert.Equal(verb == "monitor", row["monitored"]!.GetValue<bool>());
        Assert.DoesNotContain(host.Whisparr.Requests, sent => sent.Route.EndsWith("/works", StringComparison.Ordinal));
    }

    // Whisparr turns down an add of a scene it has, so a press decided from the list the tab was drawn
    // from would leave the scene as it is.
    [Fact]
    public async Task ASceneWhisparrGainedSinceTheTabWasDrawnIsChangedAndNotAdded()
    {
        await using var host = await WhisparrSyncHost.StartReadyAsync(held: false);
        host.Whisparr.HoldsStudio(ExampleLibrary.Studio);
        await host.MissingPageAsync();
        host.Whisparr.Holds(host.Whisparr.Knows(Scene, ExampleLibrary.Studio), monitored: false);

        await ActAsync(host, "monitor");

        Assert.Equal(HttpMethod.Patch, Assert.Single(host.Whisparr.Writes).Method);
        Assert.True(host.Whisparr.SceneRow(Scene)["monitored"]!.GetValue<bool>());
    }

    [Fact]
    public async Task ASceneWhisparrDoesNotHaveIsAddedOnceAndIsNotSearchedFor()
    {
        await using var host = await WhisparrSyncHost.StartReadyAsync(held: false);

        var result = await ActAsync(host, "monitor");

        Assert.Equal(new MissingSceneActionResult(WhisparrEntityState.Monitored, RefusalKind.None, SearchIsWithWhisparr: false), result);
        var added = Assert.Single(host.Whisparr.Writes);
        Assert.Equal(("POST movie", Scene), (added.ToString(), added.Json!["foreignId"]!.GetValue<string>()));
        Assert.False(added.Json!["addOptions"]!["searchForMovie"]!.GetValue<bool>());
        Assert.True(host.Whisparr.SceneRow(Scene)["monitored"]!.GetValue<bool>());
    }

    // Where most files of the studio are is where Whisparr imports the next one.
    [Fact]
    public async Task ASceneIsAddedToTheRootFolderThatHasTheFilesOfItsStudio()
    {
        await using var host = await ExampleLibrary.StartAsync(held: false);
        host.Whisparr.HoldsRootFolder("/config/more");
        var folder = host.AddLibraryFolder("/config/more");
        foreach (var number in new[] { "1", "2" })
        {
            await host.AddFileAsync($"{folder}/{number}/scene.mp4", await host.Library.SceneAsync(studioId: 1));
        }

        await ActAsync(host, "monitor");

        Assert.Equal("/config/more", host.Whisparr.SceneRow(Scene)["rootFolderPath"]!.GetValue<string>());
    }

    // Whisparr excludes the scene as it turns the first add down, and takes the second one.
    [Fact]
    public async Task ASceneOlderThanTheDateItsStudioIsMonitoredFromIsAddedAllTheSame()
    {
        await using var host = await WhisparrSyncHost.StartReadyAsync(held: false);
        host.Whisparr.HoldsStudio(ExampleLibrary.Studio)["afterDate"] = "2024-01-01";

        var result = await ActAsync(host, "monitor");

        Assert.Equal(WhisparrEntityState.Monitored, result.State);
        Assert.True(host.Whisparr.SceneRow(Scene)["monitored"]!.GetValue<bool>());
        Assert.Empty(host.Whisparr.Exclusions);
    }

    // Adding it would make the entry the user does not want.
    [Fact]
    public async Task ASceneWhisparrDoesNotHaveIsNotAddedToUnmonitorIt()
    {
        await using var host = await WhisparrSyncHost.StartReadyAsync(held: false);
        host.Whisparr.HoldsStudio(ExampleLibrary.Studio);

        var result = await ActAsync(host, "unmonitor");

        Assert.Equal(new MissingSceneActionResult(WhisparrEntityState.NotAdded, RefusalKind.None, SearchIsWithWhisparr: false), result);
        Assert.Empty(host.Whisparr.Writes);
    }

    // Whisparr would take the change or the search, and download a scene the user excluded.
    [Theory]
    [InlineData("monitor")]
    [InlineData("search")]
    public async Task AnExcludedSceneIsRefusedAndNothingIsWritten(string verb)
    {
        await using var host = await WhisparrSyncHost.StartReadyAsync(held: true, monitored: false);
        host.Whisparr.Excludes(Scene);

        var result = await ActAsync(host, verb);

        Assert.Equal(Refused(RefusalKind.SceneIsExcluded), result);
        Assert.Empty(host.Whisparr.Writes);
    }

    // Whisparr downloads a monitored scene that is on the exclusion list too.
    [Theory]
    [InlineData("studio", true)]
    [InlineData("studio", false)]
    [InlineData("performer", true)]
    public async Task ExcludingASceneUnmonitorsItFirstAndMovesItToTheExcludedOnes(string kind, bool monitored)
    {
        await using var host = await WhisparrSyncHost.StartReadyAsync(held: true, monitored);
        Assert.Single((await host.MissingPageAsync(kind)).Cards);
        host.Whisparr.Forget();

        var result = await ActAsync(host, "exclude", kind);

        Assert.Equal(new MissingSceneActionResult(WhisparrEntityState.Excluded, RefusalKind.None, SearchIsWithWhisparr: false), result);
        var row = host.Whisparr.SceneRow(Scene);
        Assert.Equal(
            monitored ? [$"PATCH movie/{row["id"]}", "POST exclusions"] : ["POST exclusions"],
            host.Whisparr.Writes.Select(sent => sent.ToString()));
        Assert.False(row["monitored"]!.GetValue<bool>());
        Assert.Equal(
            (Scene, row["title"]!.GetValue<string>()),
            (host.Whisparr.Exclusions[0]["foreignId"]!.GetValue<string>(), host.Whisparr.Exclusions[0]["movieTitle"]!.GetValue<string>()));
        Assert.Empty((await host.MissingPageAsync(kind)).Cards);
        Assert.Equal(
            [(Scene, WhisparrEntityState.Excluded)],
            (await host.MissingPageAsync(kind, query: "?filters=status:excluded")).Cards
                .Select(card => (card.ProviderSceneId, card.State)));
    }

    // The card was drawn before somebody excluded the scene in Whisparr.
    [Fact]
    public async Task ASceneThatIsExcludedAlreadyIsAnsweredAsExcluded()
    {
        await using var host = await WhisparrSyncHost.StartReadyAsync(held: true, monitored: false);
        host.Whisparr.Excludes(Scene);

        Assert.Equal(
            new MissingSceneActionResult(WhisparrEntityState.Excluded, RefusalKind.None, SearchIsWithWhisparr: false),
            await ActAsync(host, "exclude"));
        Assert.Empty(host.Whisparr.Writes);
    }

    // The scene can be monitored in Whisparr and excluded, and then the card must not say it is not.
    [Theory]
    [InlineData(true, true, true, WhisparrEntityState.Monitored)]
    [InlineData(true, true, false, WhisparrEntityState.Unmonitored)]
    [InlineData(true, false, false, WhisparrEntityState.NotAdded)]
    [InlineData(false, true, false, WhisparrEntityState.Unmonitored)]
    public async Task RemovingAnExclusionAnswersTheStateTheSceneHasInWhisparr(
        bool excluded, bool held, bool monitored, WhisparrEntityState state)
    {
        await using var host = await WhisparrSyncHost.StartReadyAsync(held, monitored);
        if (excluded)
        {
            host.Whisparr.Excludes(Scene);
        }

        var result = await ActAsync(host, "remove-exclusion");

        Assert.Equal(new MissingSceneActionResult(state, RefusalKind.None, SearchIsWithWhisparr: false), result);
        Assert.Empty(host.Whisparr.Exclusions);
        Assert.Equal(excluded ? 1 : 0, host.Whisparr.Writes.Count);
    }

    // Neither list says anything about the scene when it was not read.
    [Theory]
    [InlineData("monitor", "movie", Failure.Lost)]
    [InlineData("monitor", "movie", Failure.TooLate)]
    [InlineData("monitor", "movie", Failure.Error)]
    [InlineData("monitor", "movie", Failure.CutShort)]
    [InlineData("monitor", "exclusions", Failure.Error)]
    [InlineData("unmonitor", "movie", Failure.Lost)]
    [InlineData("search", "movie", Failure.Lost)]
    [InlineData("search", "movie", Failure.Error)]
    [InlineData("search", "exclusions", Failure.Error)]
    [InlineData("exclude", "movie/list", Failure.Lost)]
    [InlineData("exclude", "movie/list", Failure.Error)]
    [InlineData("exclude", "exclusions", Failure.Error)]
    [InlineData("remove-exclusion", "exclusions", Failure.Error)]
    public async Task AReadThatDidNotArriveStopsTheAction(string verb, string route, Failure failure)
    {
        await using var host = await WhisparrSyncHost.StartReadyAsync(held: true, monitored: verb == "unmonitor");
        host.Whisparr.Answering = sent => sent.Route == route ? AnswerOf(failure) : null;

        Assert.Equal(Refused(RefusalKind.DidNotReachWhisparr), await ActAsync(host, verb));
        Assert.Empty(host.Whisparr.Writes);
    }

    [Theory]
    [InlineData("monitor", true, "PATCH", Failure.Lost, RefusalKind.DidNotReachWhisparr)]
    [InlineData("monitor", true, "PATCH", Failure.Error, RefusalKind.InstanceRefused)]
    [InlineData("monitor", false, "POST", Failure.Lost, RefusalKind.DidNotReachWhisparr)]
    [InlineData("monitor", false, "POST", Failure.Error, RefusalKind.InstanceRefused)]
    [InlineData("search", true, "POST", Failure.Lost, RefusalKind.DidNotReachWhisparr)]
    [InlineData("search", true, "POST", Failure.Error, RefusalKind.InstanceRefused)]
    [InlineData("exclude", true, "POST", Failure.Lost, RefusalKind.DidNotReachWhisparr)]
    [InlineData("exclude", true, "POST", Failure.Error, RefusalKind.InstanceRefused)]
    public async Task AWriteThatWasNotTakenIsSentOnceAndSaysWhatHappened(
        string verb, bool held, string method, Failure failure, RefusalKind expected)
    {
        await using var host = await WhisparrSyncHost.StartReadyAsync(held, monitored: false);
        host.Whisparr.Answering = sent
            => sent.Method.Method == method && sent.Route != "movie/list" ? AnswerOf(failure) : null;

        Assert.Equal(Refused(expected), await ActAsync(host, verb));
        Assert.Single(host.Whisparr.Writes);
    }

    // The status says the write was made, however long its answer is.
    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public async Task AWriteWithAnAnswerTooLongToReadWasTaken(bool held)
    {
        await using var host = await WhisparrSyncHost.StartReadyAsync(held, monitored: false);
        host.Whisparr.AnsweringAfter = sent => AnswerTo(host.Whisparr.Writes.Contains(sent), Failure.TooLong);

        Assert.Equal(
            new MissingSceneActionResult(WhisparrEntityState.Monitored, RefusalKind.None, false),
            await ActAsync(host, "monitor"));
        Assert.Single(host.Whisparr.Writes);
    }

    [Theory]
    [InlineData(RefusalKind.NoQualityProfile)]
    [InlineData(RefusalKind.NoRootFolder)]
    [InlineData(RefusalKind.AnswerTooLargeToRead)]
    public async Task ASceneThatCannotBeAddedSaysWhatIsMissing(RefusalKind refusal)
    {
        await using var host = await WhisparrSyncHost.StartReadyAsync(held: false);
        switch (refusal)
        {
            case RefusalKind.NoQualityProfile:
                host.Whisparr.QualityProfiles.Clear();
                break;
            case RefusalKind.NoRootFolder:
                host.Whisparr.RootFolders.Clear();
                break;
            case RefusalKind.AnswerTooLargeToRead:
                host.Whisparr.Answering = sent
                    => sent.Is(HttpMethod.Get, "qualityprofile") ? AnswerOf(Failure.TooLong) : null;
                break;
        }

        Assert.Equal(Refused(refusal), await ActAsync(host, "monitor"));
        Assert.Empty(host.Whisparr.Writes);
    }

    // A write can land without its answer, and a scene can have left Whisparr. The list held for the
    // tab says neither.
    [Theory]
    [InlineData("monitor", true)]
    [InlineData("monitor", false)]
    [InlineData("search", true)]
    public async Task ThePageAfterAnActionShowsWhatWhisparrHasNow(string verb, bool held)
    {
        await using var host = await WhisparrSyncHost.StartReadyAsync(held, monitored: false);
        host.Whisparr.HoldsStudio(ExampleLibrary.Studio);
        Assert.Equal(held ? 1 : 0, (await host.MissingPageAsync()).Cards.Count);
        host.Whisparr.AnsweringAfter = sent => AnswerTo(sent.Method != HttpMethod.Get, Failure.Lost);
        if (verb == "search")
        {
            host.Whisparr.Scenes.Remove(host.Whisparr.SceneRow(Scene));
        }

        await ActAsync(host, verb);

        Assert.Equal(
            verb == "search" ? [] : [WhisparrEntityState.Monitored],
            (await host.MissingPageAsync()).Cards.Select(card => card.State));
    }

    // Whisparr takes a command that names no scene it knows, and then searches for nothing.
    [Theory]
    [InlineData(true, WhisparrEntityState.Monitored)]
    [InlineData(false, WhisparrEntityState.Unmonitored)]
    public async Task ASearchNamesTheSceneByItsNumberInWhisparrAndIsReadBack(bool monitored, WhisparrEntityState state)
    {
        await using var host = await WhisparrSyncHost.StartReadyAsync(held: true, monitored);

        var result = await ActAsync(host, "search");

        Assert.Equal(new MissingSceneActionResult(state, RefusalKind.None, SearchIsWithWhisparr: true), result);
        var command = Assert.Single(host.Whisparr.Writes);
        Assert.Equal(("POST command", "MoviesSearch"), (command.ToString(), command.Json!["name"]!.GetValue<string>()));
        Assert.Equal(
            [host.Whisparr.SceneRow(Scene)["id"]!.GetValue<int>()],
            command.Json["movieIds"]!.AsArray().Select(id => id!.GetValue<int>()));
        Assert.Equal($"GET command/{host.Whisparr.Commands[^1]["id"]}", host.Whisparr.Requests[^1].ToString());
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public async Task ASearchWhisparrTookThatCannotBeReadBackIsNotConfirmed(bool answerTooLong)
    {
        await using var host = await WhisparrSyncHost.StartReadyAsync(held: true);
        host.Whisparr.AnsweringAfter = sent => answerTooLong
            ? AnswerTo(sent.Is(HttpMethod.Post, "command"), Failure.TooLong)
            : AnswerTo(sent.Route.StartsWith("command/", StringComparison.Ordinal), Failure.Error);

        Assert.Equal(
            new MissingSceneActionResult(WhisparrEntityState.Monitored, RefusalKind.None, SearchIsWithWhisparr: false),
            await ActAsync(host, "search"));
    }

    // Whisparr answers a scene it does not have with an empty list, and an address it does not know
    // with a 404.
    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task ASearchForASceneWhisparrDoesNotHaveSaysSo(bool notFound)
    {
        await using var host = await WhisparrSyncHost.StartReadyAsync(held: false);
        host.Whisparr.Answering = sent => notFound && sent.Is(HttpMethod.Get, "movie")
            ? WhisparrDouble.Json(HttpStatusCode.NotFound, "{}")
            : null;

        Assert.Equal(
            new MissingSceneActionResult(WhisparrEntityState.NotAdded, RefusalKind.WhisparrHasNoEntryForScene, SearchIsWithWhisparr: false),
            await ActAsync(host, "search"));
        Assert.Empty(host.Whisparr.Writes);
    }

    [Fact]
    public async Task ASceneWhoseNumberInWhisparrIsNotReadIsNotSearchedFor()
    {
        await using var host = await WhisparrSyncHost.StartReadyAsync(held: true);
        host.Whisparr.SceneRow(Scene).Remove("id");

        Assert.Equal(Refused(RefusalKind.InstanceRefused), await ActAsync(host, "search"));
        Assert.Empty(host.Whisparr.Writes);
    }

    // The root folder of an add is counted from the files of the studio, read as System, so a hidden
    // studio would still decide where the scene goes.
    [Theory]
    [InlineData("monitor")]
    [InlineData("unmonitor")]
    [InlineData("search")]
    [InlineData("exclude")]
    [InlineData("remove-exclusion")]
    public async Task ASceneOfAStudioCoveHidesFromTheCallerIsRefusedAndNothingIsSent(string verb)
    {
        await using var host = await WhisparrSyncHost.StartReadyAsync(held: true);
        host.Authorization.Denied.Add((EntityKinds.Studio, 1));
        host.Caller = WhisparrSyncHost.CallerHolding(Permissions.StudiosRead, RoutePermissions.UseKey);

        Assert.Equal(HttpStatusCode.Forbidden, (await host.PostRawAsync(Below(verb))).StatusCode);
        Assert.Empty(host.Whisparr.Requests);
    }

    [Theory]
    [InlineData("entity/studio/1/missing/%20/monitor")]
    [InlineData("entity/studio/1/missing/%20a/unmonitor")]
    [InlineData("entity/studio/1/missing/a%20/search")]
    [InlineData("entity/scene/1/missing/" + Scene + "/search")]
    [InlineData(null)]
    public async Task AnAddressThatNamesNoSceneIsRefusedAndNothingIsSent(string? below)
    {
        await using var host = await WhisparrSyncHost.StartReadyAsync(held: true);

        var answered = await host.PostRawAsync(below ?? $"entity/studio/1/missing/{new string('a', 129)}/monitor");

        Assert.Equal(HttpStatusCode.BadRequest, answered.StatusCode);
        Assert.Empty(host.Whisparr.Requests);
    }

    public enum Failure
    {
        Lost,

        TooLate,

        Error,

        CutShort,

        TooLong,
    }

    private static HttpResponseMessage? AnswerTo(bool asked, Failure failure) => asked ? AnswerOf(failure) : null;

    private static HttpResponseMessage AnswerOf(Failure failure)
        => failure switch
        {
            Failure.Lost => WhisparrDouble.Lost(),
            Failure.TooLate => throw new TaskCanceledException("No answer in time.", new TimeoutException()),
            Failure.CutShort => WhisparrDouble.CutShort(),
            Failure.TooLong => WhisparrDouble.TooLong(),
            _ => WhisparrDouble.Error(),
        };

    private static MissingSceneActionResult Refused(RefusalKind refusal)
        => new(WhisparrEntityState.StatusUnknown, refusal, SearchIsWithWhisparr: false);

    private static Task<MissingSceneActionResult> ActAsync(
        WhisparrSyncHost host, string verb, string kind = "studio", int id = 1)
        => host.PostAsync<MissingSceneActionResult>(Below(verb, kind, id));

    private static string Below(string verb, string kind = "studio", int id = 1)
        => $"entity/{kind}/{id}/missing/{Scene}/{verb}";
}
