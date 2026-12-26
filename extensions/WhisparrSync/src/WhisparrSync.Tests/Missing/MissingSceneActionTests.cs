using System.Net;
using System.Net.Http.Json;
using System.Text.Json.Nodes;
using Cove.Core.Auth;
using Cove.Core.Entities;
using WhisparrSync.Contracts;
using WhisparrSync.Options;
using WhisparrSync.Tests.TestSupport;
using WhisparrSync.Whisparr;

namespace WhisparrSync.Tests.Missing;

// What a card on the Missing tab does to its one scene. Whisparr has a row for the scene, which is
// changed, or it has none, and then only monitoring adds it.
public sealed class MissingSceneActionTests
{
    private const string Scene = ExampleLibrary.OtherScene;

    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    [Theory]
    [InlineData("studio", "monitor", MissingSceneState.Monitored)]
    [InlineData("studio", "unmonitor", MissingSceneState.Unmonitored)]
    [InlineData("performer", "monitor", MissingSceneState.Monitored)]
    public async Task ASceneWhisparrHasIsChangedInItsOwnRowAndNothingElseIsWritten(
        string kind, string verb, MissingSceneState expected)
    {
        await using var host = await StartAsync(held: true, monitored: verb == "unmonitor");

        var result = await ActAsync(host, verb, kind);

        Assert.Equal(new MissingSceneActionResult(expected, MissingSceneActionRefusal.None), result);
        var row = RowIn(host);
        Assert.Equal($"PATCH movie/{row["id"]}", Assert.Single(host.Whisparr.Writes).ToString());
        Assert.Equal(verb == "monitor", row["monitored"]!.GetValue<bool>());
    }

