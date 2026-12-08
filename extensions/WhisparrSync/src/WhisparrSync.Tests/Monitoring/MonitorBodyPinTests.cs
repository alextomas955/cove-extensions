using System.Globalization;
using System.Text.Json.Nodes;
using WhisparrSync.Contracts;
using WhisparrSync.Monitoring;
using WhisparrSync.Tests.TestSupport;
using WhisparrSync.Whisparr;

namespace WhisparrSync.Tests.Monitoring;

// The external facts this product's monitoring rests on, pinned against documents the measured
// build produced. The captured documents are inputs, and every expected value below was written out
// by hand: one computed from the document it checks would agree with that document whatever it said.
//
// A pin that goes red reports that the fact changed. Re-measure it against the new image and
// re-decide the code; never edit the fixture to match. Every fixture file names the build it came
// from.
public sealed class MonitorBodyPinTests
{
    private const string Build = "5.0.0.320";

    private const string StudioFixture = "whisparr-v5-5.0.0.320-studio-resource.json";
    private const string StudioAfterEditorFixture = "whisparr-v5-5.0.0.320-studio-after-editor.json";
    private const string StudioReadDateGateSetFixture =
        "whisparr-v5-5.0.0.320-studio-read-after-date-set.json";
    private const string StudioReadDateGateAbsentFixture =
        "whisparr-v5-5.0.0.320-studio-read-after-date-absent.json";
    private const string MinimalRefusalFixture = "whisparr-v5-5.0.0.320-studio-minimal-refusal.json";
    private const string SchemasFixture = "whisparr-v5-5.0.0.320-resource-schemas.json";
    private const string ImportModesFixture = "whisparr-v5-5.0.0.320-import-modes.json";
    private const string CommandsFixture = "whisparr-v5-5.0.0.320-command-payloads.json";
    private const string SceneAddAcceptedFixture = "whisparr-v5-5.0.0.320-scene-add-accepted.json";
    private const string SceneAddAlreadyHeldFixture = "whisparr-v5-5.0.0.320-scene-add-already-held.json";
    private const string SceneAddUnknownFixture = "whisparr-v5-5.0.0.320-scene-add-unknown-identifier.json";
    private const string SceneAddTitlelessFixture = "whisparr-v5-5.0.0.320-scene-add-titleless-refusal.json";
    private const string SceneAddTitleReplacedFixture = "whisparr-v5-5.0.0.320-scene-add-title-replaced.json";

    // The identifier the entity that was added is named by.
    private const string StudioForeignId = "44e8ac11-9ed4-42e5-a9f4-bc2c138a5a6e";

    // The identifier the scene that was registered twice is named by.
    private const string RegisteredSceneForeignId = "023bacff-8d1d-4f27-bac5-bdaf833f5616";

    // The identifier the registration control used, which no provider lists.
    private const string UnknownSceneForeignId = "00000000-0000-4000-8000-000000000000";

    private static readonly AddDefaults Defaults = new(4, "/config/library");

    private static readonly DateTimeOffset Now = new(2026, 12, 6, 0, 0, 0, TimeSpan.Zero);

    // Measured on the pinned build: a minimal studio add is refused by a validation rule on the
    // quality profile, which a body carrying a profile of zero meets. This product stops a zero
    // profile before it is sent, so the refusal is never the guard.
    [Fact]
    public void AMinimalStudioAddIsRefusedOnItsQualityProfile()
    {
        var refusal = Assert.IsType<JsonObject>(Array(MinimalRefusalFixture).Single());

        Assert.Equal("QualityProfileId", refusal["propertyName"]!.GetValue<string>());
        Assert.Equal("GreaterThanValidator", refusal["errorCode"]!.GetValue<string>());
        Assert.Equal(0, refusal["attemptedValue"]!.GetValue<int>());

        var composed = ComposedBody.Of(WhisparrBodyProjector.AddStudio(
            StudioForeignId, MonitorScope.AllScenes, Defaults, Now));
        Assert.True(composed["qualityProfileId"]!.GetValue<int>() > 0);
        Assert.True(composed.ContainsKey("rootFolderPath"));
        Assert.True(composed.ContainsKey("tags"));
        Assert.Throws<ArgumentOutOfRangeException>(
            () => ComposedBody.Of(WhisparrBodyProjector.AddStudio(
                StudioForeignId, MonitorScope.AllScenes, new AddDefaults(0, "/config/library"), Now)));
    }

