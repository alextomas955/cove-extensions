using System.Text.RegularExpressions;
using Renamer.Engine;
using Renamer.Options;
using Renamer.Planner;
using Renamer.Tests.TestSupport;

namespace Renamer.Tests.Planner;

public sealed class DestAnchoredMaxPathTests
{
    private static string ShortSource => OperatingSystem.IsWindows() ? @"C:\s" : "/s";
    private static string DeepRoot => OperatingSystem.IsWindows()
        ? @"D:\a\very\deeply\nested\destination\hierarchy\for\overflow"
        : "/a/very/deeply/nested/destination/hierarchy/for/overflow";

    private static string Fwd(string p) => p.Replace('\\', '/');

    private static RenamerFile VideoFile(string folderPath) =>
        new(FileId: 1, Kind: RenamerFileKind.Video, Basename: "raw.mkv", ParentFolderId: 5,
            ParentFolderPath: Fwd(folderPath), Format: "mkv", Width: 1920, Height: 1080,
            Duration: 3600, VideoCodec: "h264", AudioCodec: "aac", FrameRate: 30);

    private static RenamerEntity Entity(string title, RenamerFile file) =>
        new(EntityId: 10, Kind: RenamerFileKind.Video, Title: title, Code: "ABC-1", StudioName: "Acme",
            Date: new DateOnly(2024, 3, 2), Organized: true,
            Performers: [new RenamerPerformer(1, "Bob", null)], TagRefs: [], Files: [file],
            StudioId: 42);

    private static RouteLookups StudioLookup(string dest) =>
        new(
            new Dictionary<int, Destination> { [42] = Dest.At(dest) },
            new Dictionary<int, Destination>(),
            new Dictionary<string, Destination>(StringComparer.Ordinal),
            Array.Empty<(Regex, Destination)>());

    private static RouteLookups EmptyLookup() =>
        new(
            new Dictionary<int, Destination>(),
            new Dictionary<int, Destination>(),
            new Dictionary<string, Destination>(StringComparer.Ordinal),
            Array.Empty<(Regex, Destination)>());

    private static string Title => new('N', 60);

    // Between the two path lengths.
    private const int Max = 90;

    [Fact]
    public async Task RoutedDeepDestination_Overflows_SkipWithLengthReason()
    {
        var port = new FakeRenamerDataPort();
        port.SeedLibraryPaths(ShortSource, DeepRoot);
        port.SeedEntity(Entity(Title, VideoFile(ShortSource)));
        var planner = new RenamerPlanner(port);
        var opts = new RenamerOptions
        {
            FilenameTemplate = "$title",
            FolderTemplate = "Sorted",
            FullPathMax = Max,
        };

        var plan = await planner.PlanAsync(RenamerFileKind.Video, 10, opts, StudioLookup(DeepRoot), default);

        var item = Assert.Single(plan.Items);
        Assert.Equal(RenamerStatus.SkipTooLong, item.Status);
        Assert.Contains("FullPathMax", item.Reason);
    }

    [Fact]
    public async Task SameRender_FitsUnderShortSource_WhenNotRouted()
    {
        var port = new FakeRenamerDataPort();
        port.SeedLibraryPaths(ShortSource);
        port.SeedEntity(Entity(Title, VideoFile(ShortSource)));
        var planner = new RenamerPlanner(port);
        var opts = new RenamerOptions
        {
            FilenameTemplate = "$title",
            FolderTemplate = "Sorted",
            FullPathMax = Max,
        };

        var plan = await planner.PlanAsync(RenamerFileKind.Video, 10, opts, EmptyLookup(), default);

        var item = Assert.Single(plan.Items);
        Assert.Equal(RenamerStatus.Move, item.Status);
        Assert.Equal(Fwd(ShortSource) + "/Sorted", item.TargetFolderPath);
    }

    // The budget must not subtract the longer name of a copy between volumes. A smaller budget would drop
    // fields and cut the name of every file near the limit.

    // The two roots have one length, so one budget fits both platforms.
    private static string BoundaryRoot => OperatingSystem.IsWindows() ? @"D:\d" : "/ddd";

