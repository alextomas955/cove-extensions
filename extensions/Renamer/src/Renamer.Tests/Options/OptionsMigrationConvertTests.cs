using System.Text.Json;
using System.Text.Json.Nodes;
using Renamer.Options;

namespace Renamer.Tests.Options;

public sealed class OptionsMigrationConvertTests
{
    private const string LegacyBlob = """
        {
          "FilenameTemplate": "$title",
          "Tags": { "Separator": "_", "Whitelist": ["anime"], "Blacklist": ["raw"] },
          "Performers": { "Separator": " & ", "Whitelist": ["Ann"], "Blacklist": ["Bob"] },
          "ExcludeTags": ["spoiler"],
          "TagDestinations": { "drama": "/drama" }
        }
        """;

    private static readonly (int Id, string Name)[] Tags =
        [(11, "anime"), (12, "raw"), (13, "spoiler"), (14, "drama")];

    private static readonly (int Id, string Name)[] Performers = [(21, "Ann"), (22, "Bob")];

    private static JsonObject Converted(
        string json,
        IReadOnlyList<(int Id, string Name)>? tags = null,
        IReadOnlyList<(int Id, string Name)>? performers = null)
        => (JsonObject)JsonNode.Parse(
            OptionsMigration.Convert(json, tags ?? Tags, performers ?? Performers).Json)!;

    [Fact]
    public void EveryLegacySite_BecomesIds_AndTheLegacyKeyIsGone()
    {
        var root = Converted(LegacyBlob);

        Assert.Equal([11], Ids(root["Tags"]!["WhitelistIds"]));
        Assert.Equal([12], Ids(root["Tags"]!["BlacklistIds"]));
        Assert.Equal([21], Ids(root["Performers"]!["WhitelistIds"]));
        Assert.Equal([22], Ids(root["Performers"]!["BlacklistIds"]));
        Assert.Equal([13], Ids(root["ExcludeTagIds"]));
        Assert.Equal("/drama", (string?)root["TagDestinations"]!["14"]);

        Assert.Null(root["Tags"]!.AsObject().FirstOrDefault(e => e.Key == "Whitelist").Value);
        Assert.Null(root["Tags"]!.AsObject().FirstOrDefault(e => e.Key == "Blacklist").Value);
        Assert.False(root.ContainsKey("ExcludeTags"));
        Assert.False(root["TagDestinations"]!.AsObject().ContainsKey("drama"));
    }

    [Fact]
    public void UnmodelledKeys_SurviveVerbatim()
    {
        // A key this version does not know must survive.
        var root = Converted("""
            {
              "FilenameTemplate": "$title",
              "SomethingThisConverterNeverHeardOf": { "deep": [1, 2] },
              "ExcludeTags": ["spoiler"]
            }
            """);

        Assert.Equal("$title", (string?)root["FilenameTemplate"]);
        Assert.Equal("[1,2]", root["SomethingThisConverterNeverHeardOf"]!["deep"]!.ToJsonString());
    }

    [Fact]
    public void SiblingOptionsInsideAConvertedGroup_AreUntouched()
    {
        var root = Converted(LegacyBlob);

        Assert.Equal("_", (string?)root["Tags"]!["Separator"]);
        Assert.Equal(" & ", (string?)root["Performers"]!["Separator"]);
    }

    [Fact]
    public void UnresolvableName_IsDroppedAndReported()
    {
        var conversion = OptionsMigration.Convert(
            """{ "ExcludeTags": ["gone", "spoiler"] }""", Tags, Performers);

        var root = (JsonObject)JsonNode.Parse(conversion.Json)!;
        Assert.Equal([13], Ids(root["ExcludeTagIds"]));
        Assert.Equal("gone", Assert.Single(conversion.DroppedNames));
    }

    [Fact]
    public void UnresolvableDestinationKey_IsDroppedAndReported()
    {
        var conversion = OptionsMigration.Convert(
            """{ "TagDestinations": { "gone": "/g", "drama": "/drama" } }""", Tags, Performers);

        var root = (JsonObject)JsonNode.Parse(conversion.Json)!;
        Assert.Equal("/drama", (string?)root["TagDestinations"]!["14"]);
        Assert.Single(root["TagDestinations"]!.AsObject());
        Assert.Equal("gone", Assert.Single(conversion.DroppedNames));
    }

