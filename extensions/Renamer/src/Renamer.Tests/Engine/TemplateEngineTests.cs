using Renamer.Engine;
using Renamer.Options;

namespace Renamer.Tests.Engine;

public class TemplateEngineTests
{
    private static IReadOnlyDictionary<string, string> NoTokens => new Dictionary<string, string>();

    private static RenamerResult Render(
        string filename,
        IReadOnlyDictionary<string, string>? tokens = null,
        IReadOnlyList<RenamerPerformer>? performers = null,
        IReadOnlyList<(int Id, string Name)>? tags = null,
        RenamerOptions? options = null,
        string folder = "")
    {
        options ??= new RenamerOptions { FilenameTemplate = filename, FolderTemplate = folder };
        if (options.FilenameTemplate != filename || options.FolderTemplate != folder)
        {
            options = options with { FilenameTemplate = filename, FolderTemplate = folder };
        }
        return TemplateEngine.Render(tokens ?? NoTokens, performers ?? [], tags ?? [], options);
    }

    private static RenamerPerformer[] People(params string[] names)
        => [.. names.Select((name, i) => new RenamerPerformer(i, name, Gender: null))];

    [Fact]
    public void CoreTokens_ScalarTokens_ResolveFromDict()
    {
        var tokens = new Dictionary<string, string>
        {
            ["title"] = "My Movie",
            ["studio"] = "Acme",
            ["studioCode"] = "AC-001",
            ["date"] = "2026-06-27",
            ["year"] = "2026",
        };
        var r = Render("$studio $studioCode $title $date $year", tokens);
        Assert.Equal("Acme AC-001 My Movie 2026-06-27 2026", r.Filename);
    }

    [Fact]
    public void CoreTokens_CaseInsensitiveLookup()
    {
        var tokens = new Dictionary<string, string> { ["title"] = "Hello" };
        var r = Render("$TITLE", tokens);
        Assert.Equal("Hello", r.Filename);
    }

    [Fact]
    public void CoreTokens_UnknownToken_ResolvesEmpty()
    {
        var r = Render("a$nope-b", NoTokens);
        Assert.Equal("a-b", r.Filename);
    }

    [Fact]
    public void CoreTokens_Performers_AreJoinedInNameOrder()
    {
        var r = Render("$performers", performers: People("Bob", "Alice"));
        Assert.Equal("Alice Bob", r.Filename);
    }

    [Fact]
    public void CoreTokens_Tags_AreJoinedInNameOrder()
    {
        var r = Render("$tags", tags: [(1, "hd"), (2, "action")]);
        Assert.Equal("action hd", r.Filename);
    }

    [Fact]
    public void CoreTokens_Ext_AppendedNotDuplicated()
    {
        var tokens = new Dictionary<string, string> { ["title"] = "Movie", ["ext"] = "mkv" };
        var r = Render("$title.$ext", tokens);
        Assert.Equal("Movie", r.Filename);
        Assert.Equal(".mkv", r.Ext);
    }

    [Fact]
    public void CoreTokens_DollarEscape_LiteralDollar()
    {
        var tokens = new Dictionary<string, string> { ["title"] = "X" };
        var r = Render("$$ $title", tokens);
        Assert.Equal("$ X", r.Filename);
    }

    [Fact]
    public void OptionalGroup_AllEmpty_RemovesEntireSpanIncludingInnerLiterals()
    {
        var tokens = new Dictionary<string, string> { ["studio"] = "Acme" };
        var r = Render("$studio{ - $performers}", tokens);
        Assert.Equal("Acme", r.Filename);
    }

    [Fact]
    public void OptionalGroup_AllEmpty_NoDanglingSeparator_PrefixForm()
    {
        var r = Render("prefix {$performers}", NoTokens);
        Assert.Equal("prefix", r.Filename);
    }

    [Fact]
    public void OptionalGroup_GroupWithSeparatorBothEmpty_Disappears()
    {
        var r = Render("{$studio - $performers}", NoTokens);
        Assert.Equal("", r.Filename);
    }

    [Fact]
    public void OptionalGroup_NonEmpty_RendersWithInnerLiteralKept()
    {
        var tokens = new Dictionary<string, string> { ["studio"] = "Acme" };
        var r = Render("{$studio - $performers}", tokens, People("Alice"));
        Assert.Equal("Acme - Alice", r.Filename);
    }

    [Fact]
    public void OptionalGroup_OneEmptyOneNonEmpty_RendersWithEmptyCollapsed()
    {
        var r = Render("{$studio$performers}", NoTokens, People("Alice"));
        Assert.Equal("Alice", r.Filename);
    }

    [Theory]
    [InlineData("Acme", "", "Acme - X")]
    [InlineData("Acme", "2026-03-12", "Acme - 2026-03-12 - X")]
    [InlineData("", "2026-03-12", "X")]
    public void OptionalGroup_Nested_IsLeftOutWithTheGroupAroundIt(string studio, string date, string expected)
    {
        var tokens = new Dictionary<string, string> { ["title"] = "X", ["studio"] = studio, ["date"] = date };

        Assert.Equal(expected, Render("{$studio - {$date - }}$title", tokens).Filename);
    }

