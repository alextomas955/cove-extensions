using System.Text.RegularExpressions;
using Microsoft.Extensions.Logging.Abstractions;
using Renamer.Engine;
using Renamer.Options;
using Renamer.Planner;
using Renamer.Tests.TestSupport;

namespace Renamer.Tests.Planner;

public sealed class RoutingPlannerTests
{
    private static string SrcRoot => OperatingSystem.IsWindows() ? @"C:\library\incoming" : "/srv/library/incoming";
    private static string StudioRoot => OperatingSystem.IsWindows() ? @"D:\studios\acme" : "/mnt/studios/acme";
    private static string TagRoot => OperatingSystem.IsWindows() ? @"E:\by-tag\anime" : "/mnt/by-tag/anime";
    private static string PathRoot => OperatingSystem.IsWindows() ? @"F:\by-source" : "/mnt/by-source";
    private static string DefaultRoot => OperatingSystem.IsWindows() ? @"G:\overflow" : "/mnt/overflow";

    private static string Fwd(string p) => p.Replace('\\', '/');

    private static RenamerFile VideoFile(int id, string basename, string folderPath) =>
        new(FileId: id, Kind: RenamerFileKind.Video, Basename: basename, ParentFolderId: 5,
            ParentFolderPath: Fwd(folderPath), Format: "mkv", Width: 1920, Height: 1080,
            Duration: 3600, VideoCodec: "h264", AudioCodec: "aac", FrameRate: 30);

    private static RenamerEntity Entity(
        params RenamerFile[] files) =>
        new(EntityId: 10, Kind: RenamerFileKind.Video, Title: "My Film", Code: "ABC-1", StudioName: "Acme",
            Date: new DateOnly(2024, 3, 2), Organized: true,
            Performers: [new RenamerPerformer(1, "Bob", null)], TagRefs: [(7, "anime")], Files: files);

    private static FakeRenamerDataPort Port(params string[] libraryPaths)
    {
        var port = new FakeRenamerDataPort();
        port.SeedLibraryPaths(libraryPaths);
        return port;
    }

    // A folder template makes this a move, so the destination root is used.
    private static RenamerOptions MoveOptions() =>
        new() { FilenameTemplate = "$title", FolderTemplate = "Sorted" };

    private static RouteLookups Lookups(
        IReadOnlyDictionary<int, Destination>? studio = null,
        IReadOnlyDictionary<int, Destination>? tag = null,
        IReadOnlyDictionary<string, Destination>? exact = null,
        IReadOnlyList<(Regex, Destination)>? regex = null,
        IReadOnlySet<int>? excludeTags = null,
        IReadOnlySet<int>? excludeStudios = null,
        IReadOnlySet<string>? excludePathsExact = null,
        IReadOnlyList<Regex>? excludePathRegex = null) =>
        new(
            studio ?? new Dictionary<int, Destination>(),
            tag ?? new Dictionary<int, Destination>(),
            exact ?? new Dictionary<string, Destination>(StringComparer.Ordinal),
            regex ?? Array.Empty<(Regex, Destination)>(),
            excludeTags, excludeStudios, excludePathsExact, excludePathRegex);

    [Theory]
    [InlineData(Spelling.BackslashSeparators)]
    [InlineData(Spelling.TrailingSeparator)]
    public async Task ARootStoredInAnotherSpelling_StillNamesItsLibraryPath(Spelling spelling)
    {
        if (spelling == Spelling.BackslashSeparators)
        {
            // Outside Windows a backslash is an ordinary character in a folder name.
            Assert.SkipUnless(OperatingSystem.IsWindows(), "asserts Windows path separator semantics");
        }

        string stored = spelling switch
        {
            Spelling.BackslashSeparators => @"D:\studios\acme",
            Spelling.TrailingSeparator => Fwd(StudioRoot) + "/",
            _ => throw new ArgumentOutOfRangeException(nameof(spelling)),
        };

        var port = Port(SrcRoot, StudioRoot);
        port.SeedEntity(Entity(VideoFile(1, "raw.mkv", SrcRoot)) with { StudioId = 42, TagRefs = [] });
        var planner = new RenamerPlanner(port);
        var lk = Lookups(studio: new Dictionary<int, Destination> { [42] = Dest.At(stored) });

        var plan = await planner.PlanAsync(RenamerFileKind.Video, 10, MoveOptions(), lk, default);

        var item = Assert.Single(plan.Items);

        Assert.Equal(RenamerStatus.Move, item.Status);
        Assert.Equal(Fwd(StudioRoot) + "/My Film.mkv", item.NewFullPath);
    }

