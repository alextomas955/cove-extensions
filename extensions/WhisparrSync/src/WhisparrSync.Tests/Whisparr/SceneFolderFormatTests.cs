using System.Text.Json.Nodes;
using WhisparrSync.Whisparr;

namespace WhisparrSync.Tests.Whisparr;

// The formats and the answers are those of Whisparr's own SceneFolderLayout.
public sealed class SceneFolderFormatTests
{
    [Theory]
    [InlineData("scenes/{Studio CleanTitle}", true)]
    [InlineData("scenes/{Studio CleanTitle}/", true)]
    [InlineData("scenes/{Scene CleanTitle}/{Studio CleanTitle}", true)]
    [InlineData("scenes/{Studio CleanTitle}/{Release Date} - {Scene CleanTitle}", false)]
    [InlineData("scenes/{Studio CleanTitle}/{Scene CleanTitle}/", false)]
    [InlineData("""scenes\{Studio CleanTitle}\{Scene CleanTitle}""", false)]
    [InlineData("scenes/{Studio CleanTitle}/{scene.cleantitle}", false)]
    [InlineData("scenes/{Studio CleanTitle}/{[Scene ForeignId]}", false)]
    [InlineData("scenes/{Studio CleanTitle}/{StashId}", false)]
    [InlineData("scenes/{Studio CleanTitle}/{Original Title}", false)]
    public void AFolderIsSharedWhereItsLastPartNamesNoScene(string format, bool shared)
        => Assert.Equal(shared, SceneFolderFormat.IsShared(Naming(format)));

    [Fact]
    public void SettingsWithoutTheFormatAreUnread() => Assert.Null(SceneFolderFormat.IsShared([]));

    [Theory]
    [InlineData(
        "scenes/{Studio CleanNetwork}/{Studio CleanTitle}/{Release Date} - {Scene CleanTitle} {[Scene ForeignId]}",
        "scenes/{Studio CleanNetwork}/{Studio CleanTitle}")]
    [InlineData("scenes/{Studio CleanTitle}/{Release Year}/{Scene CleanTitle}", "scenes/{Studio CleanTitle}")]
    [InlineData("""scenes\{Studio CleanTitle}\{Scene CleanTitle}""", """scenes\{Studio CleanTitle}""")]
    [InlineData("scenes/{Scene CleanTitle}", "scenes/{Studio CleanTitle}")]
    [InlineData("{Studio CleanTitle} - {Scene CleanTitle}", "{Studio CleanTitle}")]
    [InlineData("scenes/{Studio CleanTitle}", "scenes/{Studio CleanTitle}")]
    public void TheSharedFormatKeepsTheFoldersAboveTheScene(string format, string expected)
    {
        var naming = Naming(format);

        SceneFolderFormat.Share(naming);

        Assert.Equal(expected, naming["sceneFolderFormat"]!.GetValue<string>());
        Assert.True(SceneFolderFormat.IsShared(naming));
    }

    [Theory]
    [InlineData("{Scene CleanTitle}", "{Scene CleanTitle} {Release-Date}")]
    [InlineData("{Scene CleanTitle} ({Release Year})", "{Scene CleanTitle} ({Release Year}) {Release-Date}")]
    [InlineData("{Release-Date} - {Scene CleanTitle}", "{Release-Date} - {Scene CleanTitle}")]
    [InlineData("{Scene CleanTitle} {(Release Date)}", "{Scene CleanTitle} {(Release Date)}")]
    [InlineData("{Scene CleanTitle} {[Scene ForeignId]}", "{Scene CleanTitle} {[Scene ForeignId]}")]
    public void FilesThatShareAFolderAreNamedWithTheDateOrTheIdOfTheScene(string names, string expected)
    {
        var naming = Naming("scenes/{Studio CleanTitle}/{Scene CleanTitle}");
        naming["standardSceneFormat"] = names;

        SceneFolderFormat.Share(naming);

        Assert.Equal(expected, naming["standardSceneFormat"]!.GetValue<string>());
    }

    private static JsonObject Naming(string format) => new() { ["sceneFolderFormat"] = format };
}