    private const string BoundaryFolder = "S";
    private const string BoundaryTitle = "Boundary";

    // Written out, because the engine would agree with itself.
    private const string BoundaryBasename = "Boundary.mkv";

    // root(4) + "/" + folder(1) + "/" + basename(12)
    private const int BoundaryAbsoluteLength = 19;

    private static RouteLookups BoundaryLookup() =>
        new(
            new Dictionary<int, Destination> { [42] = Dest.At(BoundaryRoot, BoundaryFolder) },
            new Dictionary<int, Destination>(),
            new Dictionary<string, Destination>(StringComparer.Ordinal),
            Array.Empty<(Regex, Destination)>());

    private static async Task<RenamerPlanItem> PlanAtBudgetAsync(int fullPathMax)
    {
        var port = new FakeRenamerDataPort();
        port.SeedLibraryPaths(ShortSource, BoundaryRoot);
        port.SeedEntity(Entity(BoundaryTitle, VideoFile(ShortSource)));
        var opts = new RenamerOptions
        {
            FilenameTemplate = "$title",
            FullPathMax = fullPathMax,
        };

        var plan = await new RenamerPlanner(port).PlanAsync(
            RenamerFileKind.Video, 10, opts, BoundaryLookup(), default);
        return Assert.Single(plan.Items);
    }

    [Fact]
    public async Task AtTheBudgetExactly_TheItemIsPlanned_WithTheBasenameWrittenBelow()
    {
        var item = await PlanAtBudgetAsync(BoundaryAbsoluteLength);

        Assert.Equal(RenamerStatus.Move, item.Status);
        Assert.Equal(BoundaryBasename, item.NewBasename);
    }

    [Fact]
    public async Task OneCharacterOverTheBudget_IsRejected_NamingTheLengthItMeasured()
    {
        var item = await PlanAtBudgetAsync(BoundaryAbsoluteLength - 1);

        Assert.Equal(RenamerStatus.SkipTooLong, item.Status);
        // The message also proves BoundaryAbsoluteLength.
        Assert.Equal(
            $"resolved absolute path length {BoundaryAbsoluteLength} exceeds FullPathMax {BoundaryAbsoluteLength - 1}",
            item.Reason);
    }

    // A folder the planner cannot find holds no rows, and no name is then taken in it.
    private const int BoundaryFolderId = 77;

    private static async Task<RenamerPlanItem> PlanAtBudgetWithTheNameTakenAsync(int fullPathMax)
    {
        var port = new FakeRenamerDataPort();
        port.SeedLibraryPaths(ShortSource, BoundaryRoot);
        port.SeedEntity(Entity(BoundaryTitle, VideoFile(ShortSource)));
        port.SeedFolder($"{Fwd(BoundaryRoot)}/{BoundaryFolder}", BoundaryFolderId);
        port.SeedOccupied(BoundaryFolderId, BoundaryBasename, fileId: 2);
        var opts = new RenamerOptions
        {
            FilenameTemplate = "$title",
            FullPathMax = fullPathMax,
        };

        var plan = await new RenamerPlanner(port).PlanAsync(
            RenamerFileKind.Video, 10, opts, BoundaryLookup(), default);
        return Assert.Single(plan.Items);
    }

    [Fact]
    public async Task AtTheBudgetExactly_WithTheRenderedNameTaken_IsRejectedRatherThanPlannedSuffixed()
    {
        var item = await PlanAtBudgetWithTheNameTakenAsync(BoundaryAbsoluteLength);

        Assert.Equal(RenamerStatus.SkipTooLong, item.Status);
        // " (1)" adds four characters.
        Assert.Equal(
            $"resolved absolute path length {BoundaryAbsoluteLength + 4} exceeds "
                + $"FullPathMax {BoundaryAbsoluteLength}",
            item.Reason);
        Assert.Equal("raw.mkv", item.NewBasename);
        Assert.Equal(item.OldFullPath, item.NewFullPath);
    }
}
