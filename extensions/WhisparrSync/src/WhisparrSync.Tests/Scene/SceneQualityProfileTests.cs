using WhisparrSync.Contracts;
using WhisparrSync.Tests.TestSupport;

namespace WhisparrSync.Tests.Scene;

public sealed class SceneQualityProfileTests
{
    [Fact]
    public async Task TheProfileOfTheSceneChangesInOneWriteAndTheTabReadsIt()
    {
        await using var host = await WhisparrSyncHost.StartReadyAsync(held: true);
        var chosen = host.Whisparr.HoldsQualityProfile("Ultra-HD")["id"]!.GetValue<int>();
        var sceneId = host.Whisparr.SceneRow(ExampleLibrary.OwnedScene)["id"];

        var changed = await ChangeAsync(host, chosen);

        Assert.Equal(RefusalKind.None, changed.Refusal.Kind);
        var write = Assert.Single(host.Whisparr.Writes);
        Assert.Equal(
            ("PUT movie/editor", $$"""{"movieIds":[{{sceneId}}],"qualityProfileId":{{chosen}}}"""),
            (write.ToString(), write.Body));
        var view = await host.GetAsync<SceneDetailView>("scene/1");
        Assert.Equal((chosen, "Ultra-HD"), (view.QualityProfileId, view.QualityProfileName));
    }

    [Theory]
    [InlineData("gone", RefusalKind.ChosenQualityProfileGone)]
    [InlineData("refused", RefusalKind.InstanceRefused)]
    [InlineData("not held", RefusalKind.WhisparrHasNoEntryForScene)]
    public async Task AProfileThatDidNotChangeSaysWhy(string failure, RefusalKind refusal)
    {
        await using var host = await WhisparrSyncHost.StartReadyAsync(held: failure != "not held");
        var chosen = host.Whisparr.HoldsQualityProfile("Ultra-HD")["id"]!.GetValue<int>();
        host.Whisparr.Answering = sent => failure == "refused" && sent.Is(HttpMethod.Put, "movie/editor")
            ? WhisparrDouble.Error()
            : null;

        Assert.Equal(refusal, (await ChangeAsync(host, failure == "gone" ? chosen + 1 : chosen)).Refusal.Kind);
    }

    private static Task<QualityProfileChangeResult> ChangeAsync(WhisparrSyncHost host, int profile)
        => host.PostAsync<QualityProfileChangeResult>("scene/1/quality-profile", new { qualityProfileId = profile });
}
