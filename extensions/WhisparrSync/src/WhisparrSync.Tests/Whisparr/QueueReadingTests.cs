using System.Net;
using WhisparrSync.Contracts;
using WhisparrSync.Tests.TestSupport;
using WhisparrSync.Whisparr;

namespace WhisparrSync.Tests.Whisparr;

// Read through the shipped client over a stub, so the query it composes by hand, one movieIds key
// per scene, and the page the instance answers are both the real shapes. The rows carry the members the instance's
// queue resource serialises: movieId, status, trackedDownloadStatus, trackedDownloadState, size and
// sizeleft.
public sealed class QueueReadingTests
{
    private static CancellationToken TestCt => TestContext.Current.CancellationToken;

    private static IWhisparrClient Over(BodyRecordingHandler handler)
        => TestWhisparrClient.Over(new HttpClient(handler), handler);

    [Fact]
    public async Task OneRequestAsksTheQueueForTheScenesNamedAndNoOthers()
    {
        var handler = BodyRecordingHandler.Answering(HttpStatusCode.OK, """{"records":[]}""");

        await Over(handler).ReadDownloadsAsync([31, 32], TestCt);

        var target = Assert.Single(handler.Targets);
        Assert.StartsWith("/api/v5/queue?", target, StringComparison.Ordinal);
        Assert.Contains("movieIds=31", target, StringComparison.Ordinal);
        Assert.Contains("movieIds=32", target, StringComparison.Ordinal);
        Assert.Contains("pageSize=200", target, StringComparison.Ordinal);
    }

    [Fact]
    public async Task NoSceneAskedAboutSendsNothing()
    {
        var handler = BodyRecordingHandler.Answering(HttpStatusCode.OK, """{"records":[]}""");

        var downloads = await Over(handler).ReadDownloadsAsync([], TestCt);

        Assert.Empty(downloads);
        Assert.Empty(handler.Targets);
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
    [InlineData("""{"movieId":31,"status":"completed","trackedDownloadStatus":"ok","trackedDownloadState":"imported","size":1000,"sizeleft":0}""", SceneDownloadStage.Downloaded, null)]
    [InlineData("""{"movieId":31,"status":"completed","trackedDownloadStatus":"error","trackedDownloadState":"importPending","size":1000,"sizeleft":0}""", SceneDownloadStage.ImportFailed, null)]
    [InlineData("""{"movieId":31,"status":"warning","trackedDownloadStatus":"error","trackedDownloadState":"downloading","size":1000,"sizeleft":500}""", SceneDownloadStage.DownloadFailed, null)]
    [InlineData("""{"movieId":31,"status":"failed","trackedDownloadStatus":"ok","trackedDownloadState":"failed","size":1000,"sizeleft":500}""", SceneDownloadStage.DownloadFailed, null)]
    [InlineData("""{"movieId":31,"status":"warning","trackedDownloadStatus":"warning","trackedDownloadState":"downloading","size":1000,"sizeleft":500}""", SceneDownloadStage.Warning, null)]
    public async Task EachRowReadsTheStageTheInstancesQueueShowsForIt(
        string row, SceneDownloadStage stage, int? percent)
    {
        var handler = BodyRecordingHandler.Answering(HttpStatusCode.OK, $$"""{"records":[{{row}}]}""");

        var downloads = await Over(handler).ReadDownloadsAsync([31], TestCt);

        Assert.Equal(new SceneDownload(stage, percent), downloads[31]);
    }

    // The instance's own fallback status names no stage, so the scene states nothing about it.
    [Fact]
    public async Task ARowWhoseStatusNamesNoStageStatesNothing()
    {
        var handler = BodyRecordingHandler.Answering(
            HttpStatusCode.OK, """{"records":[{"movieId":31,"status":"unknown","size":1000,"sizeleft":0}]}""");

        Assert.Empty(await Over(handler).ReadDownloadsAsync([31], TestCt));
    }

    [Fact]
    public async Task AScenesFirstRowAnswersForItAndARowForAnotherSceneIsDropped()
    {
        var handler = BodyRecordingHandler.Answering(HttpStatusCode.OK, """
            {"records":[
              {"movieId":31,"status":"queued"},
              {"movieId":31,"status":"downloading","size":1000,"sizeleft":0},
              {"movieId":77,"status":"queued"}]}
            """);

        var downloads = await Over(handler).ReadDownloadsAsync([31], TestCt);

        Assert.Equal(
            new Dictionary<int, SceneDownload> { [31] = new(SceneDownloadStage.Queued, null) },
            downloads);
    }

    // An empty queue states that nothing is downloading, which an answer that is not a page never
    // said.
    [Theory]
    [InlineData(200, "[]")]
    [InlineData(500, """{"records":[]}""")]
    public async Task AnAnswerThatIsNotAQueuePageIsRaisedRatherThanReadAsAnEmptyQueue(
        int status, string body)
    {
        var handler = BodyRecordingHandler.Answering((HttpStatusCode)status, body);

        await Assert.ThrowsAsync<HttpRequestException>(
            () => Over(handler).ReadDownloadsAsync([31], TestCt));
    }
}
