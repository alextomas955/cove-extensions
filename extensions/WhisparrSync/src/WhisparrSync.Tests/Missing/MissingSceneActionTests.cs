using System.Net;
using Cove.Core.Auth;
using Cove.Core.Entities;
using WhisparrSync.Contracts;
using WhisparrSync.Tests.TestSupport;

namespace WhisparrSync.Tests.Missing;

// What a card on the Missing tab does to its one scene. Whisparr has a row for the scene, which is
// changed, or it has none, and then only monitoring adds it.
public sealed class MissingSceneActionTests
{
    private const string Scene = ExampleLibrary.OtherScene;

    [Theory]
    [InlineData("studio", "monitor", MissingSceneState.Monitored)]
    [InlineData("studio", "unmonitor", MissingSceneState.Unmonitored)]
    [InlineData("performer", "monitor", MissingSceneState.Monitored)]
    public async Task ASceneWhisparrHasIsChangedInItsOwnRowAndNothingElseIsWritten(
        string kind, string verb, MissingSceneState expected)
    {
        await using var host = await WhisparrSyncHost.StartReadyAsync(held: true, monitored: verb == "unmonitor");

        var result = await ActAsync(host, verb, kind);

        Assert.Equal(new MissingSceneActionResult(expected, SceneRefusalKind.None, SearchIsWithWhisparr: false), result);
        var row = host.Whisparr.SceneRow(Scene);
        Assert.Equal($"PATCH movie/{row["id"]}", Assert.Single(host.Whisparr.Writes).ToString());
        Assert.Equal(verb == "monitor", row["monitored"]!.GetValue<bool>());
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

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public async Task ASceneWhisparrDoesNotHaveIsAddedOnceAndIsNotSearchedFor(bool holdsTheStudio)
    {
        await using var host = await WhisparrSyncHost.StartReadyAsync(held: false);
        if (holdsTheStudio)
        {
            host.Whisparr.HoldsStudio(ExampleLibrary.Studio);
        }

        var result = await ActAsync(host, "monitor");

        Assert.Equal(new MissingSceneActionResult(MissingSceneState.Monitored, SceneRefusalKind.None, SearchIsWithWhisparr: false), result);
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

        Assert.Equal(MissingSceneState.Monitored, result.State);
        Assert.True(host.Whisparr.SceneRow(Scene)["monitored"]!.GetValue<bool>());
        Assert.Empty(host.Whisparr.Exclusions);
    }

    // Adding it would make the entry the reader does not want.
    [Fact]
    public async Task ASceneWhisparrDoesNotHaveIsNotAddedToUnmonitorIt()
    {
        await using var host = await WhisparrSyncHost.StartReadyAsync(held: false);
        host.Whisparr.HoldsStudio(ExampleLibrary.Studio);

        var result = await ActAsync(host, "unmonitor");

        Assert.Equal(new MissingSceneActionResult(MissingSceneState.NotAdded, SceneRefusalKind.None, SearchIsWithWhisparr: false), result);
        Assert.Empty(host.Whisparr.Writes);
    }

    [Theory]
    [InlineData("monitor")]
    [InlineData("unmonitor")]
    public async Task ASceneOfAStudioFoundByItsNameIsChangedInItsRow(string verb)
    {
        await using var host = await WhisparrSyncHost.StartReadyAsync(held: true, monitored: verb == "unmonitor");
        var unidentified = await host.Library.StudioAsync();
        host.Whisparr.ProvidersKnow(WhisparrEntityKind.Studio, "Studio 4", ExampleLibrary.Studio);

        await ActAsync(host, verb, id: unidentified);

        Assert.Equal(
            $"PATCH movie/{host.Whisparr.SceneRow(Scene)["id"]}", Assert.Single(host.Whisparr.Writes).ToString());
    }

    // Whisparr would take the change or the search, and download a scene a person excluded.
    [Theory]
    [InlineData("monitor")]
    [InlineData("search")]
    public async Task AnExcludedSceneIsRefusedAndNothingIsWritten(string verb)
    {
        await using var host = await WhisparrSyncHost.StartReadyAsync(held: true, monitored: false);
        host.Whisparr.Excludes(Scene);

        var result = await ActAsync(host, verb);

        Assert.Equal(Refused(SceneRefusalKind.SceneIsExcluded), result);
        Assert.Empty(host.Whisparr.Writes);
    }

    // Neither list says anything about the scene when it was not read.
    [Theory]
    [InlineData("monitor", "studio/" + ExampleLibrary.Studio + "/works", Failure.Lost)]
    [InlineData("monitor", "studio/" + ExampleLibrary.Studio + "/works", Failure.TooLate)]
    [InlineData("monitor", "studio/" + ExampleLibrary.Studio + "/works", Failure.Error)]
    [InlineData("monitor", "studio/" + ExampleLibrary.Studio + "/works", Failure.CutShort)]
    [InlineData("monitor", "exclusions", Failure.Error)]
    [InlineData("unmonitor", "studio/" + ExampleLibrary.Studio + "/works", Failure.Lost)]
    [InlineData("search", "movie", Failure.Lost)]
    [InlineData("search", "movie", Failure.Error)]
    [InlineData("search", "exclusions", Failure.Error)]
    public async Task AReadThatDidNotArriveStopsTheAction(string verb, string route, Failure failure)
    {
        await using var host = await WhisparrSyncHost.StartReadyAsync(held: true, monitored: verb == "unmonitor");
        host.Whisparr.Answering = sent => sent.Is(HttpMethod.Get, route) ? AnswerOf(failure) : null;

        Assert.Equal(Refused(SceneRefusalKind.DidNotReachWhisparr), await ActAsync(host, verb));
        Assert.Empty(host.Whisparr.Writes);
    }

    [Theory]
    [InlineData("monitor", true, "PATCH", Failure.Lost, SceneRefusalKind.DidNotReachWhisparr)]
    [InlineData("monitor", true, "PATCH", Failure.Error, SceneRefusalKind.InstanceRefused)]
    [InlineData("monitor", false, "POST", Failure.Lost, SceneRefusalKind.DidNotReachWhisparr)]
    [InlineData("monitor", false, "POST", Failure.Error, SceneRefusalKind.InstanceRefused)]
    [InlineData("search", true, "POST", Failure.Lost, SceneRefusalKind.DidNotReachWhisparr)]
    [InlineData("search", true, "POST", Failure.Error, SceneRefusalKind.InstanceRefused)]
    public async Task AWriteThatWasNotTakenIsSentOnceAndSaysWhatHappened(
        string verb, bool held, string method, Failure failure, SceneRefusalKind expected)
    {
        await using var host = await WhisparrSyncHost.StartReadyAsync(held, monitored: false);
        host.Whisparr.Answering = sent => sent.Method.Method == method ? AnswerOf(failure) : null;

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
        host.Whisparr.AnsweringAfter = sent => AnswerTo(sent.Method != HttpMethod.Get, Failure.TooLong);

        Assert.Equal(
            new MissingSceneActionResult(MissingSceneState.Monitored, SceneRefusalKind.None, false),
            await ActAsync(host, "monitor"));
        Assert.Single(host.Whisparr.Writes);
    }

    [Theory]
    [InlineData(SceneRefusalKind.InstanceOffersNoQualityProfile)]
    [InlineData(SceneRefusalKind.InstanceOffersNoRootFolder)]
    [InlineData(SceneRefusalKind.NoRootFolderInThisLibraryPath, null, WhisparrDouble.RootFolder)]
    [InlineData(SceneRefusalKind.ChosenQualityProfileGone, "Best")]
    [InlineData(SceneRefusalKind.AnswerTooLargeToRead)]
    public async Task ASceneThatCannotBeAddedSaysWhatIsMissing(
        SceneRefusalKind refusal, string? goneQualityProfile = null, string? libraryPath = null)
    {
        await using var host = await WhisparrSyncHost.StartReadyAsync(held: false);
        switch (refusal)
        {
            case SceneRefusalKind.InstanceOffersNoQualityProfile:
                host.Whisparr.QualityProfiles.Clear();
                break;
            case SceneRefusalKind.InstanceOffersNoRootFolder:
                host.Whisparr.RootFolders.Clear();
                break;
            case SceneRefusalKind.NoRootFolderInThisLibraryPath:
                host.Whisparr.RootFolders[0]!["path"] = "/elsewhere";
                break;
            case SceneRefusalKind.ChosenQualityProfileGone:
                await host.ChooseProfileAsync(id: 99, name: goneQualityProfile!);
                break;
            case SceneRefusalKind.AnswerTooLargeToRead:
                host.Whisparr.Answering = sent
                    => sent.Is(HttpMethod.Get, "qualityprofile") ? AnswerOf(Failure.TooLong) : null;
                break;
        }

        var result = await ActAsync(host, "monitor");

        Assert.Equal(
            Refused(refusal) with { GoneQualityProfile = goneQualityProfile, LibraryPath = libraryPath }, result);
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
            verb == "search" ? [] : [MissingSceneState.Monitored],
            (await host.MissingPageAsync()).Cards.Select(card => card.State));
    }

