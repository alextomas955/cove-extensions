using System.Text.Json;
using System.Text.Json.Nodes;
using Microsoft.Extensions.DependencyInjection;
using Whisparr5.Net;
using Whisparr5.Net.Client;
using WhisparrSync.Contracts;
using WhisparrSync.Whisparr;

namespace WhisparrSync.Tests.Whisparr;

// No case covers a scene released exactly on the date an add names: Whisparr decides that, and
// nothing here depends on it.
public sealed class WhisparrBodyProjectorTests
{
    private const string StudioForeignId = "44e8ac11-9ed4-42e5-a9f4-bc2c138a5a6e";

    private const string PerformerForeignId = "9f0d6f27-1f3a-4a5f-8b21-6b2d3a5f9c10";

    private const string SceneForeignId = "3c0a6b21-9f7d-4c58-a3e2-71b0d4f5e8a9";

    private static readonly DateTimeOffset Now = new(2026, 9, 2, 14, 30, 5, TimeSpan.Zero);

    private static readonly AddDefaults Defaults = new(4, "/config/library");

    // Whisparr ignores an empty gate on an add, so only leaving it out expresses the wider scope.
    [Fact]
    public void TheAddTimeGateIsPresentForTheNarrowerScopeAndAbsentForTheWider()
    {
        Assert.All(
            [
                ComposedBody.Of(WhisparrBodyProjector.AddStudio(StudioForeignId, MonitorScope.FutureScenes, Defaults, Now)),
                ComposedBody.Of(
                    WhisparrBodyProjector.AddPerformer(PerformerForeignId, MonitorScope.FutureScenes, Defaults, Now)),
            ],
            body => Assert.Equal("2026-09-02T00:00:00Z", body["afterDate"]?.GetValue<string>()));
        Assert.All(
            [
                ComposedBody.Of(WhisparrBodyProjector.AddStudio(StudioForeignId, MonitorScope.AllScenes, Defaults, Now)),
                ComposedBody.Of(
                    WhisparrBodyProjector.AddPerformer(PerformerForeignId, MonitorScope.AllScenes, Defaults, Now)),
            ],
            body => Assert.False(body.ContainsKey("afterDate")));
    }

    // Both columns are NOT NULL in Whisparr's database with no validation in front of them, so a
    // missing value is answered with a raw database message.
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

    // Whisparr accepts a zero profile id and echoes it back, and the entity can then never download
    // anything.
    [Fact]
    public void AnAddComposedWithAProfileTheInstanceWouldNeverActOnIsRefused()
    {
        var unusable = new AddDefaults(0, "/config/library");

        Assert.Throws<ArgumentOutOfRangeException>(
            () => ComposedBody.Of(WhisparrBodyProjector.AddStudio(StudioForeignId, MonitorScope.AllScenes, unusable, Now)));
        Assert.Throws<ArgumentOutOfRangeException>(
            () => ComposedBody.Of(WhisparrBodyProjector.AddPerformer(PerformerForeignId, MonitorScope.AllScenes, unusable, Now)));
        Assert.Throws<ArgumentOutOfRangeException>(
            () => ComposedBody.Of(WhisparrBodyProjector.AddScene(SceneForeignId, monitored: false, unusable, folder: null)));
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
        Assert.Equal("scene", body["itemType"]!.GetValue<string>());
        Assert.Equal("sceneOnly", addOptions["monitor"]!.GetValue<string>());
        Assert.Equal("manual", addOptions["addMethod"]!.GetValue<string>());
        Assert.False(addOptions["searchForMovie"]!.GetValue<bool>());
        Assert.False(body.ContainsKey("searchOnAdd"));
    }

    // Whisparr takes the root from the path. The root sent beside it says which of its roots was meant.
    [Fact]
    public void ASceneAddNamesAFolderOnlyWhereCoveHasItsFile()
    {
        const string Folder = "/config/library/a studio";

        var placed = ComposedBody.Of(
            WhisparrBodyProjector.AddScene(SceneForeignId, monitored: false, Defaults, Folder));
        var unplaced = ComposedBody.Of(
            WhisparrBodyProjector.AddScene(SceneForeignId, monitored: false, Defaults, folder: null));

        Assert.Equal(
            (Folder, "/config/library"),
            (placed["path"]!.GetValue<string>(), placed["rootFolderPath"]!.GetValue<string>()));
        Assert.False(unplaced.ContainsKey("path"));
    }

    // Whisparr takes the title as movieTitle, refuses a blank one, and fills in the reason itself.
    [Theory]
    [InlineData("Poolside Afternoon", false, "Poolside Afternoon")]
    [InlineData(null, false, "Scene " + SceneForeignId)]
    [InlineData("   ", false, "Scene " + SceneForeignId)]
    [InlineData(null, true, "Movie " + SceneForeignId)]
    public void AnExclusionNamesTheItemItsTypeAndATitleThatIsNeverBlank(string? title, bool movie, string sent)
    {
        var body = ComposedBody.Of(WhisparrBodyProjector.SceneExclusion(
            SceneForeignId, title, movie ? WhisparrItemType.Movie : WhisparrItemType.Scene));

        Assert.Equal(["foreignId", "movieTitle", "type"], body.Select(member => member.Key).Order());
        Assert.Equal(SceneForeignId, body["foreignId"]!.GetValue<string>());
        Assert.Equal(sent, body["movieTitle"]!.GetValue<string>());
        Assert.Equal(movie ? "movie" : "scene", body["type"]!.GetValue<string>());
    }

    // Whisparr puts the body in place of the row.
    [Fact]
    public void TheBodyThatTakesOverAnExclusionNamesItsRowTheSceneAndAPersonsReason()
    {
        var body = ComposedBody.Of(
            WhisparrBodyProjector.PersonsSceneExclusion(
                57, SceneForeignId, "Poolside Afternoon", WhisparrItemType.Scene));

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
        ComposedBody.Of(WhisparrBodyProjector.AddPerformer(PerformerForeignId, MonitorScope.AllScenes, Defaults, Now)),
        ComposedBody.Of(WhisparrBodyProjector.AddStudio(StudioForeignId, scope: null, Defaults, Now)),
        ComposedBody.Of(WhisparrBodyProjector.AddPerformer(PerformerForeignId, scope: null, Defaults, Now)),
    ];

    // Serialized with the generated client's own options, so a case reads what Whisparr would be
    // sent.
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
