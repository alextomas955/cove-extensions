using System.Text.Json;
using System.Text.Json.Nodes;
using Microsoft.Extensions.DependencyInjection;
using Whisparr5.Net;
using Whisparr5.Net.Client;
using WhisparrSync.Contracts;
using WhisparrSync.Whisparr;

namespace WhisparrSync.Tests.Whisparr;

// Nothing here asserts what happens to a scene released exactly on the add-time boundary date: the
// instance classifies that date and no behaviour of this product depends on it.
public sealed class WhisparrBodyProjectorTests
{
    private const string StudioForeignId = "44e8ac11-9ed4-42e5-a9f4-bc2c138a5a6e";

    private const string PerformerForeignId = "9f0d6f27-1f3a-4a5f-8b21-6b2d3a5f9c10";

    private const string SceneForeignId = "3c0a6b21-9f7d-4c58-a3e2-71b0d4f5e8a9";

    private static readonly DateTimeOffset Now = new(2026, 9, 2, 14, 30, 5, TimeSpan.Zero);

    private static readonly AddDefaults Defaults = new(4, "/config/library");

    // The instance ignores an empty add-time gate, so omission is the only way to express the wider
    // scope.
    [Fact]
    public void TheAddTimeGateIsPresentForTheNarrowerScopeAndAbsentForTheWider()
    {
        Assert.Equal(
            "2026-09-02T14:30:05Z",
            ComposedBody
                .Of(WhisparrBodyProjector.AddStudio(StudioForeignId, MonitorScope.FutureScenes, Defaults, Now))
                ["afterDate"]
                ?.GetValue<string>());
        Assert.False(
            ComposedBody.Of(WhisparrBodyProjector.AddStudio(StudioForeignId, MonitorScope.AllScenes, Defaults, Now))
                .ContainsKey("afterDate"));
    }

    // Both columns are NOT NULL in the instance's database with no validation rule in front of
    // them, so a missing value is answered with a raw database message.
    [Fact]
    public void EveryComposedAddCarriesTheColumnsTheInstanceRequiresAndANonZeroProfile()
    {
        JsonObject[] adds =
            [.. EveryEntityAdd(), ComposedBody.Of(WhisparrBodyProjector.AddScene(SceneForeignId, monitored: true, Defaults, folder: null))];

        Assert.All(
            adds,
            body =>
            {
                Assert.Equal("/config/library", body["rootFolderPath"]!.GetValue<string>());
                Assert.True(body.ContainsKey("tags"));
                Assert.IsType<JsonArray>(body["tags"]);
                Assert.True(body["qualityProfileId"]!.GetValue<int>() > 0);
                Assert.True(body["monitored"]!.GetValue<bool>());
            });
    }

    // The instance accepts a zero profile id and echoes it back. The entity then monitors and can never
    // acquire anything, so composing refuses the value.
    [Fact]
    public void AnAddComposedWithAProfileTheInstanceWouldNeverActOnIsRefused()
    {
        var unusable = new AddDefaults(0, "/config/library");

        Assert.Throws<ArgumentOutOfRangeException>(
            () => ComposedBody.Of(WhisparrBodyProjector.AddStudio(StudioForeignId, MonitorScope.AllScenes, unusable, Now)));
        Assert.Throws<ArgumentOutOfRangeException>(
            () => ComposedBody.Of(WhisparrBodyProjector.AddPerformer(PerformerForeignId, tracksOnly: false, unusable)));
        Assert.Throws<ArgumentOutOfRangeException>(
            () => ComposedBody.Of(WhisparrBodyProjector.AddScene(SceneForeignId, monitored: false, unusable, folder: null)));
    }

    // This product sets no date gate on a performer.
    [Fact]
    public void ThePerformerAddComposesNoDateGate()
    {
        var body = ComposedBody.Of(WhisparrBodyProjector.AddPerformer(PerformerForeignId, tracksOnly: false, Defaults));

        Assert.False(body.ContainsKey("afterDate"));
        Assert.Equal(PerformerForeignId, body["foreignId"]!.GetValue<string>());
    }

    // Whisparr refuses an add with an empty title, and puts the scene's own in its place. A scene is the
    // one resource that turns the search off among its add options.
    [Fact]
    public void TheSceneAddNamesItsSceneTheSceneOnlyMonitorTypeAndTheManualAddMethod()
    {
        var body = ComposedBody.Of(WhisparrBodyProjector.AddScene(SceneForeignId, monitored: false, Defaults, folder: null));
        var addOptions = Assert.IsType<JsonObject>(body["addOptions"]);

        Assert.Equal(SceneForeignId, body["foreignId"]!.GetValue<string>());
        Assert.Equal(SceneForeignId, body["title"]!.GetValue<string>());
        Assert.Equal("sceneOnly", addOptions["monitor"]!.GetValue<string>());
        Assert.Equal("manual", addOptions["addMethod"]!.GetValue<string>());
        Assert.False(addOptions["searchForMovie"]!.GetValue<bool>());
        Assert.False(body.ContainsKey("searchOnAdd"));
    }

