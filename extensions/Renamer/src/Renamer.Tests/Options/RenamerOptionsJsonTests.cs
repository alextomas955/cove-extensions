using System.Text.Json;
using Renamer.Options;
using Renamer.Tests.TestSupport;

namespace Renamer.Tests.Options;

public sealed class RenamerOptionsJsonTests
{
    [Fact]
    public void DurationFormat_Default_SerializesWithEscapedBackslashes_AndIsValidJson()
    {
        // The default contains backslashes, and an unescaped one makes the settings page fail to parse.
        var json = JsonSerializer.Serialize(new RenamerOptions(), RenamerOptions.JsonOptions);

        Assert.Contains(@"""DurationFormat"":""hh\\-mm\\-ss""", json);

        using var parsed = JsonDocument.Parse(json);
        var reloaded = JsonSerializer.Deserialize<RenamerOptions>(json, RenamerOptions.JsonOptions);
        Assert.Equal(@"hh\-mm\-ss", reloaded!.DurationFormat);
    }

    [Fact]
    public void PersistedEnums_KeepTheMemberNameSpelling_NotTheWireSpelling()
    {
        // The converter in JsonOptions overrides the camelCase one on the enum types, so the stored value keeps
        // the member name. Written out, because a round trip succeeds with any spelling.
        var options = new RenamerOptions
        {
            Case = CaseTransform.Title,
            Performers = new MultiValueOptions { OnOverflow = OverflowPolicy.KeepFirst, Sort = SortOrder.IdAsc },
        };

        var json = JsonSerializer.Serialize(options, RenamerOptions.JsonOptions);

        Assert.Contains(@"""Case"":""Title""", json, StringComparison.Ordinal);
        Assert.Contains(@"""OnOverflow"":""KeepFirst""", json, StringComparison.Ordinal);
        Assert.Contains(@"""Sort"":""IdAsc""", json, StringComparison.Ordinal);
    }

    // A changed default changes every install that never set the member.
    [Fact]
    public void Defaults_AreTheShippedValues()
    {
        var o = new RenamerOptions();

        Assert.Equal("{$date - }$title{ [$resolution]}", o.FilenameTemplate);
        Assert.Equal("", o.FolderTemplate);
        Assert.Equal(255, o.FilenameMax);
        Assert.Equal(259, o.FullPathMax);
        Assert.Equal(CaseTransform.None, o.Case);
        Assert.False(o.AsciiTransliterate);
        Assert.False(o.AutoRenamerOnUpdate);
        Assert.False(o.OnlyOrganized);
        Assert.Equal(["title"], o.RequiredFields);
        Assert.Contains("{n}", o.DuplicateSuffixFormat);
        Assert.False(o.SqueezeStudioNames);
        Assert.False(o.StripLeadingArticles);
        Assert.Equal(["The", "A", "An"], o.Articles);
        Assert.False(o.PreventTitlePerformer);
        Assert.True(o.PreventConsecutiveSegments);
        Assert.True(o.NormalizePunctuation);
        Assert.Equal(",#", o.RemoveCharacters);
        Assert.True(o.FilenameAsTitle);
        Assert.Empty(o.FieldReplacers);
        Assert.Empty(o.ExcludeTagIds);
        Assert.Empty(o.ExcludeStudioIds);
        Assert.Empty(o.ExcludePaths);

        Assert.Equal(" ", o.Performers.Separator);
        Assert.Equal(" ", o.Tags.Separator);
        Assert.Equal(0, o.Performers.MaxCount);
        Assert.Equal(OverflowPolicy.DropAll, o.Performers.OnOverflow);
        Assert.Equal(SortOrder.NameAsc, o.Performers.Sort);
        Assert.Equal(
            ["videoCodec", "audioCodec", "frameRate", "resolution", "tags", "studioCode", "studio", "performers", "date"],
            o.DropOrder);
    }

    [Fact]
    public void AnEmptyBlob_LoadsEveryDefault()
    {
        var loaded = JsonSerializer.Deserialize<RenamerOptions>("{}", RenamerOptions.JsonOptions);

        Assert.Equal(OptionsJson.Canonical(new RenamerOptions()), OptionsJson.Canonical(loaded));
    }

    [Fact]
    public void AListStoredWithoutASeparator_LoadsTheDefaultSeparator()
    {
        var loaded = JsonSerializer.Deserialize<RenamerOptions>(
            """{"Performers":{"MaxCount":3},"Tags":{"MaxCount":3}}""", RenamerOptions.JsonOptions)!;

        Assert.Equal((" ", " "), (loaded.Performers.Separator, loaded.Tags.Separator));
    }

    [Fact]
    public void UnknownProperty_IsIgnored_OnLoad()
    {
        const string json =
            """{"FilenameTemplate":"$studio - $title","Case":"Title","UnknownFutureField":42}""";

        var loaded = JsonSerializer.Deserialize<RenamerOptions>(json, RenamerOptions.JsonOptions);

        Assert.NotNull(loaded);
        Assert.Equal("$studio - $title", loaded!.FilenameTemplate);
        Assert.Equal(CaseTransform.Title, loaded.Case);
    }
}
