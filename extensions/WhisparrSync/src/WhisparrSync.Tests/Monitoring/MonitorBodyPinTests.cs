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
    private const string SceneAddTitlelessFixture = "whisparr-v5-5.0.0.320-scene-add-titleless-refusal.json";

    // The identifier the entity that was added is named by.
    private const string StudioForeignId = "44e8ac11-9ed4-42e5-a9f4-bc2c138a5a6e";

    // The identifier the scene that was registered twice is named by.
    private const string RegisteredSceneForeignId = "023bacff-8d1d-4f27-bac5-bdaf833f5616";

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

        var composed = ComposedBody.Of(WhisparrBodyProjector.AddScene(RegisteredSceneForeignId, monitored: false, Defaults));
        Assert.False(
            string.IsNullOrWhiteSpace(composed["title"]?.GetValue<string>()),
            $"the scene registration omits the member {Build} refuses an empty one on");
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

    // Measured on the pinned build from the entity read before and after a flip carrying the id
    // array and the flag: the flag is the only difference. That measurement covers a flip naming
    // only the flag. The flip sent now also names whisparrMonitorNewItems, which no fixture measures:
    // the editor's source applies that member when present, as it does the flag. The flip still
    // names no profile, root folder, tags or date gate.
    [Fact]
    public void TheEditorLeavesEveryFieldTheRequestDoesNotName()
    {
        AssertOnlyTheFlagChanged(Object(StudioFixture), Object(StudioAfterEditorFixture));

        Assert.Equal(
            ["monitored", "studioIds", "whisparrMonitorNewItems"],
            ComposedBody.Of(WhisparrBodyProjector.SetStudioMonitored(1, monitored: false))
                .Select(member => member.Key)
                .Order());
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

    private static JsonObject Object(string fixtureName)
        => Assert.IsType<JsonObject>(JsonNode.Parse(ProbeFixtures.Read(fixtureName)));

    private static JsonArray Array(string fixtureName)
        => Assert.IsType<JsonArray>(JsonNode.Parse(ProbeFixtures.Read(fixtureName)));
}
