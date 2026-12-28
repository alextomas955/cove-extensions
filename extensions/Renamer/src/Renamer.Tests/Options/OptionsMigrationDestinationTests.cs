using System.Text.Json;
using Renamer.Options;
using Renamer.Tests.TestSupport;

namespace Renamer.Tests.Options;

public sealed class OptionsMigrationDestinationTests
{
    private static readonly string Media = OperatingSystem.IsWindows() ? "G:/media" : "/media";
    private static readonly string Archive = OperatingSystem.IsWindows() ? "I:/archive" : "/archive";
    private static readonly string Elsewhere = OperatingSystem.IsWindows() ? "E:/elsewhere" : "/elsewhere";

    private static readonly string[] LibraryPaths = [Media, Archive];

    // One rule under each library path, and one under none. An empty unorganized route means that there is no
    // route.
    private static string Blob(string unorganized) =>
        $$"""
        {
          "FolderTemplate": "$studio",
          "StudioDestinations": { "101": {{Quoted(Native($"{Archive}/videos"))}} },
          "PathDestinations": [
            { "Pattern": {{Quoted(Native($"{Media}/in"))}}, "Dest": {{Quoted(Native($"{Media}/videos"))}}, "IsRegex": false },
            { "Pattern": {{Quoted(Native($"{Media}/junk"))}}, "Dest": {{Quoted(Native($"{Elsewhere}/off"))}}, "IsRegex": false }
          ],
          "UnorganizedDestination": {{Quoted(unorganized)}}
        }
        """;

    private static readonly string Configured = Blob(Native($"{Media}/unsorted"));

    private static string Native(string path) => path.Replace('/', Path.DirectorySeparatorChar);

    private static string Quoted(string value) => JsonSerializer.Serialize(value);

    private static RenamerOptions Reload(string json) =>
        JsonSerializer.Deserialize<RenamerOptions>(json, RenamerOptions.JsonOptions)!;

    [Fact]
    public void AStoredRoot_BecomesTheLibraryPathHoldingIt_PlusTheRestAndTheOldFolderTemplate()
    {
        // The rule's old folder was its root followed by the default template. A wrong split moves every item the
        // rule matches.
        var converted = OptionsMigration.ConvertDestinationsToRoots(Configured, LibraryPaths);
        var options = Reload(converted.Json);

        Assert.False(converted.Deferred);
        Assert.Equal(Dest.At(Archive, "videos/$studio"), options.StudioDestinations[101]);
        Assert.Equal(Dest.At(Media, "unsorted/$studio"), options.UnorganizedDestination);

        Assert.Equal("$studio", options.FolderTemplate);
        Assert.Equal(string.Empty, options.FolderRoot);
    }

    [Fact]
    public void AStoredRootUnderNoLibraryPath_IsDropped_AndNamedInTheTrail()
    {
        // No library path holds this root, so the rule is dropped and its items follow the default. Only the
        // report shows it.
        var converted = OptionsMigration.ConvertDestinationsToRoots(Configured, LibraryPaths);
        var options = Reload(converted.Json);

        var dropped = Assert.Single(converted.Dropped);
        Assert.Equal("PathDestinations[1]", dropped.Rule);
        Assert.Equal(Native($"{Elsewhere}/off"), dropped.Stored);

        var kept = Assert.Single(options.PathDestinations);
        Assert.Equal(Native($"{Media}/in"), kept.Pattern);
        Assert.Equal(Dest.At(Media, "videos/$studio"), kept.Dest);
    }

    [Fact]
    public void AnEmptyUnorganizedDestination_IsRemoved_SoTheWholeBlobStillBinds()
    {
        // A plain string does not bind to Destination, and the store would answer defaults for every setting. An
        // absent key means the same as the empty value did.
        var converted = OptionsMigration.ConvertDestinationsToRoots(Blob(string.Empty), LibraryPaths);
        var options = Reload(converted.Json);

        Assert.Null(options.UnorganizedDestination);
        using (var raw = JsonDocument.Parse(converted.Json))
        {
            Assert.False(raw.RootElement.TryGetProperty("UnorganizedDestination", out _));
        }

        Assert.Equal(Dest.At(Archive, "videos/$studio"), options.StudioDestinations[101]);
        Assert.Equal(Dest.At(Media, "videos/$studio"), Assert.Single(options.PathDestinations).Dest);

        // It counts as a change on its own, or the value would stay in the store for good.
        var alone = OptionsMigration.ConvertDestinationsToRoots(
            """{ "UnorganizedDestination": "" }""", LibraryPaths);

        Assert.True(alone.Changed);
        Assert.False(alone.Deferred);
        Assert.Null(Reload(alone.Json).UnorganizedDestination);
    }

