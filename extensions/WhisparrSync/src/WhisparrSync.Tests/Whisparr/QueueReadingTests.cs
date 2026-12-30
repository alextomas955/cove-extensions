using System.Net;
using System.Text.Json.Nodes;
using WhisparrSync.Contracts;
using WhisparrSync.Tests.TestSupport;
using WhisparrSync.Whisparr;

namespace WhisparrSync.Tests.Whisparr;

public sealed class QueueReadingTests
{
    [Fact]
    public async Task APageAsksTheQueueOnceForTheScenesItShowsAndSaysWhatEachIsDoing()
    {
        const string Third = "33333333-3333-4333-8333-333333333333";
        await using var host = await ExampleLibrary.StartAsync(held: true);
        host.Whisparr.Holds(host.Whisparr.Knows(Third, ExampleLibrary.Studio, date: "2019-01-01"));
        var scenes = host.Whisparr.Scenes.Skip(1).Select(scene => scene["id"]!.GetValue<int>()).ToArray();
        host.Whisparr.Queue.Add(new JsonObject { ["movieId"] = Elsewhere, ["status"] = "paused" });
        host.Whisparr.Queue.Add(Downloading(scenes[1]));

        var page = await host.MissingPageAsync();

        Assert.Equal(
            [FirstPage], AskedOfTheQueue(host));
        Assert.Equal(
            [null, new SceneDownload(SceneDownloadStage.Downloading, 45)],
            page.Cards.Select(card => card.Download));
    }

    // The rows of other scenes fill the page of the queue that is read first.
    [Fact]
    public async Task ASceneFarDownALongQueueStillSaysWhatItIsDoing()
    {
        await using var host = await ExampleLibrary.StartAsync(held: true);
        var scenes = HoldsTwoMore(host);
        host.Whisparr.Queue.Add(new JsonObject
        {
            ["movieId"] = scenes[0],
            ["status"] = "queued",
            ["timeleft"] = "00:10:00",
        });
        FillsTheFirstPage(host);
        host.Whisparr.Queue.Add(Downloading(scenes[1]));

        var page = await host.MissingPageAsync();

        Assert.Equal(
            [
                new SceneDownload(SceneDownloadStage.Queued, null),
                new SceneDownload(SceneDownloadStage.Downloading, 45),
                null,
            ],
            page.Cards.Select(card => card.Download));
        // A scene that the first page answered for is not asked for again.
        Assert.Equal(
            [
                FirstPage,
                $"/api/v5/queue/details?movieId={scenes[1]}",
                $"/api/v5/queue/details?movieId={scenes[2]}",
            ],
            AskedOfTheQueue(host));
    }

    // The other download of the scene has the most time left of the whole queue.
    [Fact]
    public async Task ASceneWithTwoDownloadsInALongQueueSaysWhatTheOneWithLessTimeLeftIsDoing()
    {
        await using var host = await ExampleLibrary.StartAsync(held: true);
        var scenes = HoldsTwoMore(host);
        host.Whisparr.Queue.Add(new JsonObject
        {
            ["movieId"] = scenes[0],
            ["status"] = "paused",
            ["timeleft"] = "1.00:00:00",
        });
        FillsTheFirstPage(host);
        var sooner = Downloading(scenes[0]);
        sooner["timeleft"] = "00:10:00";
        host.Whisparr.Queue.Add(sooner);

        var page = await host.MissingPageAsync();

        Assert.Equal(new SceneDownload(SceneDownloadStage.Downloading, 45), page.Cards[0].Download);
    }

    // A part of the queue would state that the other scenes have no download.
    [Fact]
    public async Task ALongQueueThatStopsAnsweringIsNotShownInPart()
    {
        await using var host = await ExampleLibrary.StartAsync(held: true);
        var scenes = HoldsTwoMore(host);
        var onTheFirstPage = Downloading(scenes[0]);
        onTheFirstPage["timeleft"] = "00:10:00";
        host.Whisparr.Queue.Add(onTheFirstPage);
        FillsTheFirstPage(host);
        host.Whisparr.Answering = sent => sent.Is(HttpMethod.Get, "queue/details")
            ? WhisparrDouble.Json(HttpStatusCode.InternalServerError, "[]")
            : null;
        var logged = host.Log.Lines.Count;

        var page = await host.MissingPageAsync();

        Assert.Equal([null, null, null], page.Cards.Select(card => card.Download));
        Assert.Contains("queue", Assert.Single(host.Log.Lines.Skip(logged)).Message, StringComparison.Ordinal);
        Assert.Equal(2, AskedOfTheQueue(host).Count());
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
    [InlineData(true, HttpStatusCode.OK, "[]")]
    [InlineData(true, HttpStatusCode.InternalServerError, """{"records":[]}""")]
    [InlineData(false, HttpStatusCode.OK, """{"records":[]}""")]
    [InlineData(false, HttpStatusCode.InternalServerError, "[]")]
    public async Task AnAnswerThatIsNoQueueIsLoggedAndLeavesThePageStanding(
        bool severalScenes, HttpStatusCode status, string answer)
    {
        await using var host = await ExampleLibrary.StartAsync(held: true);
        if (severalScenes)
        {
            HoldsTwoMore(host);
        }

        host.Whisparr.Answering = sent => AsksTheQueue(sent) ? WhisparrDouble.Json(status, answer) : null;
        var logged = host.Log.Lines.Count;

        var page = await host.MissingPageAsync();

        Assert.Equal(severalScenes ? 3 : 1, page.Cards.Count);
        Assert.All(page.Cards, card => Assert.Null(card.Download));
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
            QueueProjector.RowsIn($"[{row}]", 31)![31]);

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
            QueueProjector.RowsIn($"[{row}]", 31)![31]);