    // Measured on the pinned build: the scene add fails on an empty title rather than an absent
    // one.
    [Fact]
    public void ASceneRegistrationCarryingNoTitleIsRefused()
    {
        var refusal = Assert.IsType<JsonObject>(Array(SceneAddTitlelessFixture).Single());

        Assert.Equal("Title", refusal["propertyName"]!.GetValue<string>());
        Assert.Equal("NotEmptyValidator", refusal["errorCode"]!.GetValue<string>());
        Assert.Equal("'Title' must not be empty.", refusal["errorMessage"]!.GetValue<string>());

        var composed = ComposedBody.Of(WhisparrBodyProjector.AddScene(RegisteredSceneForeignId, Defaults));
        Assert.False(
            string.IsNullOrWhiteSpace(composed["title"]?.GetValue<string>()),
            $"the scene registration omits the member {Build} refuses an empty one on");
    }

    // Measured on the pinned build: a second registration of one scene and a registration of a
    // well-formed identifier no provider lists answer the same status and the same content type.
    // The error code member is what tells them apart, so a run classifies on it.
    [Fact]
    public void ASceneTheInstanceAlreadyHoldsIsNamedByAnErrorCodeTheControlDoesNotCarry()
    {
        var alreadyHeld = Assert.IsType<JsonObject>(Array(SceneAddAlreadyHeldFixture).Single());
        var unknown = Assert.IsType<JsonObject>(Array(SceneAddUnknownFixture).Single());

        Assert.Equal("ForeignId", alreadyHeld["propertyName"]!.GetValue<string>());
        Assert.Equal("MovieExistsValidator", alreadyHeld["errorCode"]!.GetValue<string>());
        Assert.Equal(
            "This item has already been added", alreadyHeld["errorMessage"]!.GetValue<string>());
        Assert.Equal(
            RegisteredSceneForeignId, alreadyHeld["attemptedValue"]!.GetValue<string>());

        Assert.Equal("MetadataSource", unknown["propertyName"]!.GetValue<string>());
        Assert.Equal(
            "A movie with this ID was not found. Path: ", unknown["errorMessage"]!.GetValue<string>());
        Assert.Equal(UnknownSceneForeignId, unknown["attemptedValue"]!.GetValue<string>());
        Assert.False(
            unknown.ContainsKey("errorCode"),
            $"{Build} names the control by an error code, so the two are no longer told apart on it");
    }

    // Measured on the pinned build: the instance replaces the title a registration carried with its
    // own resolution of the identifier, along with the folder it chose and the studio it attributed.
    [Fact]
    public void TheInstanceReplacesTheTitleASceneRegistrationCarried()
    {
        var registered = Object(SceneAddTitleReplacedFixture);
        const string sentAsTitle = "027393c9-e589-4548-8a7f-c04292a9de14";

        Assert.Equal(sentAsTitle, registered["foreignId"]!.GetValue<string>());
        Assert.Equal("Nadia Noel", registered["title"]!.GetValue<string>());
        Assert.NotEqual(sentAsTitle, registered["title"]!.GetValue<string>());
        Assert.Equal("1000 Facials", registered["studioTitle"]!.GetValue<string>());
        Assert.DoesNotContain(
            sentAsTitle, registered["title"]!.GetValue<string>(), StringComparison.Ordinal);
    }