    [Fact]
    public async Task ASourcePathRule_ThenAConfiguredDefault_RelocatesTwice_AndStillReachesNoOp()
    {
        const int MaxPasses = 8;

        var port = Port(SrcRoot, StudioRoot);
        var planner = new RenamerPlanner(port);

        var options = new RenamerOptions
        {
            FilenameTemplate = "$title",
            FolderRoot = SrcRoot,
            FolderTemplate = "Sorted",
        };

        var lk = Lookups(exact: new Dictionary<string, Destination>(StringComparer.Ordinal)
        {
            [Fwd(SrcRoot)] = Dest.At(StudioRoot, "Sorted"),
        });

        var entity = Entity(VideoFile(1, "raw.mkv", SrcRoot)) with { StudioId = 42, TagRefs = [] };
        var trace = new List<string>();
        bool settled = false;

        for (int pass = 1; pass <= MaxPasses && !settled; pass++)
        {
            port.SeedEntity(entity);
            var items = (await planner.PlanAsync(entity.Kind, entity.EntityId, options, lk, default)).Items;

            if (items.All(i => i.Status == RenamerStatus.NoOp))
            {
                settled = true;
                break;
            }

            var blocked = items.FirstOrDefault(
                i => i.Status is not (RenamerStatus.Rename or RenamerStatus.Move or RenamerStatus.NoOp));
            Assert.True(blocked is null, $"pass {pass} was blocked as {blocked?.Status}: {blocked?.Reason}");

            trace.AddRange(items.Where(i => i.Status != RenamerStatus.NoOp).Select(i => i.NewFullPath));

            entity = entity with
            {
                Files = [.. entity.Files.Select(f =>
                {
                    var planned = items.First(i => i.FileId == f.FileId);
                    return f with { Basename = planned.NewBasename, ParentFolderPath = planned.TargetFolderPath };
                })],
            };
        }

        Assert.True(settled, $"never reached a fixed point in {MaxPasses} passes: {string.Join(" | ", trace)}");
        Assert.Equal([Fwd(StudioRoot) + "/Sorted/My Film.mkv", Fwd(SrcRoot) + "/Sorted/My Film.mkv"], trace);
    }

    public enum Spelling
    {
        BackslashSeparators,

        TrailingSeparator,
    }

    [Theory]
    [InlineData("Sorted", "", "/My Film.mkv")]
    [InlineData("", "", "/My Film.mkv")]
    [InlineData("Default", "$studio", "/Acme/My Film.mkv")]
    public async Task StudioRouted_RendersTheRoutesOwnTemplate_UnderTheRoutedRoot(
        string defaultFolderTemplate, string routeTemplate, string expectedPathUnderRoot)
    {
        var port = Port(SrcRoot, StudioRoot);
        port.SeedEntity(Entity(VideoFile(1, "raw.mkv", SrcRoot)) with { StudioId = 42, TagRefs = [] });
        var planner = new RenamerPlanner(port);
        var opts = new RenamerOptions
        {
            FilenameTemplate = "$title",
            FolderTemplate = defaultFolderTemplate,
        };
        var lk = Lookups(studio: new Dictionary<int, Destination>
        {
            [42] = Dest.At(StudioRoot, routeTemplate),
        });

        var plan = await planner.PlanAsync(RenamerFileKind.Video, 10, opts, lk, default);

        var item = Assert.Single(plan.Items);
        Assert.Equal(RenamerStatus.Move, item.Status);
        Assert.Equal(Fwd(StudioRoot) + expectedPathUnderRoot, item.NewFullPath);
    }

    [Fact]
    public async Task TagRouted_MatchesTheRenamedTag()
    {
        var port = Port(SrcRoot, TagRoot);
        port.SeedEntity(Entity(VideoFile(1, "raw.mkv", SrcRoot)) with { TagRefs = [(7, "Anime (renamed)")] });
        var planner = new RenamerPlanner(port);
        var opts = MoveOptions();
        var lk = Lookups(tag: new Dictionary<int, Destination> { [7] = Dest.At(TagRoot) });

        var plan = await planner.PlanAsync(RenamerFileKind.Video, 10, opts, lk, default);

        var item = Assert.Single(plan.Items);
        Assert.Equal(RenamerStatus.Move, item.Status);
        Assert.Equal(Fwd(TagRoot) + "/My Film.mkv", item.NewFullPath);
    }

