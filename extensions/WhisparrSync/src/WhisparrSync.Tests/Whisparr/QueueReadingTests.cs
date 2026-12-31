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

        Assert.Equal([WholeQueue], AskedOfTheQueue(host));
        Assert.Equal(
            [[], [new SceneDownload(SceneDownloadStage.Downloading, 45, CanBeRemoved: true)]],
            page.Cards.Select(card => card.Downloads));
    }

    [Fact]
    public async Task ALongQueueIsAskedOnceAndASceneFarDownInItStillSaysWhatItIsDoing()
    {
        await using var host = await ExampleLibrary.StartAsync(held: true);
        var scenes = HoldsTwoMore(host);
        host.Whisparr.Queue.Add(new JsonObject
        {
            ["movieId"] = scenes[0],
            ["status"] = "queued",
            ["timeleft"] = "00:10:00",
        });
        AddsManyOfAnotherScene(host);
        host.Whisparr.Queue.Add(Downloading(scenes[1]));

        var page = await host.MissingPageAsync();

        Assert.Equal(
            [
                [new SceneDownload(SceneDownloadStage.Queued, null, CanBeRemoved: true)],
                [new SceneDownload(SceneDownloadStage.Downloading, 45, CanBeRemoved: true)],
                [],
            ],
            page.Cards.Select(card => card.Downloads));
        Assert.Equal([WholeQueue], AskedOfTheQueue(host));
    }

    [Fact]
    public async Task ASceneWithTwoDownloadsInALongQueueHasBothTheOneWithLessTimeLeftFirst()
    {
        await using var host = await ExampleLibrary.StartAsync(held: true);
        var scenes = HoldsTwoMore(host);
        host.Whisparr.Queue.Add(new JsonObject
        {
            ["movieId"] = scenes[0],
            ["status"] = "paused",
            ["timeleft"] = "1.00:00:00",
        });
        AddsManyOfAnotherScene(host);
        var sooner = Downloading(scenes[0]);
        sooner["timeleft"] = "00:10:00";
        host.Whisparr.Queue.Add(sooner);

        var page = await host.MissingPageAsync();

        Assert.Equal(
            [
                new SceneDownload(SceneDownloadStage.Downloading, 45, CanBeRemoved: true),
                new SceneDownload(SceneDownloadStage.Paused, null, CanBeRemoved: true),
            ],
            page.Cards[0].Downloads);
    }

    // A part of the queue would state that the other scenes have no download.
    [Fact]
    public async Task AQueueWhoseAnswerIsCutOffIsNotShownInPart()
    {
        await using var host = await ExampleLibrary.StartAsync(held: true);
        var scenes = HoldsTwoMore(host);
        host.Whisparr.Answering = sent => AsksTheQueue(sent)
            ? WhisparrDouble.Json(HttpStatusCode.OK, $"[{Downloading(scenes[0]).ToJsonString()},")
            : null;
        var logged = host.Log.Lines.Count;

        var page = await host.MissingPageAsync();

        Assert.Equal([[], [], []], page.Cards.Select(card => card.Downloads));
        Assert.Contains("queue", Assert.Single(host.Log.Lines.Skip(logged)).Message, StringComparison.Ordinal);
        Assert.Single(AskedOfTheQueue(host));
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
    [InlineData(true, HttpStatusCode.OK, """{"records":[]}""")]
    [InlineData(true, HttpStatusCode.InternalServerError, "[]")]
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
        Assert.All(page.Cards, card => Assert.Empty(card.Downloads));
        Assert.Contains("queue", Assert.Single(host.Log.Lines.Skip(logged)).Message, StringComparison.Ordinal);
    }

    [Theory]
    [InlineData("""{"movieId":31,"status":"downloading","trackedDownloadStatus":"ok","trackedDownloadState":"downloading","size":1000,"sizeleft":550}""", SceneDownloadStage.Downloading, 45, true)]
    [InlineData("""{"movieId":31,"status":"paused","trackedDownloadStatus":"ok","trackedDownloadState":"downloading","size":1000,"sizeleft":100}""", SceneDownloadStage.Paused, 90, true)]
    [InlineData("""{"movieId":31,"status":"downloading","trackedDownloadStatus":"ok","trackedDownloadState":"downloading","size":0,"sizeleft":0}""", SceneDownloadStage.Downloading, null, true)]
    [InlineData("""{"movieId":31,"status":"queued","trackedDownloadStatus":"ok","trackedDownloadState":"downloading","size":1000,"sizeleft":1000}""", SceneDownloadStage.Queued, null, true)]
    [InlineData("""{"movieId":31,"status":"delay","size":1000,"sizeleft":1000}""", SceneDownloadStage.Pending, null, true)]
    [InlineData("""{"movieId":31,"status":"downloadClientUnavailable","size":1000,"sizeleft":1000}""", SceneDownloadStage.Pending, null, true)]
    [InlineData("""{"movieId":31,"status":"completed","trackedDownloadStatus":"ok","trackedDownloadState":"importPending","size":1000,"sizeleft":0}""", SceneDownloadStage.WaitingToImport, null, false)]
    [InlineData("""{"movieId":31,"status":"completed","trackedDownloadStatus":"ok","trackedDownloadState":"importing","size":1000,"sizeleft":0}""", SceneDownloadStage.Importing, null, false)]
    [InlineData("""{"movieId":31,"status":"completed","trackedDownloadStatus":"warning","trackedDownloadState":"importBlocked","size":1000,"sizeleft":0}""", SceneDownloadStage.ImportBlocked, null, false)]
    [InlineData("""{"movieId":31,"status":"completed","trackedDownloadStatus":"warning","trackedDownloadState":"downloading","size":1000,"sizeleft":0}""", SceneDownloadStage.ImportBlocked, null, false)]
    [InlineData("""{"movieId":31,"status":"completed","trackedDownloadStatus":"warning","trackedDownloadState":"importPending","size":1000,"sizeleft":0}""", SceneDownloadStage.ImportBlocked, null, false)]
    [InlineData("""{"movieId":31,"status":"completed","trackedDownloadStatus":"warning","trackedDownloadState":"importing","size":1000,"sizeleft":0}""", SceneDownloadStage.Importing, null, false)]
    [InlineData("""{"movieId":31,"status":"completed","trackedDownloadStatus":"ok","trackedDownloadState":"imported","size":1000,"sizeleft":0}""", SceneDownloadStage.Downloaded, null, false)]
    [InlineData("""{"movieId":31,"status":"completed","trackedDownloadStatus":"error","trackedDownloadState":"importPending","size":1000,"sizeleft":0}""", SceneDownloadStage.ImportFailed, null, false)]
    [InlineData("""{"movieId":31,"status":"warning","trackedDownloadStatus":"error","trackedDownloadState":"downloading","size":1000,"sizeleft":500}""", SceneDownloadStage.DownloadFailed, null, false)]
    [InlineData("""{"movieId":31,"status":"failed","trackedDownloadStatus":"ok","trackedDownloadState":"failed","size":1000,"sizeleft":500}""", SceneDownloadStage.DownloadFailed, null, false)]
    [InlineData("""{"movieId":31,"status":"warning","trackedDownloadStatus":"warning","trackedDownloadState":"downloading","size":1000,"sizeleft":500}""", SceneDownloadStage.Warning, null, true)]
    // A download client calls a download queued while it checks the whole file, warns about a whole file it
    // cannot reach, and goes on calling it downloading while it unpacks it.
    [InlineData("""{"movieId":31,"status":"queued","trackedDownloadStatus":"ok","trackedDownloadState":"downloading","size":1000,"sizeleft":0}""", SceneDownloadStage.Queued, null, false)]
    [InlineData("""{"movieId":31,"status":"warning","trackedDownloadStatus":"warning","trackedDownloadState":"downloading","size":1000,"sizeleft":0}""", SceneDownloadStage.Warning, null, false)]
    [InlineData("""{"movieId":31,"status":"downloading","trackedDownloadStatus":"ok","trackedDownloadState":"downloading","size":1000,"sizeleft":0}""", SceneDownloadStage.Downloading, 100, false)]
    [InlineData("""{"movieId":31,"status":"downloading","trackedDownloadStatus":"ok","trackedDownloadState":"failedPending","size":1000,"sizeleft":500}""", SceneDownloadStage.Downloading, 50, false)]
    public void EachRowReadsTheStageWhisparrsOwnQueueShowsForItAndWhetherItStillRuns(
        string row, SceneDownloadStage stage, int? percent, bool canBeRemoved)
    {
        var read = Assert.Single(QueueProjector.RowsIn($"[{row}]", 31)![31]);
        Assert.Equal((stage, percent, null, canBeRemoved), (read.Stage, read.Percent, read.Reason, read.CanBeRemoved));
    }

    // Whisparr warns about every finished download of the client that is in no category. It names no indexer
    // for them.
    [Theory]
    [InlineData("completed", "warning", "importBlocked", false, true)]
    [InlineData("completed", "warning", "importPending", false, true)]
    [InlineData("completed", "error", "importPending", false, true)]
    [InlineData("completed", "warning", "downloading", true, true)]
    [InlineData("completed", "error", "downloading", true, true)]
    [InlineData("completed", "warning", "downloading", false, false)]
    [InlineData("completed", "error", "downloading", false, false)]
    [InlineData("completed", "ok", "importPending", true, false)]
    [InlineData("completed", "warning", "importing", true, false)]
    [InlineData("warning", "error", "downloading", true, false)]
    [InlineData("failed", "ok", "failed", true, false)]
    public void OnlyAFinishedDownloadOfWhisparrsThatItDoesNotImportNeedsADecision(
        string status, string health, string step, bool hasAnIndexer, bool needsADecision)
    {
        var row = new JsonObject
        {
            ["movieId"] = 31,
            ["status"] = status,
            ["trackedDownloadStatus"] = health,
            ["trackedDownloadState"] = step,
        };
        if (hasAnIndexer)
        {
            row["indexer"] = "Example indexer";
        }

        Assert.Equal(needsADecision, QueueProjector.DownloadOf(row)!.NeedsADecision);
    }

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
    {
        var download = Assert.Single(QueueProjector.RowsIn($"[{row}]", 31)![31]);
        Assert.Equal((stage, reason), (download.Stage, download.Reason));
    }

    // Whisparr's own fallback status names no stage, so nothing is said about the scene.
    [Fact]
    public void ARowWhoseStatusNamesNoStageStatesNothing()
        => Assert.Empty(QueueProjector.RowsIn(
            """[{"movieId":31,"status":"unknown","size":1000,"sizeleft":0}]""", 31)!);

    // Whisparr's own queue lists the row with the least time left first, and one that states none last. The
    // rows of one scene come in another order.
    [Fact]
    public void ASceneHasEachOfItsRowsInTheOrderTheyEndInAndNoRowOfAnotherScene()
    {
        var read = QueueProjector.RowsIn(
            """
            [
              {"movieId":77,"status":"queued","timeleft":"00:00:01"},
              {"status":"queued","timeleft":"00:00:01"},
              {"movieId":31,"status":"queued"},
              {"movieId":31,"status":"downloading","size":1000,"sizeleft":0,"timeleft":"1.00:00:00"},
              {"movieId":31,"status":"paused","size":1000,"sizeleft":500,"timeleft":"02:00:00"}]
            """,
            31)!;

        Assert.Equal(31, Assert.Single(read).Key);
        Assert.Equal(
            [
                new SceneDownload(SceneDownloadStage.Paused, 50, CanBeRemoved: true),
                new SceneDownload(SceneDownloadStage.Downloading, 100),
                new SceneDownload(SceneDownloadStage.Queued, null, CanBeRemoved: true),
            ],
            read[31]);
    }

    // Two rows that state no time, or the same one, are told apart by how far they are.
    [Theory]
    [InlineData("")]
    [InlineData(",\"timeleft\":\"02:00:00\"")]
    public void OfTwoRowsWithTheSameTimeLeftTheOneFurtherAlongIsFirst(string timeLeft)
        => Assert.Equal(
            [80, 10],
            QueueProjector.RowsIn(
                $$"""
                [
                  {"movieId":31,"status":"downloading","size":1000,"sizeleft":900{{timeLeft}}},
                  {"movieId":31,"status":"downloading","size":1000,"sizeleft":200{{timeLeft}}}]
                """,
                31)![31].Select(download => download.Percent));

    // Whisparr compares what is done unrounded, and counts a row of no known size as not begun. Rows that are
    // then still equal keep the order they came in.
    [Theory]
    [InlineData(996, 1000, SceneDownloadStage.Warning)]
    [InlineData(1000, 1000, SceneDownloadStage.Warning)]
    [InlineData(1000, 0, SceneDownloadStage.Paused)]
    public void RowsWithTheSameTimeLeftAreOrderedAsWhisparrOrdersThem(
        int firstLeft, int firstSize, SceneDownloadStage first)
        => Assert.Equal(
            first,
            QueueProjector.RowsIn(
                $$"""
                [
                  {"movieId":31,"status":"paused","size":{{firstSize}},"sizeleft":{{firstLeft}}},
                  {"movieId":31,"status":"warning","size":1000,"sizeleft":{{(firstSize == 0 ? 1000 : 992)}}}]
                """,
                31)![31][0].Stage);

    private const string WholeQueue = "/api/v5/queue/details";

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

    private static void AddsManyOfAnotherScene(WhisparrSyncHost host)
    {
        for (var row = 0; row < 300; row++)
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
