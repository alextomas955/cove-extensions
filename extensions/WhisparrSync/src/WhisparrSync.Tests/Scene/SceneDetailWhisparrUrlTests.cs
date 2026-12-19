using WhisparrSync.Contracts;
using WhisparrSync.Tests.TestSupport;
using WhisparrSync.Whisparr;

namespace WhisparrSync.Tests.Scene;

public sealed class SceneDetailWhisparrUrlTests
{
    private const string SceneId = "3c0a6b21-9f7d-4c58-a3e2-71b0d4f5e8a9";

    private static CancellationToken TestCt => TestContext.Current.CancellationToken;

    [Fact]
    public async Task ASceneTheInstanceHoldsCarriesItsPageInWhisparrByItsForeignId()
    {
        await using var host = await HoldingSceneFortyOneAsync();
        var coveId = await host.SeedSceneUnderIdentifiedStudioAsync(MonitorHost.StoredEndpoint, SceneId);

        var view = await host.SceneDetailAsync(coveId);

        Assert.Equal("http://whisparr:6969/movie/3c0a6b21-9f7d-4c58-a3e2-71b0d4f5e8a9", view.WhisparrUrl);
    }

    // A stated address with no scheme is not one a browser can be sent to, so the link stays on the
    // address Cove reaches Whisparr on.
    [Theory]
    [InlineData("https://whisparr.example.net/base/", "https://whisparr.example.net/base/movie/3c0a6b21-9f7d-4c58-a3e2-71b0d4f5e8a9")]
    [InlineData("whisparr.example.net", "http://whisparr:6969/movie/3c0a6b21-9f7d-4c58-a3e2-71b0d4f5e8a9")]
    public async Task AStatedWhisparrWebAddressIsWhereTheScenesPageIsBuiltWhereItIsAnAbsoluteUrl(
        string webAddress, string expected)
    {
        await using var host = await HoldingSceneFortyOneAsync();
        await host.Options.SaveAsync(
            await host.Options.LoadAsync(TestCt) with { WhisparrWebAddress = webAddress }, TestCt);
        var coveId = await host.SeedSceneUnderIdentifiedStudioAsync(MonitorHost.StoredEndpoint, SceneId);

        var view = await host.SceneDetailAsync(coveId);

        Assert.Equal(expected, view.WhisparrUrl);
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

    private static async Task<MonitorHost> HoldingSceneFortyOneAsync()
    {
        var host = await MonitorHost.CreateAsync();
        host.Client.Answering(
            nameof(IWhisparrClient.ReadSceneByRemoteIdAsync),
            RecordingWhisparrClient.Json(200, """[{"id":41,"monitored":true,"hasFile":false}]"""));
        return host;
    }
}
