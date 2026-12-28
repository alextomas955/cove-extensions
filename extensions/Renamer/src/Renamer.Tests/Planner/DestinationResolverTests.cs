using System.Text.RegularExpressions;
using Microsoft.Extensions.Logging.Abstractions;
using Renamer.Options;
using Renamer.Planner;

namespace Renamer.Tests.Planner;

public sealed class DestinationResolverTests
{
    private const int Anime = 7;
    private const int First = 1;
    private const int Second = 2;
    private const int Keep = 3;

    private static RenamerEntity Entity(
        bool organized = true,
        int? studioId = null,
        IReadOnlyList<(int Id, string Name)>? parentStudios = null,
        IReadOnlyList<(int Id, string Name)>? tags = null,
        string parentFolderPath = "media/in")
        => new(
            EntityId: 1, Kind: RenamerFileKind.Video, Title: "T", Code: null,
            StudioName: null, Date: null, Organized: organized,
            Performers: [], TagRefs: tags ?? [],
            Files: [new RenamerFile(1, RenamerFileKind.Video, "clip.mkv", 1, parentFolderPath)],
            StudioId: studioId, ParentStudios: parentStudios);

    private static RouteLookups Lookups(
        IReadOnlyDictionary<int, Destination>? studios = null,
        IReadOnlyDictionary<int, Destination>? tags = null,
        IReadOnlyDictionary<string, Destination>? pathExact = null,
        IReadOnlyList<(Regex, Destination)>? pathRegex = null,
        IReadOnlySet<int>? excludeTags = null,
        IReadOnlySet<int>? excludeStudios = null,
        IReadOnlySet<string>? excludePathsExact = null,
        IReadOnlyList<Regex>? excludePathRegex = null)
        => new(
            studios ?? new Dictionary<int, Destination>(),
            tags ?? new Dictionary<int, Destination>(),
            pathExact ?? new Dictionary<string, Destination>(StringComparer.Ordinal),
            pathRegex ?? [],
            excludeTags, excludeStudios, excludePathsExact, excludePathRegex);

    private static Dictionary<int, Destination> RootsById(params (int Id, string Root)[] entries)
        => entries.ToDictionary(e => e.Id, e => new Destination { Root = e.Root });

    private static HashSet<string> PathSet(params string[] paths)
        => new(paths, DestinationResolver.SourcePathComparer);

    private static Regex Pattern(string pattern)
        => new(pattern, RegexOptions.None, TimeSpan.FromSeconds(1));

    // Compiles, and runs past its timeout on Evil.
    private static Regex Redos() => new("^(a+)+$", RegexOptions.None, TimeSpan.FromMilliseconds(50));

    private static readonly string Evil = new string('a', 40) + "!";

    [Fact]
    public void Unorganized_OutranksTagAndStudio()
    {
        var e = Entity(organized: false, studioId: 42, tags: [(Anime, "anime")]);
        var lk = Lookups(studios: RootsById((42, "S:42")), tags: RootsById((Anime, "T:anime")));
        var o = new RenamerOptions { UnorganizedDestination = new Destination { Root = "U:dest" } };

        var r = DestinationResolver.Resolve(e, o, lk);

        Assert.Equal(RouteCategory.Unorganized, r.Category);
        Assert.Equal("U:dest", r.Destination?.Root);
    }

    [Fact]
    public void Tag_OutranksStudioAndSourcePath()
    {
        var e = Entity(studioId: 42, tags: [(Anime, "anime")], parentFolderPath: "media/raw");
        var lk = Lookups(
            studios: RootsById((42, "S:42")),
            tags: RootsById((Anime, "T:anime")),
            pathExact: new Dictionary<string, Destination>(StringComparer.Ordinal) { ["media/raw"] = new Destination { Root = "P:raw" } });

        var r = DestinationResolver.Resolve(e, new RenamerOptions(), lk);

        Assert.Equal(RouteCategory.Tag, r.Category);
        Assert.Equal("T:anime", r.Destination?.Root);
    }