    // Measured on the pinned build: the echo carries no top-level suppression member and keeps the
    // add-options one.
    [Fact]
    public void AnAcceptedSceneRegistrationEchoesTheSuppressionFlagSet()
    {
        var registered = Object(SceneAddAcceptedFixture);
        var echoed = Assert.IsType<JsonObject>(registered["addOptions"]);

        Assert.Equal(RegisteredSceneForeignId, registered["foreignId"]!.GetValue<string>());
        Assert.Equal("scene", registered["itemType"]!.GetValue<string>());
        Assert.True(registered["monitored"]!.GetValue<bool>());
        Assert.False(echoed["searchForMovie"]!.GetValue<bool>());
        Assert.Equal("sceneOnly", echoed["monitor"]!.GetValue<string>());
        Assert.Equal("manual", echoed["addMethod"]!.GetValue<string>());
        Assert.False(
            registered.ContainsKey("searchOnAdd"),
            $"{Build} now echoes the top-level flag, so the echo is evidence about it");
    }

    // Measured on the pinned build: the date gate is sent as an instant and held as a date, so a
    // caller comparing the two has to compare dates.
    [Fact]
    public void TheDateGateIsHeldInADifferentSpellingFromTheOneItIsSentIn()
    {
        var sent = ComposedBody
            .Of(WhisparrBodyProjector.AddStudio(StudioForeignId, MonitorScope.FutureScenes, Defaults, Now))
            ["afterDate"]!
            .GetValue<string>();
        var held = Object(StudioFixture)["afterDate"]!.GetValue<string>();

        Assert.Equal("2026-12-06T00:00:00Z", sent);
        Assert.Equal("2026-12-06", held);
        Assert.NotEqual(sent, held);
        Assert.Equal(
            DateTimeOffset.Parse(sent, CultureInfo.InvariantCulture).Date,
            DateTime.Parse(held, CultureInfo.InvariantCulture).Date);
    }

    // Measured on the pinned build from two reads of one studio, added once with the date gate and
    // once without it. The read without one carries the member as null rather than omitting it, so
    // the scope reading has to take a null value and an absent member as the same answer.
    // The gate's value is transcribed here and read nowhere else.
    [Fact]
    public void AStudioReadCarriesTheDateGateAsNullWhenNoneWasSet()
    {
        var set = Object(StudioReadDateGateSetFixture);
        var absent = Object(StudioReadDateGateAbsentFixture);

        Assert.Equal("2026-12-07", set["afterDate"]!.GetValue<string>());

        Assert.True(absent.ContainsKey("afterDate"));
        Assert.Null(absent["afterDate"]);

        // One entity, one difference: the member the two scopes are told apart by.
        Assert.Equal(StudioForeignId, set["foreignId"]!.GetValue<string>());
        Assert.Equal(StudioForeignId, absent["foreignId"]!.GetValue<string>());
        Assert.Equal(
            set.Select(member => member.Key).Order(),
            absent.Select(member => member.Key).Order());

        Assert.Equal(
            MonitorScope.FutureScenes,
            MonitoringProjector.ScopeIn(WhisparrEntityKind.Studio, monitored: true, set.ToJsonString()));
        Assert.Equal(
            MonitorScope.AllScenes,
            MonitoringProjector.ScopeIn(WhisparrEntityKind.Studio, monitored: true, absent.ToJsonString()));
    }

    // Measured on the pinned build: a just-added entity reports a catalogue of zero before anything
    // has read one, so a count taken then would be a confident zero this product cannot support.
    [Fact]
    public void AFreshlyAddedEntityReportsNoCatalogueAtAll()
    {
        var studio = Object(StudioFixture);

        Assert.Equal(0, studio["sceneCount"]!.GetValue<int>());
        Assert.Equal(0, studio["totalSceneCount"]!.GetValue<int>());
    }

    // Measured on the pinned build from the entity read before and after a flip carrying the id
    // array and the flag: the flag is the only difference.
    [Fact]
    public void TheEditorLeavesEveryFieldTheRequestDoesNotName()
    {
        AssertOnlyTheFlagChanged(Object(StudioFixture), Object(StudioAfterEditorFixture));

        Assert.Equal(
            ["monitored", "studioIds"],
            ComposedBody.Of(WhisparrBodyProjector.SetStudioMonitored(1, monitored: false))
                .Select(member => member.Key)
                .Order());
    }