    [Fact]
    public void WithNoLibraryPathsAtAll_ItConvertsNothing_AndSaysSo()
    {
        // An empty list can mean that Cove has not supplied its paths yet. Converting would drop every rule.
        var converted = OptionsMigration.ConvertDestinationsToRoots(Configured, []);

        Assert.True(converted.Deferred);
        Assert.False(converted.Changed);
        Assert.Equal(Configured, converted.Json);
    }

    [Theory]
    [InlineData("\"D:/library/videos\"", true)]
    [InlineData("\"\"", true)]
    [InlineData("{ \"Root\": \"D:/library\", \"Template\": \"videos\" }", false)]
    [InlineData("null", false)]
    [InlineData("7", false)]
    [InlineData("true", false)]
    [InlineData("[ \"D:/library/videos\" ]", false)]
    public void AStoredValue_IsWorkForThisHalf_ExactlyWhenItIsAString(string valueJson, bool isWork)
    {
        // Without library paths Deferred is true exactly when there is something to convert. The settings endpoint
        // refuses a save while HasLegacyDestinations is true, so the two must agree.
        string json = $$"""{ "StudioDestinations": { "101": {{valueJson}} } }""";

        Assert.Equal(isWork, OptionsMigration.ConvertDestinationsToRoots(json, []).Deferred);
        Assert.Equal(isWork, OptionsMigration.HasLegacyDestinations(json));
    }

    [Theory]
    [InlineData("""{ "TagDestinations": { "7": "D:/a" } }""")]
    [InlineData("""{ "PathDestinations": [ { "Pattern": "D:/in", "Dest": "D:/a" } ] }""")]
    [InlineData("""{ "UnorganizedDestination": "D:/a" }""")]
    [InlineData("""{ "studiodestinations": { "101": "D:/a" } }""")]
    [InlineData("""{ "pathDestinations": [ { "pattern": "D:/in", "dest": "D:/a" } ] }""")]
    [InlineData("""{ "unorganizeddestination": "D:/a" }""")]
    public void EveryPlaceThisHalfRewrites_CountsAsWork(string json)
    {
        Assert.True(OptionsMigration.ConvertDestinationsToRoots(json, []).Deferred);
        Assert.True(OptionsMigration.HasLegacyDestinations(json));
    }

    [Theory]
    [InlineData("""{ "FolderTemplate": "$studio", "FolderRoot": "D:/library" }""")]
    [InlineData("""{ "StudioDestinations": {}, "PathDestinations": [] }""")]
    [InlineData("""{ "StudioDestinations": [ "D:/a" ] }""")]
    [InlineData("""{ "PathDestinations": { "Dest": "D:/a" } }""")]
    [InlineData("""[ { "UnorganizedDestination": "D:/a" } ]""")]
    public void WhatThisHalfLeavesAlone_IsNotWork(string json)
    {
        // The first cases are plain strings that stay as stored. Read as destinations, they would defer the
        // conversion for ever.
        Assert.False(OptionsMigration.ConvertDestinationsToRoots(json, []).Deferred);
        Assert.False(OptionsMigration.HasLegacyDestinations(json));
    }

    [Theory]
    [InlineData(null)]
    [InlineData("")]
    [InlineData("   ")]
    [InlineData("{ not json")]
    public void HasLegacyDestinations_WithNoReadableBlob_IsFalse(string? json)
    {
        Assert.False(OptionsMigration.HasLegacyDestinations(json));
    }

    [Fact]
    public void AKeyThisHalfDoesNotModel_SurvivesTheRewriteVerbatim()
    {
        var converted = OptionsMigration.ConvertDestinationsToRoots(
            $$"""
            {
              "FolderTemplate": "$studio",
              "SomethingThisConverterNeverHeardOf": { "deep": [1, 2] },
              "StudioDestinations": { "101": {{Quoted(Native($"{Archive}/videos"))}} }
            }
            """,
            LibraryPaths);

        Assert.Equal(Dest.At(Archive, "videos/$studio"), Reload(converted.Json).StudioDestinations[101]);

        using var raw = JsonDocument.Parse(converted.Json);
        Assert.Equal(
            "[1,2]",
            raw.RootElement.GetProperty("SomethingThisConverterNeverHeardOf").GetProperty("deep").GetRawText());
    }
}