    [Fact]
    public void Studio_OutranksSourcePath()
    {
        var e = Entity(studioId: 42, parentFolderPath: "media/raw");
        var lk = Lookups(
            studios: RootsById((42, "S:42")),
            pathExact: new Dictionary<string, Destination>(StringComparer.Ordinal) { ["media/raw"] = new Destination { Root = "P:raw" } });

        var r = DestinationResolver.Resolve(e, new RenamerOptions(), lk);

        Assert.Equal(RouteCategory.Studio, r.Category);
        Assert.Equal("S:42", r.Destination?.Root);
    }

    [Fact]
    public void WithinTagCategory_FirstTagInEntityListOrderWins()
    {
        var e = Entity(tags: [(First, "first"), (Second, "second")]);
        var lk = Lookups(tags: RootsById((First, "T:first"), (Second, "T:second")));

        var r = DestinationResolver.Resolve(e, new RenamerOptions(), lk);

        Assert.Equal(RouteCategory.Tag, r.Category);
        Assert.Equal("T:first", r.Destination?.Root);
        Assert.Equal("Tag:first", r.MatchedRule);
    }

    // The entity's studio is 42, and its ancestors are 7 and then 3. Each row has rules for two of them.
    [Theory]
    [InlineData(42, 7, "S:42", "Studio:42(direct)")]
    [InlineData(7, 3, "S:7", "Studio:7(ancestor)")]
    public void WithinStudioCategory_DirectOutranksAncestor_AndTheNearestAncestorWins(
        int firstRuledId, int secondRuledId, string expectedRoot, string expectedRule)
    {
        var e = Entity(studioId: 42, parentStudios: [(7, "Near"), (3, "Far")]);
        var lk = Lookups(studios: RootsById(
            (firstRuledId, $"S:{firstRuledId}"), (secondRuledId, $"S:{secondRuledId}")));

        var r = DestinationResolver.Resolve(e, new RenamerOptions(), lk);

        Assert.Equal(RouteCategory.Studio, r.Category);
        Assert.Equal(expectedRoot, r.Destination?.Root);
        Assert.Equal(expectedRule, r.MatchedRule);
    }

    [Fact]
    public void TagRule_MatchesById_WhateverTheTagIsNowCalled()
    {
        var e = Entity(tags: [(Anime, "ANIME renamed")]);
        var lk = Lookups(tags: RootsById((Anime, "T:anime")));

        var r = DestinationResolver.Resolve(e, new RenamerOptions(), lk);

        Assert.Equal(RouteCategory.Tag, r.Category);
        Assert.Equal("T:anime", r.Destination?.Root);
        Assert.Equal("Tag:ANIME renamed", r.MatchedRule);
    }

    [Fact]
    public void AnEntityWithNoTags_NeverMatchesATagRule()
    {
        var lk = Lookups(tags: RootsById((Anime, "T:anime")));

        var r = DestinationResolver.Resolve(Entity(), new RenamerOptions(), lk);

        Assert.Equal(RouteCategory.Unmatched, r.Category);
        Assert.Null(r.Destination);
    }

    // Windows and macOS ignore case in a folder name, and Linux does not.
    [Fact]
    public void AnExactSourcePathRule_MatchesACaseVariant_OnlyWhereTheFilesystemIgnoresCase()
    {
        var options = new RenamerOptions
        {
            PathDestinations =
            [
                new PathDestinationRule { Pattern = "Media/Raw", Dest = new Destination { Root = "P:exact" } },
            ],
        };
        var lk = RouteLookups.From(options, NullLogger.Instance);

        var r = DestinationResolver.Resolve(Entity(parentFolderPath: "media/raw"), options, lk);

        if (OperatingSystem.IsWindows() || OperatingSystem.IsMacOS())
        {
            Assert.Equal(RouteCategory.SourcePath, r.Category);
            Assert.Equal("P:exact", r.Destination?.Root);
        }
        else
        {
            Assert.Equal(RouteCategory.Unmatched, r.Category);
        }
    }