    // Whisparr's own fallback status names no stage, so nothing is said about the scene.
    [Fact]
    public void ARowWhoseStatusNamesNoStageStatesNothing()
        => Assert.Empty(QueueProjector.RowsIn(
            """[{"movieId":31,"status":"unknown","size":1000,"sizeleft":0}]""", 31)!);

    // Whisparr's own queue lists the row with the least time left first, and one that states none last. The
    // rows of one scene come in another order.
    [Fact]
    public void ASceneTakesTheRowWithTheLeastTimeLeftAndNoRowOfAnotherScene()
        => Assert.Equal(
            new Dictionary<int, SceneDownload> { [31] = new(SceneDownloadStage.Paused, 50) },
            QueueProjector.RowsIn(
                """
                [
                  {"movieId":77,"status":"queued","timeleft":"00:00:01"},
                  {"status":"queued","timeleft":"00:00:01"},
                  {"movieId":31,"status":"queued"},
                  {"movieId":31,"status":"downloading","size":1000,"sizeleft":0,"timeleft":"1.00:00:00"},
                  {"movieId":31,"status":"paused","size":1000,"sizeleft":500,"timeleft":"02:00:00"}]
                """,
                31));

    // Two rows that state no time, or the same one, are told apart by how far they are.
    [Theory]
    [InlineData("")]
    [InlineData(",\"timeleft\":\"02:00:00\"")]
    public void OfTwoRowsWithTheSameTimeLeftASceneTakesTheOneFurtherAlong(string timeLeft)
        => Assert.Equal(
            new SceneDownload(SceneDownloadStage.Downloading, 80),
            QueueProjector.RowsIn(
                $$"""
                [
                  {"movieId":31,"status":"downloading","size":1000,"sizeleft":900{{timeLeft}}},
                  {"movieId":31,"status":"downloading","size":1000,"sizeleft":200{{timeLeft}}}]
                """,
                31)![31]);

    // Whisparr compares what is done unrounded, and counts a row of no known size as not begun. Rows that are
    // then still equal keep the order they came in.
    [Theory]
    [InlineData(996, 1000, SceneDownloadStage.Warning)]
    [InlineData(1000, 1000, SceneDownloadStage.Warning)]
    [InlineData(1000, 0, SceneDownloadStage.Paused)]
    public void RowsWithTheSameTimeLeftAreOrderedAsWhisparrOrdersThem(
        int firstLeft, int firstSize, SceneDownloadStage taken)
        => Assert.Equal(
            taken,
            QueueProjector.RowsIn(
                $$"""
                [
                  {"movieId":31,"status":"paused","size":{{firstSize}},"sizeleft":{{firstLeft}}},
                  {"movieId":31,"status":"warning","size":1000,"sizeleft":{{(firstSize == 0 ? 1000 : 992)}}}]
                """,
                31)![31].Stage);

    private const string FirstPage = "/api/v5/queue?page=1&pageSize=200&sortKey=timeleft&sortDirection=ascending";

    private const int Elsewhere = 9999;

    // The ids of the scenes on the page, in its order.
    private static int[] HoldsTwoMore(WhisparrSyncHost host)
    {
        foreach (var (id, date) in new[]
        {
            ("33333333-3333-4333-8333-333333333333", "2019-01-01"),
            ("44444444-4444-4444-8444-444444444444", "2018-01-01"),
        })
        {
            host.Whisparr.Holds(host.Whisparr.Knows(id, ExampleLibrary.Studio, date: date));
        }

        return [.. host.Whisparr.Scenes.Skip(1).Select(scene => scene["id"]!.GetValue<int>())];
    }

    private static void FillsTheFirstPage(WhisparrSyncHost host)
    {
        for (var row = 0; row < WhisparrInstance.QueueRowsRead; row++)
        {
            host.Whisparr.Queue.Add(new JsonObject
            {
                ["movieId"] = Elsewhere,
                ["status"] = "queued",
                ["timeleft"] = "02:00:00",
            });
        }
    }

    private static JsonObject Downloading(int scene)
        => new() { ["movieId"] = scene, ["status"] = "downloading", ["size"] = 1000, ["sizeleft"] = 550 };

    private static IEnumerable<string> AskedOfTheQueue(WhisparrSyncHost host)
        => host.Whisparr.Requests.Where(AsksTheQueue).Select(sent => sent.Address.PathAndQuery);

    private static bool AsksTheQueue(SentRequest sent)
        => sent.Is(HttpMethod.Get, "queue") || sent.Is(HttpMethod.Get, "queue/details");
}
