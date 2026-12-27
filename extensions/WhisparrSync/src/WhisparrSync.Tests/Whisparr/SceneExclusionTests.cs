using System.Net;
using System.Text.Json.Nodes;
using WhisparrSync.Contracts;
using WhisparrSync.Tests.TestSupport;

namespace WhisparrSync.Tests.Whisparr;

// The scenes Whisparr was told not to acquire. A page reads the whole list, because Whisparr narrows it
// by one identifier at most. An action on one scene asks for that scene.
public sealed class SceneExclusionTests
{
    [Fact]
    public async Task OneSceneIsAskedForByItsStashIdAndTheRowsOwnIdIsRemoved()
    {
        await using var host = await StartAsync(ExampleLibrary.OwnedScene, "manual");
        var row = host.Whisparr.Exclusions[0]["id"]!.GetValue<int>();

        var said = await host.PostAsync<SceneActionResult>("scene/1/remove-exclusion");

        Assert.Equal(RefusalKind.None, said.Refusal.Kind);
        Assert.Equal(
            ["GET /api/v5/exclusions?stashId=" + ExampleLibrary.OwnedScene, $"DELETE /api/v5/exclusions/{row}"],
            host.Whisparr.Requests.Where(sent => sent.Route.StartsWith("exclusions", StringComparison.Ordinal))
                .Select(sent => $"{sent.Method} {sent.Address.PathAndQuery}"));
    }

    // Whisparr writes the first two itself for a scene older than the date its studio or performer is
    // monitored from. The others are a person's choice, and an add would undo it.
    [Theory]
    [InlineData("studioAfterDate", true)]
    [InlineData("performerAfterDate", true)]
    [InlineData("manual", false)]
    [InlineData("duringDelete", false)]
    [InlineData("studioExclusion", false)]
    public async Task AddMyScenesLeavesOutOnlyAScenePersonallyExcluded(string reason, bool added)
    {
        await using var host = await StartAsync(ExampleLibrary.OwnedScene, reason);

        await host.SyncLibraryAsync();

        Assert.Equal(added, host.Whisparr.Writes.Any(AddsAScene));
    }

    // Read as no exclusion, the answer would let through the add that the exclusion is there to stop.
    [Theory]
    [InlineData(HttpStatusCode.NotFound, "[]")]
    [InlineData(HttpStatusCode.Unauthorized, "[]")]
    [InlineData(HttpStatusCode.InternalServerError, "[]")]
    [InlineData(HttpStatusCode.OK, "<!doctype html><html></html>")]
    [InlineData(HttpStatusCode.OK, """[{"id":"one","foreignId":"33333333-3333-4333-8333-333333333331"}]""")]
    public async Task NoSceneIsAddedWhereItsExclusionCouldNotBeRead(HttpStatusCode status, string answer)
    {
        await using var host = await StartAsync();
        AnswerWith(host, () => WhisparrDouble.Json(status, answer));

        var said = await host.PostAsync<SceneActionResult>("scene/1/add");

        Assert.Equal(RefusalKind.DidNotReachWhisparr, said.Refusal.Kind);
        Assert.DoesNotContain(host.Whisparr.Writes, AddsAScene);
    }

    // The list is the recorded one with more rows after it. The page takes out the scenes it names and
    // keeps the one it does not.
    [Fact]
    public async Task APageAsksForTheWholeListAndLeavesOutWhatItNames()
    {
        await using var host = await StartAsync();
        var recorded = RecordedRows();
        host.Whisparr.Exclusions.AddRange(recorded);
        for (var at = 0; at < 5_000; at++)
        {
            host.Whisparr.Excludes($"padding-{at}");
        }

        foreach (var row in recorded)
        {
            host.Whisparr.Holds(host.Whisparr.Knows(row["foreignId"]!.GetValue<string>(), ExampleLibrary.Studio));
        }

        host.Whisparr.Holds(host.Whisparr.Knows(ExampleLibrary.OtherScene, ExampleLibrary.Studio));

        var page = await host.MissingPageAsync();

        Assert.Equal((MissingRefusalKind.None, 40), (page.Refusal, page.ExcludedCount));
        Assert.Equal([ExampleLibrary.OtherScene], page.Cards.Select(card => card.ProviderSceneId));
        Assert.Equal(
            "/api/v5/exclusions",
            Assert.Single(host.Whisparr.Requests, AsksForExclusions).Address.PathAndQuery);
    }

    [Fact]
    public async Task ARowThatNamesNoSceneDoesNotHideTheExclusionsAfterIt()
    {
        await using var host = await StartAsync();
        host.Whisparr.Holds(host.Whisparr.Knows(ExampleLibrary.OtherScene, ExampleLibrary.Studio));
        var odd = host.Whisparr.Excludes(ExampleLibrary.OwnedScene);
        odd["id"] = "one";
        odd["foreignId"] = 7;
        host.Whisparr.Excludes(ExampleLibrary.OtherScene);

        var page = await host.MissingPageAsync();

        Assert.Equal((MissingRefusalKind.None, 1), (page.Refusal, page.ExcludedCount));
    }

    // The page says that the list was not read, and the excluded scene is back in it and in the count. A
    // list cut short names some of the scenes, and nothing is known of the rest.
    [Theory]
    [InlineData(HttpStatusCode.NotFound, "[]")]
    [InlineData(HttpStatusCode.InternalServerError, "[]")]
    [InlineData(HttpStatusCode.Unauthorized, "[]")]
    [InlineData(HttpStatusCode.OK, "<!doctype html><html></html>")]
    [InlineData(HttpStatusCode.OK, null)]
    public async Task APageSaysSoWhereTheListWasNotReadToItsEnd(HttpStatusCode status, string? answer)
    {
        await using var host = await StartAsync();
        host.Whisparr.Holds(host.Whisparr.Knows(ExampleLibrary.OtherScene, ExampleLibrary.Studio));
        var whole = host.Whisparr.Excludes(ExampleLibrary.OtherScene).ToJsonString();
        AnswerWith(host, () => WhisparrDouble.Json(status, answer ?? $"[{whole},{whole[..20]}"));

        var page = await host.MissingPageAsync();

        Assert.Equal((MissingRefusalKind.WhisparrExclusionsNotRead, 0), (page.Refusal, page.ExcludedCount));
        Assert.Single(page.Cards);
        Assert.Equal(1, (await host.GetAsync<MissingCountView>("entity/studio/1/missing/count")).Count);
    }

    private static async Task<WhisparrSyncHost> StartAsync(string? excluded = null, string reason = "")
    {
        var host = await ExampleLibrary.StartAsync(held: false);
        if (excluded is not null)
        {
            host.Whisparr.Excludes(excluded, reason);
        }

        host.Whisparr.Forget();
        return host;
    }

    private static List<JsonObject> RecordedRows()
        => [.. JsonNode.Parse(ProbeFixtures.Read("whisparr-v5-5.0.0.320-exclusions.json"))!["response"]!
            .AsArray().Select(row => row!.DeepClone().AsObject())];

    private static void AnswerWith(WhisparrSyncHost host, Func<HttpResponseMessage> answer)
        => host.Whisparr.Answering = sent => AsksForExclusions(sent) ? answer() : null;

    private static bool AsksForExclusions(SentRequest sent) => sent.Is(HttpMethod.Get, "exclusions");

    private static bool AddsAScene(SentRequest sent) => sent.Is(HttpMethod.Post, "movie");
}
