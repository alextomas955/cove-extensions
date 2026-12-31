using System.Net;
using System.Text.Json.Nodes;
using WhisparrSync.Contracts;
using WhisparrSync.Tests.TestSupport;
using WhisparrSync.Whisparr;

namespace WhisparrSync.Tests.Scene;

public sealed class SceneSearchTests
{
    private const string InTheSceneTab = "scene/1/search";

    // Whisparr runs a search that is asked for by its API for a scene it does not monitor too.
    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public async Task ASearchNamesTheSceneAndAsksNothingAfterIt(bool monitored)
    {
        await using var host = await ExampleLibrary.StartAsync(held: true, monitored);
        host.Whisparr.Forget();

        var said = await host.PostAsync<SceneActionResult>(InTheSceneTab);

        Assert.Equal(new SceneActionResult(RefusalKind.None), said);
        var search = Assert.Single(host.Whisparr.Writes);
        Assert.Equal(("POST command", "MoviesSearch"), (search.ToString(), search.Json!["name"]!.GetValue<string>()));
        Assert.Equal(
            [host.Whisparr.Scenes[0]["id"]!.GetValue<int>()],
            search.Json["movieIds"]!.AsArray().Select(id => id!.GetValue<int>()));
        Assert.Same(search, host.Whisparr.Requests[^1]);
    }

    [Theory]
    [InlineData(400, RefusalKind.InstanceRefused)]
    [InlineData(503, RefusalKind.InstanceRefused)]
    [InlineData(0, RefusalKind.DidNotReachWhisparr)]
    public async Task ASearchThatWhisparrDidNotTakeIsRefused(int status, RefusalKind refusal)
    {
        await using var host = await ExampleLibrary.StartAsync(held: true);
        AnswerTheSearchWith(host, status, "{}");

        Assert.Equal(new SceneActionResult(refusal), await host.PostAsync<SceneActionResult>(InTheSceneTab));
    }

    // The status arrived, and only the body is longer than Cove reads.
    [Fact]
    public async Task ASearchThatWhisparrTookWithTooLongABodyIsNotRefused()
    {
        await using var host = await ExampleLibrary.StartAsync(held: true);
        AnswerTheSearchWith(
            host, 201, new JsonObject { ["name"] = new string('s', (int)WhisparrTransport.MaxResponseBytes) }.ToJsonString());

        Assert.Equal(
            new SceneActionResult(RefusalKind.None), await host.PostAsync<SceneActionResult>(InTheSceneTab));
    }

    private static void AnswerTheSearchWith(WhisparrSyncHost host, int status, string body)
        => host.Whisparr.Answering = sent => (sent.Is(HttpMethod.Post, "command"), status) switch
        {
            (false, _) => null,
            (_, 0) => WhisparrDouble.Lost(),
            _ => WhisparrDouble.Json((HttpStatusCode)status, body),
        };
}