    // Both lists hold plain ids, so a mix-up of the two would compile.
    [Fact]
    public void ExcludedTagsAndStudios_AreEachMatchedAgainstTheirOwnKind()
    {
        var taggedSeven = Entity(tags: [(Anime, "Anime")]);
        var studioSeven = Entity(studioId: Anime);

        static RouteCategory Resolve(RenamerEntity entity, RenamerOptions options)
            => DestinationResolver.Resolve(entity, options, RouteLookups.From(options, NullLogger.Instance)).Category;

        var byTag = new RenamerOptions { ExcludeTagIds = [Anime] };
        Assert.Equal(RouteCategory.Excluded, Resolve(taggedSeven, byTag));
        Assert.Equal(RouteCategory.Unmatched, Resolve(studioSeven, byTag));

        var byStudio = new RenamerOptions { ExcludeStudioIds = [Anime] };
        Assert.Equal(RouteCategory.Excluded, Resolve(studioSeven, byStudio));
        Assert.Equal(RouteCategory.Unmatched, Resolve(taggedSeven, byStudio));
    }

    // Settings saved before the switches existed read back as null.
    [Theory]
    [InlineData(null, true)]
    [InlineData(true, true)]
    [InlineData(false, false)]
    public void ARuleSet_RoutesUnlessItsSwitchIsOff(bool? on, bool routes)
    {
        var dest = new Destination { Root = "R:rule" };
        var entity = Entity(studioId: First, tags: [(Anime, "Anime")]);
        RenamerOptions[] sets =
        [
            new() { RouteByStudio = on, StudioDestinations = { [First] = dest } },
            new() { RouteByTag = on, TagDestinations = { [Anime] = dest } },
            new()
            {
                RouteByPath = on,
                PathDestinations = [new PathDestinationRule { Pattern = "media/in", Dest = dest }],
            },
            new()
            {
                RouteByPath = on,
                PathDestinations = [new PathDestinationRule { Pattern = "^media/", IsRegex = true, Dest = dest }],
            },
        ];

        Assert.All(sets, options =>
        {
            var r = DestinationResolver.Resolve(entity, options, RouteLookups.From(options, NullLogger.Instance));
            Assert.Equal(routes ? dest : null, r.Destination);
        });
    }

    [Fact]
    public void ExactSourcePath_BeatsRegex()
    {
        var lk = Lookups(
            pathExact: new Dictionary<string, Destination>(StringComparer.Ordinal)
            {
                ["media/raw"] = new Destination { Root = "P:exact" },
            },
            pathRegex: [(Pattern("^media/"), new Destination { Root = "P:regex" })]);

        var r = DestinationResolver.Resolve(Entity(parentFolderPath: "media/raw"), new RenamerOptions(), lk);

        Assert.Equal(RouteCategory.SourcePath, r.Category);
        Assert.Equal("P:exact", r.Destination?.Root);
        Assert.Equal("SourcePath:exact", r.MatchedRule);
    }

    [Fact]
    public void RegexOnly_StillRoutes()
    {
        var lk = Lookups(pathRegex: [(Pattern(@"^media/raw/\d+$"), new Destination { Root = "P:regex" })]);

        var r = DestinationResolver.Resolve(Entity(parentFolderPath: "media/raw/2024"), new RenamerOptions(), lk);

        Assert.Equal(RouteCategory.SourcePath, r.Category);
        Assert.Equal("P:regex", r.Destination?.Root);
        Assert.Equal("SourcePath:regex", r.MatchedRule);
    }

    [Fact]
    public void BacktrackingRoutingRegex_TimesOut_LeavesTheItemUndecided_NotTheDefault()
    {
        var lk = Lookups(pathRegex: [(Redos(), new Destination { Root = "P:never" })]);

        var r = DestinationResolver.Resolve(Entity(parentFolderPath: Evil), new RenamerOptions(), lk);

        Assert.Equal(RouteCategory.RuleTimedOut, r.Category);
        Assert.Equal("SourcePath:regex:^(a+)+$", r.MatchedRule);
        Assert.Null(r.Destination);
    }

    [Fact]
    public void UnorganizedItem_WithoutUnorganizedDestination_FallsThrough()
    {
        var r = DestinationResolver.Resolve(Entity(organized: false), new RenamerOptions(), Lookups());

        Assert.Equal(RouteCategory.Unmatched, r.Category);
    }

    [Fact]
    public void UnmatchedItem_CarriesNoDestination_AndIsLabelledDefault()
    {
        var o = new RenamerOptions { FolderRoot = "D:dest", FolderTemplate = "$studio" };

        var r = DestinationResolver.Resolve(Entity(), o, Lookups());

        Assert.Equal(RouteCategory.Unmatched, r.Category);
        Assert.Equal("Default", r.MatchedRule);
        Assert.Null(r.Destination);
    }