    // Whisparr turns down an add of a scene it has, so a press decided from the list the tab was drawn
    // from would leave the scene as it is.
    [Fact]
    public async Task ASceneWhisparrGainedSinceTheTabWasDrawnIsChangedAndNotAdded()
    {
        await using var host = await StartAsync(held: false);
        host.Whisparr.HoldsStudio(ExampleLibrary.Studio);
        await PageAsync(host);
        host.Whisparr.Holds(host.Whisparr.Knows(Scene, ExampleLibrary.Studio), monitored: false);

        await ActAsync(host, "monitor");

        Assert.Equal(HttpMethod.Patch, Assert.Single(host.Whisparr.Writes).Method);
        Assert.True(RowIn(host)["monitored"]!.GetValue<bool>());
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public async Task ASceneWhisparrDoesNotHaveIsAddedOnceAndIsNotSearchedFor(bool holdsTheStudio)
    {
        await using var host = await StartAsync(held: false);
        if (holdsTheStudio)
        {
            host.Whisparr.HoldsStudio(ExampleLibrary.Studio);
        }

        var result = await ActAsync(host, "monitor");

        Assert.Equal(new MissingSceneActionResult(MissingSceneState.Monitored, MissingSceneActionRefusal.None), result);
        var added = Assert.Single(host.Whisparr.Writes);
        Assert.Equal(("POST movie", Scene), (added.ToString(), added.Json!["foreignId"]!.GetValue<string>()));
        Assert.False(added.Json!["addOptions"]!["searchForMovie"]!.GetValue<bool>());
        Assert.True(RowIn(host)["monitored"]!.GetValue<bool>());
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

        Assert.Equal("/config/more", RowIn(host)["rootFolderPath"]!.GetValue<string>());
    }

    // Whisparr excludes the scene as it turns the first add down, and takes the second one.
    [Fact]
    public async Task ASceneOlderThanTheDateItsStudioIsMonitoredFromIsAddedAllTheSame()
    {
        await using var host = await StartAsync(held: false);
        host.Whisparr.HoldsStudio(ExampleLibrary.Studio)["afterDate"] = "2024-01-01";

        var result = await ActAsync(host, "monitor");

        Assert.Equal(MissingSceneState.Monitored, result.State);
        Assert.Equal(Scene, RowIn(host)["foreignId"]!.GetValue<string>());
        Assert.Empty(host.Whisparr.Exclusions);
    }

    // Adding it would make the entry the reader does not want.
    [Fact]
    public async Task ASceneWhisparrDoesNotHaveIsNotAddedToUnmonitorIt()
    {
        await using var host = await StartAsync(held: false);
        host.Whisparr.HoldsStudio(ExampleLibrary.Studio);

        var result = await ActAsync(host, "unmonitor");

        Assert.Equal(new MissingSceneActionResult(MissingSceneState.NotAdded, MissingSceneActionRefusal.None), result);
        Assert.Empty(host.Whisparr.Writes);
    }

    [Theory]
    [InlineData("monitor")]
    [InlineData("unmonitor")]
    public async Task ASceneOfAStudioFoundByItsNameIsChangedInItsRow(string verb)
    {
        await using var host = await StartAsync(held: true, monitored: verb == "unmonitor");
        var unidentified = await host.Library.StudioAsync();
        host.Whisparr.ProvidersKnow(WhisparrEntityKind.Studio, "Studio 4", ExampleLibrary.Studio);

        await ActAsync(host, verb, id: unidentified);

        Assert.Equal($"PATCH movie/{RowIn(host)["id"]}", Assert.Single(host.Whisparr.Writes).ToString());
    }

    // Whisparr would take the change or the search, and download a scene a person excluded.
    [Theory]
    [InlineData("monitor")]
    [InlineData("search")]
    public async Task AnExcludedSceneIsRefusedAndNothingIsWritten(string verb)
    {
        await using var host = await StartAsync(held: true, monitored: false);
        host.Whisparr.Exclusions.Add(new() { ["id"] = 57, ["foreignId"] = Scene, ["reason"] = "manual" });

        var result = await ActAsync(host, verb);

        Assert.Equal(Refused(MissingSceneActionRefusal.SceneIsExcluded), result);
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
        await using var host = await StartAsync(held: true, monitored: verb == "unmonitor");
        host.Whisparr.Answering = sent => sent.Is(HttpMethod.Get, route) ? AnswerOf(failure) : null;

        Assert.Equal(Refused(MissingSceneActionRefusal.DidNotReachWhisparr), await ActAsync(host, verb));
        Assert.Empty(host.Whisparr.Writes);
    }

    [Theory]
    [InlineData("monitor", true, "PATCH", Failure.Lost, MissingSceneActionRefusal.DidNotReachWhisparr)]
    [InlineData("monitor", true, "PATCH", Failure.Error, MissingSceneActionRefusal.InstanceRefused)]
    [InlineData("monitor", true, "PATCH", Failure.TooLong, MissingSceneActionRefusal.AnswerTooLargeToRead)]
    [InlineData("monitor", false, "POST", Failure.Lost, MissingSceneActionRefusal.DidNotReachWhisparr)]
    [InlineData("monitor", false, "POST", Failure.Error, MissingSceneActionRefusal.InstanceRefused)]
    [InlineData("monitor", false, "POST", Failure.TooLong, MissingSceneActionRefusal.AnswerTooLargeToRead)]
    [InlineData("search", true, "POST", Failure.Lost, MissingSceneActionRefusal.DidNotReachWhisparr)]
    [InlineData("search", true, "POST", Failure.Error, MissingSceneActionRefusal.InstanceRefused)]
    public async Task AWriteThatWasNotTakenIsSentOnceAndSaysWhatHappened(
        string verb, bool held, string method, Failure failure, MissingSceneActionRefusal expected)
    {
        await using var host = await StartAsync(held, monitored: false);
        host.Whisparr.Answering = sent => sent.Method.Method == method ? AnswerOf(failure) : null;

        Assert.Equal(Refused(expected), await ActAsync(host, verb));
        Assert.Single(host.Whisparr.Writes);
    }

    [Theory]
    [InlineData(MissingSceneActionRefusal.InstanceOffersNoQualityProfile)]
    [InlineData(MissingSceneActionRefusal.InstanceOffersNoRootFolder)]
    [InlineData(MissingSceneActionRefusal.NoRootFolderInThisLibraryPath, null, WhisparrDouble.RootFolder)]
    [InlineData(MissingSceneActionRefusal.ChosenQualityProfileGone, "Best")]
    [InlineData(MissingSceneActionRefusal.AnswerTooLargeToRead)]
    public async Task ASceneThatCannotBeAddedSaysWhatIsMissing(
        MissingSceneActionRefusal refusal, string? goneChoice = null, string? libraryPath = null)
    {
        await using var host = await StartAsync(held: false);
        switch (refusal)
        {
            case MissingSceneActionRefusal.InstanceOffersNoQualityProfile:
                host.Whisparr.QualityProfiles.Clear();
                break;
            case MissingSceneActionRefusal.InstanceOffersNoRootFolder:
                host.Whisparr.RootFolders.Clear();
                break;
            case MissingSceneActionRefusal.NoRootFolderInThisLibraryPath:
                host.Whisparr.RootFolders[0]!["path"] = "/elsewhere";
                break;
            case MissingSceneActionRefusal.ChosenQualityProfileGone:
                var options = await host.StoredOptionsAsync();
                var chosen = new ChosenAddValues
                {
                    Address = WhisparrDouble.Address,
                    QualityProfile = new ChosenQualityProfile { Id = 99, Name = goneChoice! },
                };
                await host.StoreOptionsAsync(
                    options with { Connection = options.Connection! with { ChosenAddValues = chosen } });
                break;
            case MissingSceneActionRefusal.AnswerTooLargeToRead:
                host.Whisparr.Answering = sent
                    => sent.Is(HttpMethod.Get, "qualityprofile") ? AnswerOf(Failure.TooLong) : null;
                break;
        }

        var result = await ActAsync(host, "monitor");

        Assert.Equal(
            new MissingSceneActionResult(MissingSceneState.StatusUnknown, refusal, goneChoice, libraryPath), result);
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
        await using var host = await StartAsync(held, monitored: false);
        host.Whisparr.HoldsStudio(ExampleLibrary.Studio);
        Assert.Equal(held ? 1 : 0, (await PageAsync(host)).Cards.Count);
        host.Whisparr.AnsweringAfter = sent => AnswerTo(sent.Method != HttpMethod.Get, Failure.Lost);
        if (verb == "search")
        {
            host.Whisparr.Scenes.Remove(RowIn(host));
        }

        await ActAsync(host, verb);

        Assert.Equal(
            verb == "search" ? [] : [MissingSceneState.Monitored],
            (await PageAsync(host)).Cards.Select(card => card.State));
    }

    // Whisparr takes a command that names no scene it knows, and then searches for nothing.
    [Theory]
    [InlineData(true, MissingSceneState.Monitored)]
    [InlineData(false, MissingSceneState.Unmonitored)]
    public async Task ASearchNamesTheSceneByItsNumberInWhisparrAndIsReadBack(bool monitored, MissingSceneState state)
    {
        await using var host = await StartAsync(held: true, monitored);

        var result = await ActAsync(host, "search");

        Assert.Equal(new MissingSceneActionResult(state, MissingSceneActionRefusal.None), result);
        var command = Assert.Single(host.Whisparr.Writes);
        Assert.Equal(("POST command", "MoviesSearch"), (command.ToString(), command.Json!["name"]!.GetValue<string>()));
        Assert.Equal(
            [RowIn(host)["id"]!.GetValue<int>()],
            command.Json["movieIds"]!.AsArray().Select(id => id!.GetValue<int>()));
        Assert.Equal($"GET command/{host.Whisparr.Commands[^1]["id"]}", host.Whisparr.Requests[^1].ToString());
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public async Task ASearchWhisparrTookThatCannotBeReadBackIsNotConfirmed(bool answerTooLong)
    {
        await using var host = await StartAsync(held: true);
        host.Whisparr.AnsweringAfter = sent => answerTooLong
            ? AnswerTo(sent.Is(HttpMethod.Post, "command"), Failure.TooLong)
            : AnswerTo(sent.Route.StartsWith("command/", StringComparison.Ordinal), Failure.Error);

        Assert.Equal(
            new MissingSceneActionResult(MissingSceneState.Monitored, MissingSceneActionRefusal.SearchNotConfirmed),
            await ActAsync(host, "search"));
    }

    // Whisparr answers a scene it does not have with an empty list, and an address it does not know
    // with a 404.
    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task ASearchForASceneWhisparrDoesNotHaveSaysSo(bool notFound)
    {
        await using var host = await StartAsync(held: false);
        host.Whisparr.Answering = sent => notFound && sent.Is(HttpMethod.Get, "movie")
            ? WhisparrDouble.Json(HttpStatusCode.NotFound, "{}")
            : null;

        Assert.Equal(
            new MissingSceneActionResult(MissingSceneState.NotAdded, MissingSceneActionRefusal.WhisparrHasNoEntryForScene),
            await ActAsync(host, "search"));
        Assert.Empty(host.Whisparr.Writes);
    }

    [Fact]
    public async Task ASceneWhoseNumberInWhisparrIsNotReadIsNotSearchedFor()
    {
        await using var host = await StartAsync(held: true);
        RowIn(host).Remove("id");

        Assert.Equal(Refused(MissingSceneActionRefusal.InstanceRefused), await ActAsync(host, "search"));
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
        await using var host = await StartAsync(held: true);
        host.Authorization.Denying(EntityKinds.Studio, 1);
        host.Caller = WhisparrSyncHost.CallerHolding(Permissions.StudiosRead, Permissions.ExtensionsConfigure);

        Assert.Equal(HttpStatusCode.Forbidden, (await PostAsync(host, Below(verb))).StatusCode);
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
        await using var host = await StartAsync(held: true);

        var answered = await PostAsync(host, below ?? $"entity/studio/1/missing/{new string('a', 129)}/monitor");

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
            Failure.Lost => throw new HttpRequestException("The connection was lost."),
            Failure.TooLate => throw new TaskCanceledException("No answer in time.", new TimeoutException()),
            Failure.CutShort => WhisparrDouble.CutShort(),
            Failure.TooLong => WhisparrDouble.Json(
                HttpStatusCode.OK, new string(' ', (int)WhisparrTransport.MaxResponseBytes + 1)),
            _ => WhisparrDouble.Json(HttpStatusCode.InternalServerError, "{}"),
        };

    // The setup is read once before, so what a case sees sent is what the action sent.
    private static async Task<WhisparrSyncHost> StartAsync(bool held, bool monitored = true)
    {
        var host = await ExampleLibrary.StartAsync(held, monitored);
        Assert.True((await host.GetAsync<SetupCheckView>("setup")).Ready);
        host.Whisparr.Forget();
        return host;
    }

    private static MissingSceneActionResult Refused(MissingSceneActionRefusal refusal)
        => new(MissingSceneState.StatusUnknown, refusal);

    private static JsonObject RowIn(WhisparrSyncHost host)
        => host.Whisparr.Scenes.Single(row => row["foreignId"]!.GetValue<string>() == Scene);

    private static Task<MissingPageView> PageAsync(WhisparrSyncHost host)
        => host.GetAsync<MissingPageView>("entity/studio/1/missing");

    private static Task<MissingSceneActionResult> ActAsync(
        WhisparrSyncHost host, string verb, string kind = "studio", int id = 1)
        => host.PostAsync<MissingSceneActionResult>(Below(verb, kind, id));

    private static Task<HttpResponseMessage> PostAsync(WhisparrSyncHost host, string below)
        => host.Http.PostAsJsonAsync(host.Route(below), new { }, Ct);

    private static string Below(string verb, string kind = "studio", int id = 1)
        => $"entity/{kind}/{id}/missing/{Scene}/{verb}";
}