    [Fact]
    public void CaseVariantsOfOneName_CollapseToTheLowestId_AndAreReported()
    {
        // The rule can hold one id only. The lowest, so the choice does not depend on the order of the rows.
        (int, string)[] rows = [(31, "Anime"), (12, "anime"), (44, "ANIME")];

        var conversion = OptionsMigration.Convert("""{ "ExcludeTags": ["anime"] }""", rows, []);

        var root = (JsonObject)JsonNode.Parse(conversion.Json)!;
        Assert.Equal([12], Ids(root["ExcludeTagIds"]));

        var collapse = Assert.Single(conversion.CaseCollapses);
        Assert.Equal("anime", collapse.Name);
        Assert.Equal(12, collapse.MatchedId);
        Assert.Equal([31, 44], collapse.AlsoMatchedIds.Order());
    }

    [Fact]
    public void SingleMatch_ReportsNoCollapse()
    {
        var conversion = OptionsMigration.Convert("""{ "ExcludeTags": ["spoiler"] }""", Tags, Performers);

        Assert.Empty(conversion.CaseCollapses);
    }

    [Fact]
    public void TwoDestinationKeysResolvingToOneId_KeepTheFirstAndReportTheOther()
    {
        // The first matching rule wins, so stored order decides which one stays.
        (int, string)[] rows = [(14, "drama"), (14, "DRAMA")];

        var conversion = OptionsMigration.Convert(
            """{ "TagDestinations": { "drama": "/first", "DRAMA": "/second" } }""", rows, []);

        var root = (JsonObject)JsonNode.Parse(conversion.Json)!;
        Assert.Equal("/first", (string?)root["TagDestinations"]!["14"]);

        var discarded = Assert.Single(conversion.DiscardedDestinations);
        Assert.Equal("DRAMA", discarded.Key);
        Assert.Equal(14, discarded.Id);
        Assert.Equal("drama", discarded.ClaimedBy);
    }

    [Fact]
    public void TwoNameListEntriesResolvingToOneId_AreNotDuplicated()
    {
        (int, string)[] rows = [(13, "spoiler"), (13, "SPOILER")];

        var conversion = OptionsMigration.Convert(
            """{ "ExcludeTags": ["spoiler", "SPOILER"] }""", rows, []);

        var root = (JsonObject)JsonNode.Parse(conversion.Json)!;
        Assert.Equal([13], Ids(root["ExcludeTagIds"]));
    }

    [Fact]
    public void LegacyKeyInAnotherCasing_IsConverted_AndItsOriginalSpellingRemoved()
    {
        var root = Converted("""{ "tags": { "whitelist": ["anime"] }, "excludeTags": ["spoiler"] }""");

        Assert.Equal([11], Ids(root["tags"]!["WhitelistIds"]));
        Assert.False(root["tags"]!.AsObject().ContainsKey("whitelist"));
        Assert.Equal([13], Ids(root["ExcludeTagIds"]));
        Assert.False(root.ContainsKey("excludeTags"));
    }

    [Fact]
    public void ConvertedBlob_BindsToTheCurrentModel()
    {
        // Both halves run, because a destination stored as a plain string does not bind either.
        var named = OptionsMigration.Convert(LegacyBlob, Tags, Performers);
        var conversion = OptionsMigration.ConvertDestinationsToRoots(named.Json, ["/drama"]);

        var options = JsonSerializer.Deserialize<RenamerOptions>(
            conversion.Json, RenamerOptions.JsonOptions);

        Assert.NotNull(options);
        Assert.Equal([11], options!.Tags.WhitelistIds);
        Assert.Equal([12], options.Tags.BlacklistIds);
        Assert.Equal([21], options.Performers.WhitelistIds);
        Assert.Equal([22], options.Performers.BlacklistIds);
        Assert.Equal([13], options.ExcludeTagIds);
        Assert.Equal("/drama", options.TagDestinations[14].Root);
        Assert.Equal("$title", options.FilenameTemplate);
    }

