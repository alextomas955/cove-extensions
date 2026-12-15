using WhisparrSync.Contracts;
using WhisparrSync.Tests.TestSupport;
using WhisparrSync.Whisparr;

namespace WhisparrSync.Tests.Scene;

public sealed class SceneDetailWhisparrUrlTests
{
    private const string SceneId = "3c0a6b21-9f7d-4c58-a3e2-71b0d4f5e8a9";

    [Fact]
    public async Task ASceneTheInstanceHoldsCarriesItsPageInWhisparrByTheInstancesOwnId()
    {
        await using var host = await MonitorHost.CreateAsync();
        host.Client.Answering(
            nameof(IWhisparrClient.ReadSceneByRemoteIdAsync),
            RecordingWhisparrClient.Json(200, """[{"id":41,"monitored":true,"hasFile":false}]"""));
        var coveId = await host.SeedSceneUnderIdentifiedStudioAsync(MonitorHost.StoredEndpoint, SceneId);

        var view = await host.SceneDetailAsync(coveId);

        Assert.Equal("http://whisparr:6969/movie/41", view.WhisparrUrl);
    }

    [Fact]
    public async Task ASceneTheInstanceHoldsNoEntryForCarriesNoPage()
    {
        await using var host = await MonitorHost.CreateAsync();
        host.Client.Answering(
            nameof(IWhisparrClient.ReadSceneByRemoteIdAsync),
            RecordingWhisparrClient.Json(200, "[]"));
        var coveId = await host.SeedSceneUnderIdentifiedStudioAsync(MonitorHost.StoredEndpoint, SceneId);

        var view = await host.SceneDetailAsync(coveId);

        Assert.Equal(WhisparrEntityState.NotAdded, view.State);
        Assert.Null(view.WhisparrUrl);
    }
}