    // Whisparr takes a command that names no scene it knows, and then searches for nothing.
    [Theory]
    [InlineData(true, MissingSceneState.Monitored)]
    [InlineData(false, MissingSceneState.Unmonitored)]
    public async Task ASearchNamesTheSceneByItsNumberInWhisparrAndIsReadBack(bool monitored, MissingSceneState state)
    {
        await using var host = await WhisparrSyncHost.StartReadyAsync(held: true, monitored);

        var result = await ActAsync(host, "search");

        Assert.Equal(new MissingSceneActionResult(state, SceneRefusalKind.None, SearchIsWithWhisparr: true), result);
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
            new MissingSceneActionResult(MissingSceneState.Monitored, SceneRefusalKind.None, SearchIsWithWhisparr: false),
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
            new MissingSceneActionResult(MissingSceneState.NotAdded, SceneRefusalKind.WhisparrHasNoEntryForScene, SearchIsWithWhisparr: false),
            await ActAsync(host, "search"));
        Assert.Empty(host.Whisparr.Writes);
    }

    [Fact]
    public async Task ASceneWhoseNumberInWhisparrIsNotReadIsNotSearchedFor()
    {
        await using var host = await WhisparrSyncHost.StartReadyAsync(held: true);
        host.Whisparr.SceneRow(Scene).Remove("id");

        Assert.Equal(Refused(SceneRefusalKind.InstanceRefused), await ActAsync(host, "search"));
        Assert.Empty(host.Whisparr.Writes);
    }

    // The root folder of an add is counted from the files of the studio, read as System, so a hidden
    // studio would still decide where the scene goes.
    [Theory]
    [InlineData("monitor")]
    [InlineData("unmonitor")]
    [InlineData("search")]
    public async Task ASceneOfAStudioCoveHidesFromTheCallerIsRefusedAndNothingIsSent(string verb)
    {
        await using var host = await WhisparrSyncHost.StartReadyAsync(held: true);
        host.Authorization.Denied.Add((EntityKinds.Studio, 1));
        host.Caller = WhisparrSyncHost.CallerHolding(Permissions.StudiosRead, Permissions.ExtensionsConfigure);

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

    private static MissingSceneActionResult Refused(SceneRefusalKind refusal)
        => new(MissingSceneState.StatusUnknown, refusal, SearchIsWithWhisparr: false);

    private static Task<MissingSceneActionResult> ActAsync(
        WhisparrSyncHost host, string verb, string kind = "studio", int id = 1)
        => host.PostAsync<MissingSceneActionResult>(Below(verb, kind, id));

    private static string Below(string verb, string kind = "studio", int id = 1)
        => $"entity/{kind}/{id}/missing/{Scene}/{verb}";
}
