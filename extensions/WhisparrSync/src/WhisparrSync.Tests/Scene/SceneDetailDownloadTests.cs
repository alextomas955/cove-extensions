using WhisparrSync.Contracts;
using WhisparrSync.Tests.TestSupport;
using WhisparrSync.Whisparr;

namespace WhisparrSync.Tests.Scene;

public sealed class SceneDetailDownloadTests
{
    private const string SceneId = "3c0a6b21-9f7d-4c58-a3e2-71b0d4f5e8a9";

    private const string SceneTheInstanceHolds =
        """
        [{"id":41,"monitored":true,"hasFile":false}]
        """;

    [Fact]
    public async Task TheQueueIsAskedForTheInstancesOwnIdForTheSceneAndItsStageIsCarried()
    {
        await using var host = await MonitorHost.CreateAsync();
        host.Client.Answering(
            nameof(IWhisparrClient.ReadSceneByRemoteIdAsync),
            RecordingWhisparrClient.Json(200, SceneTheInstanceHolds));
        host.Client.Downloads[41] = new SceneDownload(SceneDownloadStage.Downloading, 45);
        var coveId = await host.SeedSceneUnderIdentifiedStudioAsync(MonitorHost.StoredEndpoint, SceneId);

        var view = await host.SceneDetailAsync(coveId);

        Assert.Equal([41], Assert.Single(host.Client.DownloadReads));
        Assert.Equal(new SceneDownload(SceneDownloadStage.Downloading, 45), view.Download);
    }

    // The scene's own facts were read whole, so a queue that did not answer takes nothing from them.
    [Fact]
    public async Task AQueueThatDidNotAnswerLeavesTheScenesFactsAndStatesNoDownload()
    {
        await using var host = await MonitorHost.CreateAsync();
        host.Client.Answering(
            nameof(IWhisparrClient.ReadSceneByRemoteIdAsync),
            RecordingWhisparrClient.Json(200, SceneTheInstanceHolds));
        host.Client.Downloads[41] = new SceneDownload(SceneDownloadStage.Downloading, 45);
        host.Client.Unreachable.Add(nameof(IWhisparrClient.ReadDownloadsAsync));
        var coveId = await host.SeedSceneUnderIdentifiedStudioAsync(MonitorHost.StoredEndpoint, SceneId);

        var view = await host.SceneDetailAsync(coveId);

        Assert.Equal(SceneRefusalKind.None, view.Refusal);
        Assert.Equal(WhisparrEntityState.Monitored, view.State);
        Assert.Null(view.Download);
    }
}