    // Whisparr takes the root from the path. The root sent beside it says which of its roots was meant.
    [Fact]
    public void ASceneAddNamesAFolderOnlyWhereOneWasBuilt()
    {
        const string Built = "/config/library/.wsync/" + SceneForeignId;

        var placed = ComposedBody.Of(
            WhisparrBodyProjector.AddScene(SceneForeignId, monitored: false, Defaults, Built));
        var unplaced = ComposedBody.Of(
            WhisparrBodyProjector.AddScene(SceneForeignId, monitored: false, Defaults, folder: null));

        Assert.Equal(
            (Built, "/config/library"),
            (placed["path"]!.GetValue<string>(), placed["rootFolderPath"]!.GetValue<string>()));
        Assert.False(unplaced.ContainsKey("path"));
    }

    // Whisparr takes the title as movieTitle, refuses a blank one, and fills in the reason itself.
    [Theory]
    [InlineData("Poolside Afternoon", "Poolside Afternoon")]
    [InlineData(null, "Scene " + SceneForeignId)]
    [InlineData("   ", "Scene " + SceneForeignId)]
    public void AnExclusionNamesTheSceneItsTypeAndATitleThatIsNeverBlank(string? title, string sent)
    {
        var body = ComposedBody.Of(WhisparrBodyProjector.SceneExclusion(SceneForeignId, title));

        Assert.Equal(["foreignId", "movieTitle", "type"], body.Select(member => member.Key).Order());
        Assert.Equal(SceneForeignId, body["foreignId"]!.GetValue<string>());
        Assert.Equal(sent, body["movieTitle"]!.GetValue<string>());
        Assert.Equal("scene", body["type"]!.GetValue<string>());
    }

    // Whisparr puts the body in place of the row.
    [Fact]
    public void TheBodyThatTakesOverAnExclusionNamesItsRowTheSceneAndAPersonsReason()
    {
        var body = ComposedBody.Of(
            WhisparrBodyProjector.PersonsSceneExclusion(57, SceneForeignId, "Poolside Afternoon"));

        Assert.Equal(
            ["foreignId", "id", "movieTitle", "reason", "type"], body.Select(member => member.Key).Order());
        Assert.Equal(57, body["id"]!.GetValue<int>());
        Assert.Equal(SceneForeignId, body["foreignId"]!.GetValue<string>());
        Assert.Equal("Poolside Afternoon", body["movieTitle"]!.GetValue<string>());
        Assert.Equal("scene", body["type"]!.GetValue<string>());
        Assert.Equal("manual", body["reason"]!.GetValue<string>());
    }

    private static IReadOnlyList<JsonObject> EveryEntityAdd() =>
    [
        ComposedBody.Of(WhisparrBodyProjector.AddStudio(StudioForeignId, MonitorScope.FutureScenes, Defaults, Now)),
        ComposedBody.Of(WhisparrBodyProjector.AddStudio(StudioForeignId, MonitorScope.AllScenes, Defaults, Now)),
        ComposedBody.Of(WhisparrBodyProjector.AddPerformer(PerformerForeignId, tracksOnly: false, Defaults)),
        ComposedBody.Of(WhisparrBodyProjector.AddStudio(StudioForeignId, scope: null, Defaults, Now)),
        ComposedBody.Of(WhisparrBodyProjector.AddPerformer(PerformerForeignId, tracksOnly: true, Defaults)),
    ];

    // Serialised with the generated client's own options, read from its own registration, so a test
    // asserts what the instance would send. Options restated here would agree with the test, not the
    // send.
    private static class ComposedBody
    {
        private static readonly JsonSerializerOptions WireOptions = ReadWireOptions();

        public static JsonObject Of<TResource>(TResource resource)
            => JsonNode.Parse(JsonSerializer.Serialize(resource, WireOptions)) as JsonObject
                ?? throw new InvalidOperationException("A composed body serialised to no JSON object.");

        private static JsonSerializerOptions ReadWireOptions()
        {
            var services = new ServiceCollection();
            services.AddWhisparr5(new Whisparr5Options
            {
                BaseUrl = "http://127.0.0.1",
                ApiKey = "unused",
            });

            using var provider = services.BuildServiceProvider();
            return provider.GetRequiredService<JsonSerializerOptionsProvider>().Options;
        }
    }
}
