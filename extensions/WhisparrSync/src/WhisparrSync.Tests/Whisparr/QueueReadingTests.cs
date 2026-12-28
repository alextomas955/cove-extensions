using System.Net;
using System.Text.Json.Nodes;
using WhisparrSync.Contracts;
using WhisparrSync.Tests.TestSupport;
using WhisparrSync.Whisparr;

namespace WhisparrSync.Tests.Whisparr;

public sealed class QueueReadingTests
{
    // Whisparr takes several scenes as one key each, and refuses them joined with commas.
    [Fact]
    public async Task APageAsksTheQueueOnceForTheScenesItShowsAndSaysWhatEachIsDoing()
    {
        const string Third = "33333333-3333-4333-8333-333333333333";
        await using var host = await ExampleLibrary.StartAsync(held: true);
        host.Whisparr.Holds(host.Whisparr.Knows(Third, ExampleLibrary.Studio, date: "2019-01-01"));
        var scenes = host.Whisparr.Scenes.Skip(1).Select(scene => scene["id"]!.GetValue<int>()).ToArray();
        host.Whisparr.Queue.Add(new JsonObject
        {
            ["movieId"] = scenes[1],
            ["status"] = "downloading",
            ["size"] = 1000,
            ["sizeleft"] = 550,
        });

        var page = await host.MissingPageAsync();

        Assert.Equal(
            $"/api/v5/queue?page=1&pageSize=200&movieIds={scenes[0]}&movieIds={scenes[1]}",
            Assert.Single(host.Whisparr.Requests, AsksTheQueue).Address.PathAndQuery);
        Assert.Equal(
            [null, new SceneDownload(SceneDownloadStage.Downloading, 45)],
            page.Cards.Select(card => card.Download));
    }

    [Fact]
    public async Task APageWithNoSceneDoesNotAskTheQueue()
    {
        await using var host = await ExampleLibrary.StartAsync(held: true);
        host.Whisparr.Scenes.RemoveAt(1);

        Assert.Empty((await host.MissingPageAsync()).Cards);

        Assert.DoesNotContain(host.Whisparr.Requests, AsksTheQueue);
    }

    // Read as an empty queue, the answer would state that nothing is downloading. The log says that it
    // was not read, and the rest of the page stands.
    [Theory]
    [InlineData(HttpStatusCode.OK, "[]")]
    [InlineData(HttpStatusCode.InternalServerError, """{"records":[]}""")]
    public async Task AnAnswerThatIsNoQueueIsLoggedAndLeavesThePageStanding(HttpStatusCode status, string answer)
    {
        await using var host = await ExampleLibrary.StartAsync(held: true);
        host.Whisparr.Answering = sent => AsksTheQueue(sent) ? WhisparrDouble.Json(status, answer) : null;
        var logged = host.Log.Lines.Count;

        var page = await host.MissingPageAsync();

        Assert.Null(Assert.Single(page.Cards).Download);
        Assert.Contains("queue", Assert.Single(host.Log.Lines.Skip(logged)).Message, StringComparison.Ordinal);
    }

    [Theory]
    [InlineData("""{"movieId":31,"status":"downloading","trackedDownloadStatus":"ok","trackedDownloadState":"downloading","size":1000,"sizeleft":550}""", SceneDownloadStage.Downloading, 45)]
    [InlineData("""{"movieId":31,"status":"paused","trackedDownloadStatus":"ok","trackedDownloadState":"downloading","size":1000,"sizeleft":100}""", SceneDownloadStage.Paused, 90)]
    [InlineData("""{"movieId":31,"status":"downloading","trackedDownloadStatus":"ok","trackedDownloadState":"downloading","size":0,"sizeleft":0}""", SceneDownloadStage.Downloading, null)]
    [InlineData("""{"movieId":31,"status":"queued","trackedDownloadStatus":"ok","trackedDownloadState":"downloading","size":1000,"sizeleft":1000}""", SceneDownloadStage.Queued, null)]
    [InlineData("""{"movieId":31,"status":"delay","size":1000,"sizeleft":1000}""", SceneDownloadStage.Pending, null)]
    [InlineData("""{"movieId":31,"status":"downloadClientUnavailable","size":1000,"sizeleft":1000}""", SceneDownloadStage.Pending, null)]
    [InlineData("""{"movieId":31,"status":"completed","trackedDownloadStatus":"ok","trackedDownloadState":"importPending","size":1000,"sizeleft":0}""", SceneDownloadStage.WaitingToImport, null)]
    [InlineData("""{"movieId":31,"status":"completed","trackedDownloadStatus":"ok","trackedDownloadState":"importing","size":1000,"sizeleft":0}""", SceneDownloadStage.Importing, null)]
    [InlineData("""{"movieId":31,"status":"completed","trackedDownloadStatus":"warning","trackedDownloadState":"importBlocked","size":1000,"sizeleft":0}""", SceneDownloadStage.ImportBlocked, null)]
    [InlineData("""{"movieId":31,"status":"completed","trackedDownloadStatus":"warning","trackedDownloadState":"downloading","size":1000,"sizeleft":0}""", SceneDownloadStage.ImportBlocked, null)]
    [InlineData("""{"movieId":31,"status":"completed","trackedDownloadStatus":"warning","trackedDownloadState":"importPending","size":1000,"sizeleft":0}""", SceneDownloadStage.ImportBlocked, null)]
    [InlineData("""{"movieId":31,"status":"completed","trackedDownloadStatus":"warning","trackedDownloadState":"importing","size":1000,"sizeleft":0}""", SceneDownloadStage.Importing, null)]
    [InlineData("""{"movieId":31,"status":"completed","trackedDownloadStatus":"ok","trackedDownloadState":"imported","size":1000,"sizeleft":0}""", SceneDownloadStage.Downloaded, null)]
    [InlineData("""{"movieId":31,"status":"completed","trackedDownloadStatus":"error","trackedDownloadState":"importPending","size":1000,"sizeleft":0}""", SceneDownloadStage.ImportFailed, null)]
    [InlineData("""{"movieId":31,"status":"warning","trackedDownloadStatus":"error","trackedDownloadState":"downloading","size":1000,"sizeleft":500}""", SceneDownloadStage.DownloadFailed, null)]
    [InlineData("""{"movieId":31,"status":"failed","trackedDownloadStatus":"ok","trackedDownloadState":"failed","size":1000,"sizeleft":500}""", SceneDownloadStage.DownloadFailed, null)]
    [InlineData("""{"movieId":31,"status":"warning","trackedDownloadStatus":"warning","trackedDownloadState":"downloading","size":1000,"sizeleft":500}""", SceneDownloadStage.Warning, null)]
    public void EachRowReadsTheStageWhisparrsOwnQueueShowsForIt(string row, SceneDownloadStage stage, int? percent)
        => Assert.Equal(
            new SceneDownload(stage, percent),
            QueueProjector.ByScene($$"""{"records":[{{row}}]}""", [31])![31]);