    [Fact]
    public async Task SourcePathRouted_Exact_LandsUnderTheRulesRoot()
    {
        var port = Port(SrcRoot, PathRoot);
        port.SeedEntity(Entity(VideoFile(1, "raw.mkv", SrcRoot)) with { TagRefs = [] });
        var planner = new RenamerPlanner(port);
        var opts = MoveOptions();
        var lk = Lookups(exact: new Dictionary<string, Destination>(StringComparer.Ordinal)
        {
            [Fwd(SrcRoot)] = Dest.At(PathRoot),
        });

        var plan = await planner.PlanAsync(RenamerFileKind.Video, 10, opts, lk, default);

        var item = Assert.Single(plan.Items);
        Assert.Equal(RenamerStatus.Move, item.Status);
        Assert.Equal(Fwd(PathRoot) + "/My Film.mkv", item.NewFullPath);
    }

    // One file has moved already, and only the other one is still in the folder of the rule.
    [Fact]
    public async Task ASourcePathRule_TakesEachFileByItsOwnFolder()
    {
        var port = Port(SrcRoot, PathRoot);
        port.SeedEntity(Entity(
            VideoFile(1, "My Film.mkv", PathRoot),
            VideoFile(2, "raw.mp4", SrcRoot)) with
        { TagRefs = [] });
        var opts = new RenamerOptions { FilenameTemplate = "$title" };
        var lk = Lookups(exact: new Dictionary<string, Destination>(StringComparer.Ordinal)
        {
            [Fwd(SrcRoot)] = Dest.At(PathRoot),
        });

        var plan = await new RenamerPlanner(port).PlanAsync(RenamerFileKind.Video, 10, opts, lk, default);

        Assert.Equal(RenamerStatus.NoOp, plan.Items[0].Status);
        Assert.Equal(Fwd(PathRoot) + "/My Film.mp4", plan.Items[1].NewFullPath);
    }

    [Fact]
    public async Task AnExcludedFolder_KeepsTheFileInIt_AndNotTheOtherFileOfTheItem()
    {
        var port = Port(SrcRoot, PathRoot);
        port.SeedEntity(Entity(
            VideoFile(1, "raw.mkv", PathRoot),
            VideoFile(2, "raw.mp4", SrcRoot)) with
        { TagRefs = [] });
        var opts = new RenamerOptions { FilenameTemplate = "$title", ExcludePaths = [new() { Pattern = Fwd(SrcRoot) }] };

        var plan = await new RenamerPlanner(port).PlanAsync(
            RenamerFileKind.Video, 10, opts, RouteLookups.From(opts, NullLogger.Instance), default);

        Assert.Equal([RenamerStatus.Rename, RenamerStatus.SkipExcluded], plan.Items.Select(i => i.Status));
    }

    [Fact]
    public async Task Unmatched_MeasuresTheDefaultTemplateFromTheContainingLibraryPath()
    {
        var port = Port(SrcRoot);
        port.SeedEntity(Entity(VideoFile(1, "raw.mkv", SrcRoot + "/Sorted")) with { StudioId = 42, TagRefs = [] });
        var planner = new RenamerPlanner(port);
        var opts = new RenamerOptions { FilenameTemplate = "$title", FolderTemplate = "Sorted" };

        var plan = await planner.PlanAsync(RenamerFileKind.Video, 10, opts, Lookups(), default);

        var item = Assert.Single(plan.Items);
        // Under the library path. Under the file's own folder it would go one folder deeper on each run.
        Assert.Equal(Fwd(SrcRoot) + "/Sorted/My Film.mkv", item.NewFullPath);
    }

    [Fact]
    public async Task Unmatched_SecondPass_IsANoOp_NotAnotherDescent()
    {
        var port = Port(SrcRoot);
        port.SeedEntity(Entity(VideoFile(1, "My Film.mkv", SrcRoot + "/Sorted")) with { TagRefs = [] });
        var planner = new RenamerPlanner(port);
        var opts = new RenamerOptions { FilenameTemplate = "$title", FolderTemplate = "Sorted" };

        var plan = await planner.PlanAsync(RenamerFileKind.Video, 10, opts, Lookups(), default);

        var item = Assert.Single(plan.Items);
        Assert.Equal(RenamerStatus.NoOp, item.Status);
        Assert.Equal(item.OldFullPath, item.NewFullPath);
    }

    [Fact]
    public async Task Unmatched_FileUnderNoLibraryPath_IsSkipUnanchored()
    {
        var port = Port(StudioRoot);
        port.SeedEntity(Entity(VideoFile(1, "raw.mkv", SrcRoot)) with { TagRefs = [] });
        var planner = new RenamerPlanner(port);
        var opts = new RenamerOptions { FilenameTemplate = "$title", FolderTemplate = "Sorted" };

        var plan = await planner.PlanAsync(RenamerFileKind.Video, 10, opts, Lookups(), default);

        var item = Assert.Single(plan.Items);
        Assert.Equal(RenamerStatus.SkipUnanchored, item.Status);
        Assert.Equal(item.OldFullPath, item.NewFullPath);
        Assert.Equal(Fwd(SrcRoot), item.TargetFolderPath);
        Assert.Contains("under none", item.Reason);
    }