    // Measured against the contract the pinned build publishes. The date gate is declared on the
    // studio, the performer and the studio editor resources. Widening a scope is the gate's
    // removal, which the editor reads as a member to leave alone, so a scope change composes on
    // the whole studio resource. The flags a tracking add sets are declared on both entity
    // resources, so none of them is a member the instance discards.
    [Fact]
    public void TheMembersTheComposedBodiesNameAreDeclaredWhereTheyAreSent()
    {
        var schemas = Object(SchemasFixture);

        Assert.Equal(210, schemas["schemaCount"]!.GetValue<int>());
        Assert.True(Declares(schemas, "StudioResource", "afterDate"));
        Assert.True(Declares(schemas, "PerformerResource", "afterDate"));
        Assert.True(Declares(schemas, "StudioEditorResource", "afterDate"));
        foreach (var resource in new[] { "StudioResource", "PerformerResource" })
        {
            Assert.True(Declares(schemas, resource, "monitored"));
            Assert.True(Declares(schemas, resource, "searchOnAdd"));
            Assert.True(Declares(schemas, resource, "whisparrMonitorNewItems"));
            Assert.True(Declares(schemas, resource, "moviesMonitored"));
            Assert.False(Declares(schemas, resource, "addOptions"));
        }
    }

    // Transcribed from the interface bundle the pinned build ships.
    [Fact]
    public void ThreeImportModesAreOfferedAndNoInPlaceOne()
    {
        Assert.Equal(["chooseImportMode", "move", "copy"], Keys(ImportModesFixture, "key"));

        // The first is a placeholder the interface renders unselectable, so two are reachable.
        Assert.True(Array(ImportModesFixture)[0]!["disabled"]!.GetValue<bool>());
        Assert.Equal("HardlinkCopyFiles", Array(ImportModesFixture)[2]!["label"]!.GetValue<string>());
    }

    // Transcribed from the interface bundle the pinned build ships. Each entity command binds an id
    // array.
    [Fact]
    public void TheEntityCommandPayloadsCarryAnIdArray()
    {
        var commands = Array(CommandsFixture)
            .ToDictionary(
                entry => ((JsonObject)entry!)["name"]!.GetValue<string>(),
                entry => (JsonObject)entry!,
                StringComparer.Ordinal);

        Assert.Equal(["PerformersSearch", "RefreshStudios", "StudiosSearch"], commands.Keys.Order());

        Assert.IsType<JsonArray>(commands["StudiosSearch"]["studioIds"]);
        Assert.IsType<JsonArray>(commands["RefreshStudios"]["studioIds"]);
        Assert.IsType<JsonArray>(commands["PerformersSearch"]["performerIds"]);
    }

    private static void AssertOnlyTheFlagChanged(JsonObject before, JsonObject after)
    {
        Assert.Equal(
            before.Select(member => member.Key).Order(),
            after.Select(member => member.Key).Order());
        Assert.NotEqual(
            before["monitored"]!.GetValue<bool>(), after["monitored"]!.GetValue<bool>());

        // The cover's local file name changed between the two captured reads while its hash and
        // remote address did not: the instance finished storing the logo in between, which no
        // request body names.
        foreach (var member in before.Where(member => member.Key is not ("monitored" or "images")))
        {
            Assert.Equal(
                member.Value?.ToJsonString(),
                after[member.Key]?.ToJsonString());
        }
    }

    private static bool Declares(JsonObject schemas, string schema, string property)
        => ((JsonObject)schemas[schema]!)["properties"] is JsonObject properties
            && properties.ContainsKey(property);

    private static IReadOnlyList<string> Keys(string fixtureName, string member)
        => [.. Array(fixtureName).Select(entry => ((JsonObject)entry!)[member]!.GetValue<string>())];

    private static JsonObject Object(string fixtureName)
        => Assert.IsType<JsonObject>(JsonNode.Parse(ProbeFixtures.Read(fixtureName)));

    private static JsonArray Array(string fixtureName)
        => Assert.IsType<JsonArray>(JsonNode.Parse(ProbeFixtures.Read(fixtureName)));
}
