using System.Text.Json.Nodes;
using WhisparrSync.Contracts;
using WhisparrSync.Tests.TestSupport;

namespace WhisparrSync.Tests.Providers;

// What a provider adds to the card of one missing scene: a link to its page, and on ThePornDB a
// picture where Whisparr has none.
public sealed class ProviderSceneTests
{
    // The provider shows a scene at another address than the one its catalogue is read from.
    [Theory]
    [InlineData(false, ExampleLibrary.OtherScene, "https://stashdb.org/scenes/" + ExampleLibrary.OtherScene)]
    [InlineData(true, ExampleLibrary.OtherScene, "https://theporndb.net/movies/" + ExampleLibrary.OtherScene)]
    [InlineData(false, "../users", "https://stashdb.org/scenes/..%2Fusers")]
    [InlineData(true, "../users", "https://theporndb.net/movies/..%2Fusers")]
    public async Task ACardLinksToThePageOfItsSceneAndToNoOther(bool fromThePornDb, string sceneId, string link)
    {
        await using var host = await StartAsync(fromThePornDb, sceneId);

        Assert.Equal(link, (await CardAsync(host)).SceneUrl);
    }

    // `background` is as wide as the card and `poster` is tall. `image` is on the studio's own site,
    // and some studios refuse it.
    [Theory]
    [InlineData(
        """{"poster":"poster.jpg","image":"image.jpg","background":{"small":"s.jpg","medium":"m.jpg","large":"l.jpg","full":"f.jpg"}}""",
        "m.jpg")]
    [InlineData("""{"poster":"poster.jpg","image":"image.jpg","background":{"small":"s.jpg","full":"f.jpg"}}""", "f.jpg")]
    [InlineData("""{"poster":"poster.jpg","background":"one-size.jpg"}""", "one-size.jpg")]
    [InlineData("""{"poster":"poster.jpg","image":"image.jpg"}""", "poster.jpg")]
    [InlineData("""{"image":"image.jpg"}""", null)]
    [InlineData(null, null)]
    public async Task ThePornDbGivesThePictureNearestTheShapeOfACard(string? scene, string? cover)
    {
        await using var host = await StartAsync(fromThePornDb: true, ExampleLibrary.OtherScene);
        if (scene is not null)
        {
            host.Whisparr.ThePornDbScenes[ExampleLibrary.OtherScene] = JsonNode.Parse(scene)!.AsObject();
        }

        Assert.Equal(cover, (await CardAsync(host)).CoverUrl);
    }

    // One studio, and one scene of it that Cove does not hold and that has no picture.
    private static async Task<WhisparrSyncHost> StartAsync(bool fromThePornDb, string sceneId)
    {
        var host = await WhisparrSyncHost.StartAsync();
        if (fromThePornDb)
        {
            host.TakeScenesFromThePornDb();
        }

        await host.Library.StudioAsync(
            ExampleLibrary.Studio, fromThePornDb ? "theporndb.net/graphql" : LibrarySeed.StashDb);
        host.Whisparr.ProvidersKnow(WhisparrEntityKind.Studio, "Example", ExampleLibrary.Studio);
        host.Whisparr.HoldsStudio(ExampleLibrary.Studio);
        host.Whisparr.Holds(host.Whisparr.Knows(sceneId, ExampleLibrary.Studio))["images"] = new JsonArray();
        return host;
    }

    private static async Task<MissingCard> CardAsync(WhisparrSyncHost host)
        => Assert.Single((await host.GetAsync<MissingPageView>("entity/studio/1/missing")).Cards);
}