    [Fact]
    public void OptionalGroup_UnclosedBrace_RendersAsAGroup()
    {
        var tokens = new Dictionary<string, string> { ["title"] = "X" };
        var withStudio = new Dictionary<string, string>(tokens) { ["studio"] = "Acme" };

        Assert.Equal("X", Render("$title {- $studio", tokens).Filename);
        Assert.Equal("X - Acme", Render("$title {- $studio", withStudio).Filename);
    }

    [Theory]
    [InlineData("2026-03-12", "1080", "2026-03-12 - Title [1080p]")]
    [InlineData("", "1080", "Title [1080p]")]
    [InlineData("2026-03-12", "", "2026-03-12 - Title")]
    [InlineData("", "", "Title")]
    public void GroupedTemplate_DegradesCleanly(string date, string height, string expected)
    {
        var tokens = new Dictionary<string, string> { ["title"] = "Title" };
        if (date.Length > 0)
        {
            tokens["date"] = date;
        }

        if (height.Length > 0)
        {
            tokens["height"] = height;
        }

        var r = Render("{$date - }$title{ [$height]}", tokens);

        Assert.Equal(expected, r.Filename);
    }

    [Fact]
    public void FolderTemplate_KeepsSlashAsSeparator()
    {
        var tokens = new Dictionary<string, string> { ["studio"] = "Acme", ["year"] = "2026", ["title"] = "Movie" };
        var r = Render("$title", tokens, folder: "$studio/$year");
        Assert.Equal("Acme/2026", r.FolderPath);
        Assert.Equal("Movie", r.Filename);
    }

    [Fact]
    public void FolderTemplate_FilenameStripsSlash()
    {
        var tokens = new Dictionary<string, string> { ["title"] = "a/b" };
        var r = Render("$title", tokens);
        Assert.Equal("ab", r.Filename);
    }

    [Fact]
    public void FolderTemplate_Empty_NoFolderMove()
    {
        var tokens = new Dictionary<string, string> { ["title"] = "Movie" };
        var r = Render("$title", tokens, folder: "");
        Assert.Equal("", r.FolderPath);
    }

    [Fact]
    public void FolderTemplate_EachSegmentSanitizedIndependently()
    {
        var tokens = new Dictionary<string, string> { ["studio"] = "Ac:me", ["year"] = "2026" };
        var r = Render("x", tokens, folder: "$studio/$year");
        Assert.Equal("Acme/2026", r.FolderPath);
    }

    [Theory]
    [InlineData("G:/media/$studio", "G/media/Acme")]
    [InlineData("/srv/media/$studio", "srv/media/Acme")]
    [InlineData("//nas/share/$studio", "nas/share/Acme")]
    public void FolderTemplate_ThatLooksRooted_StillRendersRelative(string template, string expected)
    {
        // Only a destination chooses a root, from Cove's library paths. A root typed into a template becomes
        // ordinary folder names.
        var tokens = new Dictionary<string, string> { ["studio"] = "Acme" };

        Assert.Equal(expected, Render("x", tokens, folder: template).FolderPath);
    }

    [Fact]
    public void FolderTemplate_ATokenValue_CannotMakeTheDestinationAbsolute()
    {
        // A studio name comes from metadata, so it must not choose a drive.
        var tokens = new Dictionary<string, string> { ["studio"] = @"C:\Windows" };

        Assert.Equal("Archive/CWindows", Render("x", tokens, folder: "Archive/$studio").FolderPath);
    }

    [Fact]
    public void DefaultOptions_RenderTheShippedTemplates()
    {
        var tokens = new Dictionary<string, string>
        {
            ["title"] = "The Movie",
            ["studio"] = "Acme Studio",
            ["date"] = "2026-06-27",
            ["width"] = "1920",
            ["height"] = "1080",
            ["ext"] = "mkv",
        };

        var r = TemplateEngine.Render(tokens, [], [], new RenamerOptions());

        Assert.Equal("2026-06-27 - The Movie [1080p]", r.Filename);
        Assert.Equal("", r.FolderPath);
        Assert.Equal(".mkv", r.Ext);
    }

    [Fact]
    public void FieldRewrites_FlowThroughRender_TitleArticleAndStudioSqueeze()
    {
        var tokens = new Dictionary<string, string>
        {
            ["title"] = "The Matrix",
            ["studio"] = "Reality Kings",
        };
        var o = new RenamerOptions
        {
            FilenameTemplate = "$title",
            FolderTemplate = "$studio",
            StripLeadingArticles = true,
            SqueezeStudioNames = true,
        };

        var r = TemplateEngine.Render(tokens, [], [], o);

        Assert.Equal("Matrix", r.Filename);
        Assert.Equal("RealityKings", r.FolderPath);
    }

