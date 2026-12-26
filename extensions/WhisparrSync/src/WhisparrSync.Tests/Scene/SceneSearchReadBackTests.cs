using System.Net;
using System.Text.Json.Nodes;
using WhisparrSync.Contracts;
using WhisparrSync.Tests.TestSupport;
using WhisparrSync.Whisparr;

namespace WhisparrSync.Tests.Scene;

// Whisparr answers a search with the command it made. Cove asks for that command once, and only that
// answer lets it say that Whisparr has the search. The scene tab and the Missing tab both send one.
public sealed class SceneSearchReadBackTests
{
    private const string InTheSceneTab = "scene/1/search";

    private const string InTheMissingTab = "entity/studio/1/missing/" + ExampleLibrary.OwnedScene + "/search";

    // Whisparr runs a search that is asked for by its API for a scene it does not monitor too. How far
    // the command has come says nothing about whether Whisparr has it.
    [Theory]
    [InlineData(true, "queued")]
    [InlineData(false, "completed")]
    [InlineData(true, "failed")]
    public async Task ASearchNamesTheSceneAndIsConfirmedByOneReadOfItsOwnCommand(bool monitored, string status)
    {
        await using var host = await ExampleLibrary.StartAsync(held: true, monitored);
        host.Whisparr.Answering = sent =>
        {
            if (ReadsACommand(sent))
            {
                host.Whisparr.Commands[^1]["status"] = status;
            }

            return null;
        };
        host.Whisparr.Forget();

        var said = await host.PostAsync<SceneActionResult>(InTheSceneTab);

        Assert.Equal(new SceneActionResult(SceneRefusalKind.None, SearchIsWithWhisparr: true), said);
        var search = Assert.Single(host.Whisparr.Writes);
        Assert.Equal(("POST command", "MoviesSearch"), (search.ToString(), search.Json!["name"]!.GetValue<string>()));
        Assert.Equal(
            [host.Whisparr.Scenes[0]["id"]!.GetValue<int>()],
            search.Json["movieIds"]!.AsArray().Select(id => id!.GetValue<int>()));
        Assert.Equal(
            $"command/{host.Whisparr.Commands[^1]["id"]}", Assert.Single(host.Whisparr.Requests, ReadsACommand).Route);
    }

    // Without an id there is nothing to ask for, so the search is not taken as accepted.
    [Theory]
    [InlineData(201, """{"name":"MoviesSearch","status":"queued"}""")]
    [InlineData(201, """{"id":"8123","name":"MoviesSearch"}""")]
    [InlineData(201, """{"id":""")]
    [InlineData(201, "")]
    [InlineData(400, """{"id":8123,"name":"MoviesSearch"}""")]
    public async Task ASearchAnsweredWithNoCommandIsRefusedAndNothingIsAskedAfterIt(int status, string body)
    {
        await using var host = await ExampleLibrary.StartAsync(held: true);
        AnswerTheSearchWith(host, status, body);

        var scene = await host.PostAsync<SceneActionResult>(InTheSceneTab);
        var missing = await host.PostAsync<MissingSceneActionResult>(InTheMissingTab);

        Assert.Equal(new SceneActionResult(SceneRefusalKind.InstanceRefused, SearchIsWithWhisparr: false), scene);
        Assert.Equal(MissingSceneActionRefusal.InstanceRefused, missing.Refusal);
        Assert.DoesNotContain(host.Whisparr.Requests, ReadsACommand);
    }

    // The status arrived, and only the body is longer than Cove reads.
    [Theory]
    [InlineData(201, SceneRefusalKind.None)]
    [InlineData(400, SceneRefusalKind.InstanceRefused)]
    public async Task ASearchAnsweredWithTooLongABodyIsRefusedOnlyWhereItsStatusSaysSo(
        int status, SceneRefusalKind refusal)
    {
        await using var host = await ExampleLibrary.StartAsync(held: true);
        AnswerTheSearchWith(
            host, status, new JsonObject { ["id"] = 1, ["name"] = new string('s', (int)WhisparrTransport.MaxResponseBytes) }
                .ToJsonString());

        var said = await host.PostAsync<SceneActionResult>(InTheSceneTab);

        Assert.Equal(new SceneActionResult(refusal, SearchIsWithWhisparr: false), said);
        Assert.DoesNotContain(host.Whisparr.Requests, ReadsACommand);
    }

    [Theory]
    [InlineData(200, """{"id":99999,"name":"MoviesSearch","status":"queued"}""")]
    [InlineData(200, """{"name":"MoviesSearch"}""")]
    [InlineData(200, "")]
    [InlineData(404, "")]
    [InlineData(0, "")]
    public async Task ASearchWhoseCommandIsNotReadBackIsAcceptedAndNotConfirmed(int status, string body)
    {
        await using var host = await ExampleLibrary.StartAsync(held: true);
        host.Whisparr.Answering = sent =>
        {
            if (!ReadsACommand(sent))
            {
                return null;
            }

            return status == 0
                ? throw new HttpRequestException("The connection was lost.")
                : WhisparrDouble.Json((HttpStatusCode)status, body);
        };

        var scene = await host.PostAsync<SceneActionResult>(InTheSceneTab);
        var missing = await host.PostAsync<MissingSceneActionResult>(InTheMissingTab);

        Assert.Equal(new SceneActionResult(SceneRefusalKind.None, SearchIsWithWhisparr: false), scene);
        Assert.Equal(
            new MissingSceneActionResult(MissingSceneState.Monitored, MissingSceneActionRefusal.SearchNotConfirmed),
            missing);
    }

    [Fact]
    public async Task TheMissingTabConfirmsItsSearchTheSameWay()
    {
        await using var host = await ExampleLibrary.StartAsync(held: true);

        var said = await host.PostAsync<MissingSceneActionResult>(InTheMissingTab);

        Assert.Equal(
            new MissingSceneActionResult(MissingSceneState.Monitored, MissingSceneActionRefusal.None), said);
        Assert.Equal(
            $"command/{host.Whisparr.Commands[^1]["id"]}", Assert.Single(host.Whisparr.Requests, ReadsACommand).Route);
    }

    private static void AnswerTheSearchWith(WhisparrSyncHost host, int status, string body)
        => host.Whisparr.Answering = sent => sent.Is(HttpMethod.Post, "command")
            ? WhisparrDouble.Json((HttpStatusCode)status, body)
            : null;

    private static bool ReadsACommand(SentRequest sent)
        => sent.Method == HttpMethod.Get && sent.Route.StartsWith("command/", StringComparison.Ordinal);
}
