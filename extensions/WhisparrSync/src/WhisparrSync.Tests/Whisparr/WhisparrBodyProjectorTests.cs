using System.Text.Json;
using System.Text.Json.Nodes;
using Microsoft.Extensions.DependencyInjection;
using Whisparr5.Net;
using Whisparr5.Net.Client;
using WhisparrSync.Contracts;
using WhisparrSync.Whisparr;

namespace WhisparrSync.Tests.Whisparr;

// The editor bodies are asserted on their key set, not only on their values. Every other field of
// the editor resource is nullable and an omitted one is not applied, so a key present by
// accident overwrites a value the user chose. Nothing here asserts what happens to a scene released
// exactly on the add-time boundary date: the instance classifies that date and no behaviour of this
// product depends on it.
public sealed class WhisparrBodyProjectorTests
{
    private const string StudioForeignId = "44e8ac11-9ed4-42e5-a9f4-bc2c138a5a6e";

    private const string PerformerForeignId = "9f0d6f27-1f3a-4a5f-8b21-6b2d3a5f9c10";

    private const string SceneForeignId = "3c0a6b21-9f7d-4c58-a3e2-71b0d4f5e8a9";

    private static readonly DateTimeOffset Now = new(2026, 9, 2, 14, 30, 5, TimeSpan.Zero);

    private static readonly AddDefaults Defaults = new(4, "/config/library");

    // An unmonitored entity that kept whisparrMonitorNewItems on would want new scenes again as
    // soon as anything turned its flag back on.
    [Fact]
    public void TheStudioUnmonitorCarriesTheIdArrayAndBothFlagsOffAndNothingElse()
    {
        var body = ComposedBody.Of(WhisparrBodyProjector.SetStudioMonitored(4, monitored: false));

        Assert.Equal(
            ["monitored", "studioIds", "whisparrMonitorNewItems"],
            body.Select(member => member.Key).Order());
        Assert.Equal([4], Assert.IsType<JsonArray>(body["studioIds"]).Select(id => id!.GetValue<int>()));
        Assert.False(body["monitored"]!.GetValue<bool>());
        Assert.False(body["whisparrMonitorNewItems"]!.GetValue<bool>());
    }

    [Fact]
    public void ThePerformerUnmonitorCarriesTheIdArrayAndBothFlagsOffAndNothingElse()
    {
        var body = ComposedBody.Of(WhisparrBodyProjector.SetPerformerMonitored(11, monitored: false));

        Assert.Equal(
            ["monitored", "performerIds", "whisparrMonitorNewItems"],
            body.Select(member => member.Key).Order());
        Assert.Equal(
            [11],
            Assert.IsType<JsonArray>(body["performerIds"]).Select(id => id!.GetValue<int>()));
        Assert.False(body["monitored"]!.GetValue<bool>());
        Assert.False(body["whisparrMonitorNewItems"]!.GetValue<bool>());
    }

    // An entity added by Track only holds whisparrMonitorNewItems false, so a flip that left it out
    // would monitor an entity that still wants nothing its catalogue sync brings in. One added in the
    // instance's own interface can hold searchOnAdd true, so a flip that left that out would search
    // for every scene the sync brings in.
    [Fact]
    public void TheMonitorFlipWantsWhatTheCatalogueSyncBringsInAndSearchesForNoneOfIt()
    {
        var studio = ComposedBody.Of(WhisparrBodyProjector.SetStudioMonitored(4, monitored: true));
        var performer = ComposedBody.Of(WhisparrBodyProjector.SetPerformerMonitored(11, monitored: true));

        Assert.Equal(
            ["monitored", "searchOnAdd", "studioIds", "whisparrMonitorNewItems"],
            studio.Select(member => member.Key).Order());
        Assert.Equal(
            ["monitored", "performerIds", "searchOnAdd", "whisparrMonitorNewItems"],
            performer.Select(member => member.Key).Order());
        Assert.All(
            [studio, performer],
            body =>
            {
                Assert.True(body["monitored"]!.GetValue<bool>());
                Assert.True(body["whisparrMonitorNewItems"]!.GetValue<bool>());
                Assert.False(body["searchOnAdd"]!.GetValue<bool>());
            });
    }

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

    // The instance clears a gate sent empty and leaves an omitted one alone, so the wider scope has to
    // be present. The search flag is sent off because the instance may hold it on.
    [Theory]
    [InlineData(MonitorScope.FutureScenes, "2026-09-02T14:30:05Z")]
    [InlineData(MonitorScope.AllScenes, "")]
    public void AScopeChangeNamesTheGateAndTheSearchFlagAndNothingElse(MonitorScope scope, string gate)
    {
        var body = ComposedBody.Of(WhisparrBodyProjector.WithScope(4, scope, Now));

        Assert.Equal(
            ["afterDate", "searchOnAdd", "studioIds"], body.Select(member => member.Key).Order());
        Assert.Equal([4], Assert.IsType<JsonArray>(body["studioIds"]).Select(id => id!.GetValue<int>()));
        Assert.Equal(gate, body["afterDate"]!.GetValue<string>());
        Assert.False(body["searchOnAdd"]!.GetValue<bool>());
    }

    [Fact]
    public void AMonitorAtAScopeCarriesTheFlagsAndTheGateInOneBody()
    {
        var body = ComposedBody.Of(
            WhisparrBodyProjector.MonitorStudioAt(4, MonitorScope.FutureScenes, Now));

        Assert.Equal(
            ["afterDate", "monitored", "searchOnAdd", "studioIds", "whisparrMonitorNewItems"],
            body.Select(member => member.Key).Order());
        Assert.Equal("2026-09-02T14:30:05Z", body["afterDate"]!.GetValue<string>());
        Assert.True(body["monitored"]!.GetValue<bool>());
        Assert.True(body["whisparrMonitorNewItems"]!.GetValue<bool>());
        Assert.False(body["searchOnAdd"]!.GetValue<bool>());
    }

    // Presence is asserted apart from the value, because an absent member and a false one read the
    // same off a deserialized object. The studio and performer resources declare a top-level
    // suppression flag and no add-options member, and the scene resource declares the reverse.
    [Fact]
    public void EveryComposedEntityAddCarriesTheTopLevelSuppressionSpelling()
        => Assert.All(EveryEntityAdd(), AssertSuppressedWhereTheResourceDeclaresIt);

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

    // Whisparr changes only what the patch names, so another member would overwrite what a person chose.
    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public void ASceneIsMonitoredWithItsFlagAlone(bool monitored)
    {
        var body = ComposedBody.Of(WhisparrBodyProjector.SceneMonitorPatch(monitored));

        Assert.Equal(["monitored"], body.Select(member => member.Key));
        Assert.Equal(monitored, body["monitored"]!.GetValue<bool>());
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

    private static void AssertSuppressedWhereTheResourceDeclaresIt(JsonObject body)
    {
        Assert.True(body.ContainsKey("searchOnAdd"));
        Assert.False(body["searchOnAdd"]!.GetValue<bool>());

        // These resources declare no add-options member, so one here would be discarded and the
        // suppression never applied.
        Assert.False(body.ContainsKey("addOptions"));
    }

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