    [Fact]
    public async Task Unmatched_NoRootAndNoTemplate_MovesNothing()
    {
        var port = new FakeRenamerDataPort();
        port.SeedEntity(Entity(VideoFile(1, "raw.mkv", SrcRoot)) with { TagRefs = [] });
        var planner = new RenamerPlanner(port);
        var opts = new RenamerOptions { FilenameTemplate = "$title" };

        var plan = await planner.PlanAsync(RenamerFileKind.Video, 10, opts, Lookups(), default);

        var item = Assert.Single(plan.Items);
        Assert.Equal(RenamerStatus.Rename, item.Status);
        Assert.Equal(Fwd(SrcRoot) + "/My Film.mkv", item.NewFullPath);
    }

    [Fact]
    public async Task ChosenRootNoLongerALibraryPath_IsSkipRootMissing_ForEveryFile()
    {
        // Cove no longer has this library path. The default would move the items to a place nobody chose for them.
        var port = Port(SrcRoot);
        port.SeedEntity(Entity(
            VideoFile(1, "a.mkv", SrcRoot),
            VideoFile(2, "b.mkv", SrcRoot)) with
        { StudioId = 42, TagRefs = [] });
        var planner = new RenamerPlanner(port);
        var opts = MoveOptions();
        var lk = Lookups(studio: new Dictionary<int, Destination> { [42] = Dest.At(StudioRoot) });

        var plan = await planner.PlanAsync(RenamerFileKind.Video, 10, opts, lk, default);

        Assert.Equal(2, plan.Items.Count);
        Assert.All(plan.Items, item =>
        {
            Assert.Equal(RenamerStatus.SkipRootMissing, item.Status);
            Assert.Equal(item.OldFullPath, item.NewFullPath);
            Assert.Contains("Studio:42(direct)", item.Reason);
        });
    }

    [Fact]
    public async Task ChosenRootNotOnDisk_IsSkipRootMissing_ForEveryFile()
    {
        var port = Port(SrcRoot, StudioRoot);
        port.MissingFolders.Add(StudioRoot);
        port.SeedEntity(Entity(
            VideoFile(1, "a.mkv", SrcRoot),
            VideoFile(2, "b.mkv", SrcRoot)) with
        { StudioId = 42, TagRefs = [] });
        var lk = Lookups(studio: new Dictionary<int, Destination> { [42] = Dest.At(StudioRoot) });

        var plan = await new RenamerPlanner(port).PlanAsync(RenamerFileKind.Video, 10, MoveOptions(), lk, default);

        Assert.Equal(2, plan.Items.Count);
        Assert.All(plan.Items, item =>
        {
            Assert.Equal(RenamerStatus.SkipRootMissing, item.Status);
            Assert.Equal(item.OldFullPath, item.NewFullPath);
            Assert.Contains("is not there now", item.Reason);
        });
    }

    [Fact]
    public async Task Excluded_ProducesSkipExcluded_ForEveryFile_NotSkipGated()
    {
        var port = Port(SrcRoot);
        port.SeedEntity(Entity(
            VideoFile(1, "a.mkv", SrcRoot),
            VideoFile(2, "b.mkv", SrcRoot)) with
        { TagRefs = [(7, "anime")] });
        var planner = new RenamerPlanner(port);
        var opts = MoveOptions();
        var lk = Lookups(excludeTags: new HashSet<int>([7]));

        var plan = await planner.PlanAsync(RenamerFileKind.Video, 10, opts, lk, default);

        Assert.Equal(2, plan.Items.Count);
        Assert.All(plan.Items, item =>
        {
            Assert.Equal(RenamerStatus.SkipExcluded, item.Status);
            Assert.Contains("Exclude:Tag:anime", item.Reason);
        });
    }

