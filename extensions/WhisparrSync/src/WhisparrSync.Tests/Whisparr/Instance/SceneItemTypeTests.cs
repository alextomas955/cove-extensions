using System.Net;
using System.Text.Json.Nodes;
using WhisparrSync.Contracts;
using WhisparrSync.Tests.TestSupport;
using WhisparrSync.Whisparr;

namespace WhisparrSync.Tests.Whisparr;

// The instance's catalogue holds movie and jav items on the scene resource and its routes. Each
// reader is driven over one answer holding a row of every item type, every row naming an identifier
// that was asked about, so a reader that kept a non-scene row names it.
public sealed class SceneItemTypeTests
{
    private const string SceneItem = "1d468eaf-af0f-4f11-9dcf-9aa3cf62aa95";

    private const string MovieItem = "8b2c1e04-7a35-4d6f-9c81-52e0af3d7b16";

    private const string JavItem = "c40f9a72-6d18-4e2b-8f53-a91c7d604e38";

    private static readonly string[] Asked = [SceneItem, MovieItem, JavItem];

    private static CancellationToken TestCt => TestContext.Current.CancellationToken;

    [Fact]
    public async Task TheHeldSceneReductionKeepsOnlyTheSceneRow()
    {
        var held = await Over().ReduceHeldScenesAsync(Asked, TestCt);

        Assert.Equal([SceneItem], held.Held);
        Assert.Equal([SceneItem], held.WithNoFileRecorded);
    }

    [Fact]
    public async Task AnEntitysCatalogueListsOnlyTheSceneRow()
    {
        var catalogue = await Over().ReadEntityCatalogueAsync(
            WhisparrEntityKind.Studio, "a-studio", TestCt);

        Assert.Equal(WhisparrCatalogueRefusal.None, catalogue.Refusal);
        Assert.Equal([SceneItem], catalogue.Scenes!.Select(scene => scene.ProviderSceneId));
    }

    [Fact]
    public async Task TheHeldSceneCardsAnswerOnlyForTheSceneRow()
    {
        var cards = await Over().ReadHeldSceneCardsAsync(Asked, TestCt);

        Assert.Equal([SceneItem], cards.Held.Keys);
    }

    private static IWhisparrClient Over()
        => TestWhisparrClient.Over(BodyRecordingHandler.Answering(
            HttpStatusCode.OK,
            new JsonArray(Row(1, SceneItem, "scene"), Row(2, MovieItem, "movie"), Row(3, JavItem, "jav"))
                .ToJsonString()));

    private static JsonObject Row(int id, string foreignId, string itemType)
        => new()
        {
            ["id"] = id,
            ["stashId"] = foreignId,
            ["foreignId"] = foreignId,
            ["title"] = itemType + " item",
            ["itemType"] = itemType,
            ["monitored"] = false,
            ["hasFile"] = false,
        };
}