    [Theory]
    [MemberData(nameof(ExcludedEntities))]
    public void AMatchedExcludeRule_ReturnsExcluded_AndNamesTheRule(
        RenamerEntity entity, RouteLookups lookups, string expectedRule)
    {
        var r = DestinationResolver.Resolve(entity, new RenamerOptions(), lookups);

        Assert.Equal(RouteCategory.Excluded, r.Category);
        Assert.Equal(expectedRule, r.MatchedRule);
        Assert.Null(r.Destination);
    }

    public static TheoryData<RenamerEntity, RouteLookups, string> ExcludedEntities() => new()
    {
        {
            Entity(tags: [(Anime, "anime")]),
            Lookups(excludeTags: new HashSet<int> { Anime }),
            "Exclude:Tag:anime"
        },
        {
            Entity(tags: [(11, "Japanese Animation")]),
            Lookups(excludeTags: new HashSet<int> { 11 }),
            "Exclude:Tag:Japanese Animation"
        },
        {
            Entity(studioId: 42),
            Lookups(excludeStudios: new HashSet<int> { 42 }),
            "Exclude:Studio:42(direct)"
        },
        {
            Entity(studioId: 42, parentStudios: [(7, "Parent")]),
            Lookups(excludeStudios: new HashSet<int> { 7 }),
            "Exclude:Studio:7(ancestor)"
        },
        {
            Entity(parentFolderPath: "media/protected"),
            Lookups(excludePathsExact: PathSet("media/protected")),
            "Exclude:Path:exact"
        },
        {
            Entity(parentFolderPath: "media/protected/"),
            Lookups(excludePathsExact: PathSet("media/protected")),
            "Exclude:Path:exact"
        },
        {
            Entity(parentFolderPath: "media/keep/2024"),
            Lookups(excludePathRegex: [Pattern(@"^media/keep/\d+$")]),
            "Exclude:Path:regex"
        },
    };

    [Theory]
    [MemberData(nameof(ExcludedEntitiesWithACompetingRoute))]
    public void AnExcludeRule_BeatsTheRouteThatWouldOtherwiseMatch(
        RenamerEntity entity, RenamerOptions options, RouteLookups lookups)
    {
        var r = DestinationResolver.Resolve(entity, options, lookups);

        Assert.Equal(RouteCategory.Excluded, r.Category);
    }

    public static TheoryData<RenamerEntity, RenamerOptions, RouteLookups> ExcludedEntitiesWithACompetingRoute() => new()
    {
        {
            Entity(tags: [(Anime, "anime")]),
            new RenamerOptions(),
            Lookups(tags: RootsById((Anime, "T:anime")), excludeTags: new HashSet<int> { Anime })
        },
        {
            Entity(studioId: 42),
            new RenamerOptions(),
            Lookups(studios: RootsById((42, "S:42")), excludeStudios: new HashSet<int> { 42 })
        },
        {
            // Unorganized outranks every routing rule and loses to an exclude.
            Entity(organized: false, tags: [(Anime, "anime")]),
            new RenamerOptions { UnorganizedDestination = new Destination { Root = "U:dest" } },
            Lookups(excludeTags: new HashSet<int> { Anime })
        },
    };

    [Fact]
    public void NoExcludeMatch_FallsThroughToRoutingUnchanged()
    {
        var e = Entity(tags: [(Keep, "keep")]);
        var lk = Lookups(tags: RootsById((Keep, "T:keep")), excludeTags: new HashSet<int> { Anime });

        var r = DestinationResolver.Resolve(e, new RenamerOptions(), lk);

        Assert.Equal(RouteCategory.Tag, r.Category);
        Assert.Equal("T:keep", r.Destination?.Root);
    }

    [Fact]
    public void ExcludeRegex_Backtracking_TimesOut_LeavesTheItemUndecided_NotRenamed()
    {
        var lk = Lookups(excludePathRegex: [Redos()]);

        var r = DestinationResolver.Resolve(Entity(parentFolderPath: Evil), new RenamerOptions(), lk);

        Assert.Equal(RouteCategory.RuleTimedOut, r.Category);
        Assert.Equal("Exclude:Path:regex:^(a+)+$", r.MatchedRule);
    }
}
