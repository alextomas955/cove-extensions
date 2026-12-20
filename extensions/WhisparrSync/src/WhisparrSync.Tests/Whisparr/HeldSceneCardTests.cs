using System.Net;
using System.Text.Json;
using System.Text.Json.Nodes;
using WhisparrSync.Contracts;
using WhisparrSync.Tests.TestSupport;
using WhisparrSync.Whisparr;

namespace WhisparrSync.Tests.Whisparr;

// Asserted on the served answer rather than on source text, as the other outbound cases are. The
// identifiers are the uuid shape the instance names a scene by.
public sealed class HeldSceneCardTests
{
    private const string FirstScene = "1d468eaf-af0f-4f11-9dcf-9aa3cf62aa95";

    private const string SecondScene = "8b2c1e04-7a35-4d6f-9c81-52e0af3d7b16";

    private const string UnheldScene = "c40f9a72-6d18-4e2b-8f53-a91c7d604e38";

    private const string RecordedFixture = "whisparr-v5-5.0.0.320-movie-by-stashid.json";

    // The StashDB uuid the recorded row names, and a ThePornDB uuid for the same scene.
    private const string StashDbScene = "023bacff-8d1d-4f27-bac5-bdaf833f5616";

    private const string ThePornDbScene = "5f2a8c41-93d7-4b0e-a6c2-7e19d4b05a83";

    private static CancellationToken TestCt => TestContext.Current.CancellationToken;

    // Parsed rather than compared as text. An object naming the identifiers as a member is answered
    // 400 by a real instance and would satisfy any assertion made on the body's characters.
    [Fact]
    public async Task TheComposedBodyIsABareArrayOfIdentifiers()
    {
        var bytes = BodyRecordingHandler.Answering(HttpStatusCode.OK, "[]");
        var reading = TestWhisparrClient.Over(bytes);

        await reading.ReadHeldSceneCardsAsync([FirstScene, SecondScene], TestCt);

        var sent = Assert.Single(bytes.Requests);
        Assert.Equal(HttpMethod.Post, sent.Method);
        using var body = JsonDocument.Parse(sent.Body);
        Assert.Equal(JsonValueKind.Array, body.RootElement.ValueKind);
        Assert.Equal(
            [FirstScene, SecondScene],
            body.RootElement.EnumerateArray().Select(id => id.GetString()));
    }

    [Fact]
    public async Task EachHeldSceneCarriesTheFileFlagItsRowStates()
    {
        var client = Over(Rows(Row(FirstScene, hasFile: true), Row(SecondScene, hasFile: false)));

        var held = await client.ReadHeldSceneCardsAsync([FirstScene, SecondScene], TestCt);

        Assert.True(held[FirstScene].HasFile);
        Assert.False(held[SecondScene].HasFile);
    }

    // A row carrying no member for it states nothing, which is not this product claiming a file on
    // the instance's behalf.
    [Fact]
    public async Task ARowCarryingNoFileMemberStatesNoFile()
    {
        var client = Over(
            new JsonArray { new JsonObject { ["foreignId"] = FirstScene } }.ToJsonString());

        var held = await client.ReadHeldSceneCardsAsync([FirstScene], TestCt);

        Assert.Null(held[FirstScene].HasFile);
    }

    // The list answers rows of the same resource the per-scene read answers, so the recorded row of
    // that read stands in for one row of the list.
    [Fact]
    public async Task AHeldSceneCarriesTheIdAndFolderItsRowStates()
    {
        var row = JsonNode.Parse(ProbeFixtures.Read(RecordedFixture))!["response"]![0]!.DeepClone();

        var held = await Over(new JsonArray(row).ToJsonString())
            .ReadHeldSceneCardsAsync([StashDbScene], TestCt);

        Assert.Equal(1, held[StashDbScene].InstanceId);
        Assert.Equal(
            "/config/library/scenes/Blowpass Network/1000 Facials/2010-11-15 - Tay Dash [023bacff-8d1d-4f27-bac5-bdaf833f5616]",
            held[StashDbScene].Path);
    }

    [Fact]
    public async Task ASceneTheInstanceHoldsNoEntryForIsNotAKey()
    {
        var client = Over(Rows(Row(FirstScene, hasFile: false)));

        var held = await client.ReadHeldSceneCardsAsync([FirstScene, UnheldScene], TestCt);

        Assert.Equal([FirstScene], held.Keys);
    }

    [Fact]
    public async Task AnEmptyInputAnswersEmptyWithNoRequest()
    {
        var handler = BodyRecordingHandler.Answering(HttpStatusCode.OK, Rows());
        var client = TestWhisparrClient.Over(handler);

        var held = await client.ReadHeldSceneCardsAsync([], TestCt);

        Assert.Empty(held);
        Assert.Empty(handler.Requests);
    }

    // An instance reading ThePornDB keys a scene by its ThePornDB uuid and still fills the stash id
    // member with the scene's StashDB uuid. The library asks in the instance's own source, so a
    // reader preferring the stash id would report a held scene as one the instance does not hold.
    [Fact]
    public async Task AThePornDbInstanceAnswersForTheSceneByItsForeignId()
    {
        var answered = new JsonArray(ThePornDbRow()).ToJsonString();

        var held = await Over(answered).ReadHeldSceneCardsAsync([ThePornDbScene], TestCt);
        var catalogue = await Over(answered).ReadEntityCatalogueAsync(
            WhisparrEntityKind.Studio, "a-studio", TestCt);

        Assert.Equal([ThePornDbScene], held.Keys);
        Assert.Equal([ThePornDbScene], catalogue.Scenes!.Select(scene => scene.ProviderSceneId));
    }

    private static IWhisparrClient Over(string answered)
        => TestWhisparrClient.Over(BodyRecordingHandler.Answering(HttpStatusCode.OK, answered));

    private static string Rows(params JsonObject[] rows) => new JsonArray([.. rows]).ToJsonString();

    private static JsonObject Row(string foreignId, bool hasFile)
        => new()
        {
            ["id"] = 427,
            ["stashId"] = foreignId,
            ["foreignId"] = foreignId,
            ["hasFile"] = hasFile,
        };

    // The recorded row with the identifiers a ThePornDB-sourced instance stores: the foreign id
    // and the ThePornDB id are the scene's ThePornDB uuid, and the stash id keeps its StashDB uuid.
    private static JsonObject ThePornDbRow()
    {
        var row = JsonNode.Parse(ProbeFixtures.Read(RecordedFixture))!["response"]![0]!.AsObject();
        Assert.Equal(StashDbScene, row["stashId"]!.GetValue<string>());

        var shaped = row.DeepClone().AsObject();
        shaped["foreignId"] = ThePornDbScene;
        shaped["tpdbId"] = ThePornDbScene;
        return shaped;
    }
}