    [Fact]
    public async Task ATimedOutExcludeRule_SkipsEveryFile_AndNamesThePattern()
    {
        var port = Port(SrcRoot);
        port.SeedEntity(Entity(
            VideoFile(1, "a.mkv", SrcRoot),
            VideoFile(2, "b.mkv", SrcRoot)));
        var planner = new RenamerPlanner(port);
        var redos = new Regex("^(.+)+#$", RegexOptions.None, TimeSpan.FromMilliseconds(1));
        var lk = Lookups(excludePathRegex: [redos]);

        var plan = await planner.PlanAsync(RenamerFileKind.Video, 10, MoveOptions(), lk, default);

        Assert.Equal(2, plan.Items.Count);
        Assert.All(plan.Items, item =>
        {
            Assert.Equal(RenamerStatus.SkipRuleTimedOut, item.Status);
            Assert.Equal(item.OldFullPath, item.NewFullPath);
            Assert.Contains("Exclude:Path:regex:^(.+)+#$", item.Reason);
        });
    }

    [Fact]
    public async Task ExcludedAndGated_ReportsSkipExcluded_NotSkipGated()
    {
        var port = Port(SrcRoot);
        port.SeedEntity(Entity(VideoFile(1, "a.mkv", SrcRoot)) with { Organized = false, TagRefs = [(7, "anime")] });
        var planner = new RenamerPlanner(port);
        var opts = new RenamerOptions
        {
            FilenameTemplate = "$title",
            FolderTemplate = "Sorted",

            OnlyOrganized = true,
        };
        var lk = Lookups(excludeTags: new HashSet<int>([7]));

        var plan = await planner.PlanAsync(RenamerFileKind.Video, 10, opts, lk, default);

        var item = Assert.Single(plan.Items);
        Assert.Equal(RenamerStatus.SkipExcluded, item.Status);
        Assert.Contains("Exclude:Tag:anime", item.Reason);
    }

    [Fact]
    public async Task RoutedToSameFolder_SameName_IsNoOp_NotMove()
    {
        var port = Port(SrcRoot);
        port.SeedEntity(Entity(VideoFile(1, "My Film.mkv", SrcRoot)) with { StudioId = 999, TagRefs = [] });
        var planner = new RenamerPlanner(port);
        var opts = new RenamerOptions
        {
            FilenameTemplate = "$title",
            FolderRoot = SrcRoot,
        };

        var plan = await planner.PlanAsync(RenamerFileKind.Video, 10, opts, Lookups(), default);

        var item = Assert.Single(plan.Items);
        Assert.Equal(RenamerStatus.NoOp, item.Status);
        Assert.Equal(item.OldFullPath, item.NewFullPath);
    }

    [Fact]
    public async Task RoutedToSameFolder_SameName_IsNoOp_WhenTheHostSuppliedABackslashPath()
    {
        // On Windows Folder.Path can hold backslashes, and the confined target has forward slashes. The other
        // tests use Fwd(), which hides that.
        Assert.SkipUnless(OperatingSystem.IsWindows(), "asserts Windows backslash Folder.Path semantics");

        var rawSrcRoot = @"C:\library\incoming";
        var file = new RenamerFile(
            FileId: 1, Kind: RenamerFileKind.Video, Basename: "My Film.mkv", ParentFolderId: 5,
            ParentFolderPath: rawSrcRoot, Format: "mkv", Width: 1920, Height: 1080,
            Duration: 3600, VideoCodec: "h264", AudioCodec: "aac", FrameRate: 30);

        var port = Port(rawSrcRoot);
        port.SeedEntity(Entity(file) with { StudioId = 999, TagRefs = [] });
        var planner = new RenamerPlanner(port);
        var opts = new RenamerOptions
        {
            FilenameTemplate = "$title",
            FolderRoot = rawSrcRoot,
        };

        var plan = await planner.PlanAsync(RenamerFileKind.Video, 10, opts, Lookups(), default);

        var item = Assert.Single(plan.Items);
        Assert.Equal(RenamerStatus.NoOp, item.Status);
        Assert.Equal(item.OldFullPath, item.NewFullPath);
    }

    [Fact]
    public async Task DefaultDestination_WithAChosenRoot_RelocatesTheUnmatchedItem()
    {
        var port = Port(SrcRoot, DefaultRoot);
        port.SeedEntity(Entity(VideoFile(1, "raw.mkv", SrcRoot)) with { StudioId = 999, TagRefs = [] });
        var planner = new RenamerPlanner(port);
        var opts = new RenamerOptions
        {
            FilenameTemplate = "$title",
            FolderTemplate = "Sorted",
            FolderRoot = DefaultRoot,
        };

        var plan = await planner.PlanAsync(RenamerFileKind.Video, 10, opts, Lookups(), default);

        var item = Assert.Single(plan.Items);
        Assert.Equal(RenamerStatus.Move, item.Status);
        Assert.Equal(Fwd(DefaultRoot) + "/Sorted/My Film.mkv", item.NewFullPath);
    }
}