    [Fact]
    public void ConvertingTwice_IsAStableNoOp()
    {
        var once = OptionsMigration.Convert(LegacyBlob, Tags, Performers).Json;
        var twice = OptionsMigration.Convert(once, Tags, Performers);

        Assert.False(OptionsMigration.Scan(once).Any);
        Assert.Empty(twice.DroppedNames);
        Assert.Equal(
            JsonNode.Parse(once)!.ToJsonString(),
            JsonNode.Parse(twice.Json)!.ToJsonString());
    }

    [Theory]
    [InlineData("drama", 14)]
    [InlineData("DRAMA", 14)]
    [InlineData("dRaMa", 14)]
    [InlineData("drama ", null)]
    public void AStoredNameResolves_RegardlessOfLetterCase(string stored, int? expected)
    {
        // Rules by name ignored case, and never trimmed a name.
        var conversion = OptionsMigration.Convert(
            $$"""{ "ExcludeTags": ["{{stored}}"] }""", Tags, Performers);

        var options = JsonSerializer.Deserialize<RenamerOptions>(
            conversion.Json, RenamerOptions.JsonOptions)!;

        Assert.Equal(expected is null ? [] : (int[])[expected.Value], options.ExcludeTagIds);
    }

    [Fact]
    public void ARuleThatCoveredCaseVariantRows_ReportsTheNarrowing_AndPicksTheRowByData()
    {
        // In Cove two performers can share a name with different disambiguations. The rule covered all of them and
        // now covers one, and only this report shows it. No rule names "Dupe", so it must not be reported.
        (int, string)[] rows = [(70, "Ada Vex"), (71, "ada vex"), (72, "Ada Vex"), (80, "Dupe"), (81, "dupe")];
        const string blob =
            """{ "Performers": { "Whitelist": ["Ada Vex", "ada vex"], "Blacklist": ["ADA VEX"] } }""";

        var conversion = OptionsMigration.Convert(blob, Tags, rows);

        Assert.Equal(
            ["ADA VEX", "Ada Vex", "ada vex"],
            conversion.CaseCollapses.Select(c => c.Name).Order(StringComparer.Ordinal));
        Assert.All(
            conversion.CaseCollapses,
            c =>
            {
                Assert.Equal(70, c.MatchedId);
                Assert.Equal([71, 72], c.AlsoMatchedIds.Order());
            });
        Assert.Empty(conversion.DroppedNames);

        (int, string)[] descending =
            [(81, "dupe"), (80, "Dupe"), (72, "Ada Vex"), (71, "ada vex"), (70, "Ada Vex")];

        Assert.All(
            OptionsMigration.Convert(blob, Tags, descending).CaseCollapses,
            c =>
            {
                Assert.Equal(70, c.MatchedId);
                Assert.Equal([71, 72], c.AlsoMatchedIds.Order());
            });
    }

    [Fact]
    public void EveryDroppedName_AcrossAllSixSites_IsReported()
    {
        const string blob = """
            {
              "Performers": { "Whitelist": ["Nobody"], "Blacklist": ["Nobody Else"] },
              "Tags": { "Whitelist": ["ghost-a"], "Blacklist": ["ghost-b"] },
              "TagDestinations": { "ghost-c": "/media/x" },
              "ExcludeTags": ["ghost-d"]
            }
            """;

        var conversion = OptionsMigration.Convert(blob, Tags, Performers);

        Assert.Equal(
            ["Nobody", "Nobody Else", "ghost-a", "ghost-b", "ghost-c", "ghost-d"],
            conversion.DroppedNames.Order(StringComparer.Ordinal));

        var root = (JsonObject)JsonNode.Parse(conversion.Json)!;
        Assert.Empty(Ids(root["Tags"]!["WhitelistIds"]));
        Assert.Empty(Ids(root["Tags"]!["BlacklistIds"]));
        Assert.Empty(Ids(root["Performers"]!["WhitelistIds"]));
        Assert.Empty(Ids(root["Performers"]!["BlacklistIds"]));
        Assert.Empty(Ids(root["ExcludeTagIds"]));
        Assert.Empty(root["TagDestinations"]!.AsObject());
    }

    private static int[] Ids(JsonNode? node) => [.. node!.AsArray().Select(n => (int)n!)];
}