    [Fact]
    public void PreventTitlePerformer_DropsNameInTitle_FreesOverflowSlot()
    {
        var tokens = new Dictionary<string, string> { ["title"] = "Eve Goes Home" };
        var o = new RenamerOptions
        {
            FilenameTemplate = "$performers",
            PreventTitlePerformer = true,
            RemoveCharacters = "", // the default would remove the comma separator
            Performers = new MultiValueOptions
            {
                Separator = ", ",
                MaxCount = 2,
                OnOverflow = OverflowPolicy.KeepFirst,
                Sort = SortOrder.None,
            },
        };

        var r = TemplateEngine.Render(tokens, People("Eve", "Bob", "Carol"), [], o);

        Assert.Equal("Bob, Carol", r.Filename);
    }

    [Fact]
    public void PreventTitlePerformer_ComparesAgainstRewrittenTitle()
    {
        var tokens = new Dictionary<string, string> { ["title"] = "The Eve" };
        var o = new RenamerOptions
        {
            FilenameTemplate = "$performers",
            PreventTitlePerformer = true,
            StripLeadingArticles = true,
            RemoveCharacters = "", // the default would remove the comma separator
            Performers = new MultiValueOptions { Separator = ", ", Sort = SortOrder.None },
        };

        var r = TemplateEngine.Render(tokens, People("Eve", "Bob"), [], o);

        Assert.Equal("Bob", r.Filename);
    }

    [Fact]
    public void PreventConsecutive_CollapsesConsecutiveFolderSegments()
    {
        var tokens = new Dictionary<string, string> { ["studio"] = "Foo", ["title"] = "X" };
        var o = new RenamerOptions
        {
            FilenameTemplate = "$title",
            FolderTemplate = "$studio/$studio/Bar",
            PreventConsecutiveSegments = true,
        };

        var r = TemplateEngine.Render(tokens, [], [], o);

        Assert.Equal("Foo/Bar", r.FolderPath);
    }

    [Fact]
    public void PreventConsecutive_DoesNotCollapse_InFilename()
    {
        var tokens = new Dictionary<string, string> { ["studio"] = "Foo" };
        var o = new RenamerOptions
        {
            FilenameTemplate = "$studio $studio",
            PreventConsecutiveSegments = true,
        };

        var r = TemplateEngine.Render(tokens, [], [], o);

        Assert.Equal("Foo Foo", r.Filename);
    }

    [Fact]
    public void Performers_RecordOrdering_AppliesBeforeTheLimit_EndToEnd()
    {
        var tokens = new Dictionary<string, string> { ["title"] = "Film" };
        var records = new[]
        {
            new RenamerPerformer(1, "alice", "Female"),
            new RenamerPerformer(2, "Bob", "Male"),
            new RenamerPerformer(3, "Charlie", "Male"),
        };
        var o = new RenamerOptions
        {
            FilenameTemplate = "$performers",
            RemoveCharacters = "", // the default would remove the comma separator
            Performers = new MultiValueOptions
            {
                Separator = ", ",
                Sort = SortOrder.NameAsc,
                MaxCount = 2,
                OnOverflow = OverflowPolicy.KeepFirst,
                IgnoreGenders = ["Female"],
            },
        };

        var r = TemplateEngine.Render(tokens, records, [], o);

        Assert.Equal("Bob, Charlie", r.Filename);
    }

    [Fact]
    public void Performers_RecordPath_DropsTitlePerformer_ThenOrders()
    {
        // Id order differs from name order here. By name the result would be "Bob, Carol".
        var tokens = new Dictionary<string, string> { ["title"] = "Eve Goes Home" };
        var records = new[]
        {
            new RenamerPerformer(1, "Eve", "Female"),
            new RenamerPerformer(3, "Bob", "Male"),
            new RenamerPerformer(2, "Carol", "Female"),
        };
        var o = new RenamerOptions
        {
            FilenameTemplate = "$performers",
            PreventTitlePerformer = true,
            RemoveCharacters = "", // the default would remove the comma separator
            Performers = new MultiValueOptions
            {
                Separator = ", ",
                Sort = SortOrder.IdAsc,
                MaxCount = 2,
                OnOverflow = OverflowPolicy.KeepFirst,
            },
        };

        var r = TemplateEngine.Render(tokens, records, [], o);

        Assert.Equal("Carol, Bob", r.Filename);
    }

    [Theory]
    [InlineData("It’s Here", "It's Here")]
    // The straight quote is illegal in a filename, so the clean removes it after the fold.
    [InlineData("“Hi”", "Hi")]
    [InlineData("A–B", "A-B")]
    [InlineData("Wait… What", "Wait... What")]
    public void NormalizePunctuation_OnByDefault_FoldsBeforeTheClean(string title, string expected)
    {
        var r = Render("$title", new Dictionary<string, string> { ["title"] = title });
        Assert.Equal(expected, r.Filename);
    }

    [Fact]
    public void NormalizePunctuation_Off_PassesTypographicCharsThrough()
    {
        var o = new RenamerOptions { NormalizePunctuation = false };
        var r = Render("$title", new Dictionary<string, string> { ["title"] = "It’s A–Z" }, options: o);
        Assert.Equal("It’s A–Z", r.Filename);
    }
}