    [Theory]
    [InlineData(
        """{"movieId":31,"status":"completed","trackedDownloadStatus":"warning","trackedDownloadState":"importBlocked","statusMessages":[{"title":"One or more movies expected in this release were not imported or missing","messages":[]},{"title":"scene.mkv","messages":["Failed to import movie due to permission issues.","Access to the path '/media/x' is denied."]}],"errorMessage":"not this one"}""",
        SceneDownloadStage.ImportBlocked,
        "Failed to import movie due to permission issues. Access to the path '/media/x' is denied.")]
    [InlineData(
        """{"movieId":31,"status":"completed","trackedDownloadStatus":"error","trackedDownloadState":"importPending","statusMessages":[{"title":"scene.mkv","messages":["Not enough free space"]}]}""",
        SceneDownloadStage.ImportFailed,
        "Not enough free space")]
    [InlineData(
        """{"movieId":31,"status":"warning","trackedDownloadStatus":"ok","statusMessages":[],"errorMessage":"The download is stalled with no connections"}""",
        SceneDownloadStage.Warning,
        "The download is stalled with no connections")]
    [InlineData(
        """{"movieId":31,"status":"failed","trackedDownloadStatus":"ok","errorMessage":"Unpacking failed"}""",
        SceneDownloadStage.DownloadFailed,
        "Unpacking failed")]
    [InlineData(
        """{"movieId":31,"status":"failed","trackedDownloadStatus":"ok","statusMessages":[{"title":"scene.mkv","messages":[]}],"errorMessage":"  "}""",
        SceneDownloadStage.DownloadFailed,
        null)]
    [InlineData(
        """{"movieId":31,"status":"queued","trackedDownloadStatus":"ok","errorMessage":"Waiting"}""", SceneDownloadStage.Queued, null)]
    public void ADownloadThatNeedsAttentionCarriesWhisparrsOwnReason(
        string row, SceneDownloadStage stage, string? reason)
        => Assert.Equal(
            new SceneDownload(stage, null, reason),
            QueueProjector.ByScene($$"""{"records":[{{row}}]}""", [31])![31]);

    // Whisparr's own fallback status names no stage, so nothing is said about the scene.
    [Fact]
    public void ARowWhoseStatusNamesNoStageStatesNothing()
        => Assert.Empty(QueueProjector.ByScene(
            """{"records":[{"movieId":31,"status":"unknown","size":1000,"sizeleft":0}]}""", [31])!);

    [Fact]
    public void ASceneTakesItsFirstRowAndARowForAnotherSceneIsDropped()
        => Assert.Equal(
            new Dictionary<int, SceneDownload> { [31] = new(SceneDownloadStage.Queued, null) },
            QueueProjector.ByScene(
                """
                {"records":[
                  {"movieId":31,"status":"queued"},
                  {"movieId":31,"status":"downloading","size":1000,"sizeleft":0},
                  {"movieId":77,"status":"queued"}]}
                """,
                [31]));

    private static bool AsksTheQueue(SentRequest sent) => sent.Is(HttpMethod.Get, "queue");
}
