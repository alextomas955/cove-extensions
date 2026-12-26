using System.Net;
using System.Text.Json.Nodes;
using WhisparrSync.Contracts;
using WhisparrSync.Tests.TestSupport;

namespace WhisparrSync.Tests.Whisparr;

// The scenes Whisparr was told not to acquire. A page reads the whole list, because Whisparr narrows it
// by one identifier at most. An action on one scene asks for that scene.
public sealed class SceneExclusionTests
{
    private static readonly string RecordedRow = RecordedRows()[0].ToJsonString();

    [Fact]
    public async Task OneSceneIsAskedForByItsStashIdAndTheRowsOwnIdIsRemoved()
    {
        await using var host = await StartAsync(ExampleLibrary.OwnedScene, "manual");

        var said = await host.PostAsync<SceneActionResult>("scene/1/remove-exclusion");

        Assert.Equal(SceneRefusalKind.None, said.Refusal);
        Assert.Equal(
            ["GET /api/v5/exclusions?stashId=" + ExampleLibrary.OwnedScene, "DELETE /api/v5/exclusions/7"],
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

        await host.PostAsync<SyncEnqueued>("sync/run", new { alsoMonitor = false });
        await host.RunJobsAsync();

        Assert.Equal(added, host.Whisparr.Writes.Any(AddsAScene));
    }

    // Read as no exclusion, the answer would let through the add that the exclusion is there to stop.
    [Theory]
    [InlineData(HttpStatusCode.NotFound, "[]")]
    [InlineData(HttpStatusCode.Unauthorized, "[]")]
    [InlineData(HttpStatusCode.InternalServerError, "[]")]
    [InlineData(HttpStatusCode.OK, "<!doctype html><html></html>")]
    public async Task NoSceneIsAddedWhereItsExclusionCouldNotBeRead(HttpStatusCode status, string answer)
    {
        await using var host = await StartAsync();
        AnswerWith(host, () => WhisparrDouble.Json(status, answer));

        var said = await host.PostAsync<SceneActionResult>("scene/1/add");

        Assert.Equal(SceneRefusalKind.DidNotReachWhisparr, said.Refusal);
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
        host.Whisparr.Exclusions.AddRange(Enumerable.Range(0, 5_000).Select(at => Excluded($"padding-{at}", "manual")));
        foreach (var row in recorded.TakeLast(40))
        {
            host.Whisparr.Holds(host.Whisparr.Knows(row["foreignId"]!.GetValue<string>(), ExampleLibrary.Studio));
        }

        host.Whisparr.Holds(host.Whisparr.Knows(ExampleLibrary.OtherScene, ExampleLibrary.Studio));

        var page = await ReadPageAsync(host);

        Assert.Equal((MissingRefusalKind.None, 40), (page.Refusal, page.ExcludedCount));
        Assert.Equal([ExampleLibrary.OtherScene], page.Cards.Select(card => card.ProviderSceneId));
        Assert.Equal(
            "/api/v5/exclusions",
            Assert.Single(host.Whisparr.Requests, AsksForExclusions).Address.PathAndQuery);
    }

    // The page says that the list was not read, and still shows the scene. A list cut short names some
    // of the scenes, and nothing is known of the rest.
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
        var whole = Excluded(ExampleLibrary.OwnedScene, "manual").ToJsonString();
        AnswerWith(host, () => WhisparrDouble.Json(status, answer ?? $"[{whole},{whole[..20]}"));

        var page = await ReadPageAsync(host);

        Assert.Equal((MissingRefusalKind.WhisparrExclusionsNotRead, 0), (page.Refusal, page.ExcludedCount));
        Assert.Single(page.Cards);
    }

    private static async Task<WhisparrSyncHost> StartAsync(string? excluded = null, string reason = "")
    {
        var host = await ExampleLibrary.StartAsync(held: false);
        if (excluded is not null)
        {
            host.Whisparr.Exclusions.Add(Excluded(excluded, reason));
        }

        host.Whisparr.Forget();
        return host;
    }

    private static JsonObject Excluded(string foreignId, string reason)
    {
        var row = JsonNode.Parse(RecordedRow)!.AsObject();
        row["id"] = 7;
        row["foreignId"] = foreignId;
        row["reason"] = reason;
        return row;
    }

    private static List<JsonObject> RecordedRows()
        => [.. JsonNode.Parse(ProbeFixtures.Read("whisparr-v5-5.0.0.320-exclusions.json"))!["response"]!
            .AsArray().Select(row => row!.DeepClone().AsObject())];

    private static void AnswerWith(WhisparrSyncHost host, Func<HttpResponseMessage> answer)
        => host.Whisparr.Answering = sent => AsksForExclusions(sent) ? answer() : null;

    private static Task<MissingPageView> ReadPageAsync(WhisparrSyncHost host)
        => host.GetAsync<MissingPageView>("entity/studio/1/missing");

    private static bool AsksForExclusions(SentRequest sent) => sent.Is(HttpMethod.Get, "exclusions");

    private static bool AddsAScene(SentRequest sent) => sent.Is(HttpMethod.Post, "movie");
}
