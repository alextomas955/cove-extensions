using Renamer.Execution;
using Renamer.Options;
using Renamer.Planner;
using Renamer.Tests.TestSupport;

namespace Renamer.Tests.Execution.Collisions;

public sealed class SuffixBudgetTests
{
    private const string SourceBasename = "a.mkv";
    private const string PlannedBasename = "target.mkv";

    private const string SuffixedBasename = "target (1).mkv";

    // The length of " (1)".
    private const int SuffixCost = 4;

    private sealed record Run(
        RenamerExecutor.RenamerRunResult Result, CapturingEventBus Bus, string DbBasename);

    // The budget is relative to the planned path, because the length of the temp directory varies.
    private static async Task<Run> RenameOntoATakenNameAsync(TempDir dir, int budgetOverPlanned)
    {
        await using var db = await CoveContextFactory.CreateSqliteContextAsync();
        string folderPath = dir.Root.Replace('\\', '/');
        var (_, videoId, fileA) = await ExecutorTestSeed.SeedVideoAsync(db, folderPath, SourceBasename, "Film A");

        // The file has no row, so only the check on disk sees it.
        File.WriteAllText(Path.Combine(dir.Root, SourceBasename), "A-bytes");
        File.WriteAllText(Path.Combine(dir.Root, PlannedBasename), "occupant");

        string plannedFullPath = $"{folderPath}/{PlannedBasename}";
        var plan = new RenamerPlan(videoId, RenamerFileKind.Video,
        [
            new RenamerPlanItem(fileA, $"{folderPath}/{SourceBasename}", plannedFullPath,
                RenamerStatus.Rename, PlannedBasename, folderPath),
        ]);

        var bus = new CapturingEventBus();
        var executor = new RenamerExecutor(
            new CoveRenamerDataPort(db), bus, new CoveRevertJournal(db), "run-test");

        var result = await executor.ExecuteAsync(
            plan,
            new RenamerOptions { FullPathMax = plannedFullPath.Length + budgetOverPlanned });

        var (basename, _) = await ExecutorTestSeed.ReadFileAsync(db, fileA);
        return new Run(result, bus, basename);
    }

    [Fact]
    public async Task ASuffixThatCrossesTheBudget_IsSkipped_AndTheSourceStaysPut()
    {
        using var dir = new TempDir();

        var run = await RenameOntoATakenNameAsync(dir, budgetOverPlanned: 0);

        var skipped = Assert.Single(run.Result.Skipped);
        Assert.Equal(RenamerStatus.SkipTooLong, skipped.Status);
        Assert.Contains("FullPathMax", skipped.Reason);
        Assert.Empty(run.Result.Renamed);
        Assert.Empty(run.Result.Failed);

        Assert.Equal("A-bytes", File.ReadAllText(Path.Combine(dir.Root, SourceBasename)));
        Assert.False(File.Exists(Path.Combine(dir.Root, SuffixedBasename)),
            "the suffixed path the budget forbids must not be written");
        Assert.Equal(SourceBasename, run.DbBasename);
        Assert.Empty(run.Bus.Published);
    }

    [Fact]
    public async Task TheSameArrangement_WithRoomForTheSuffix_RenamesToTheSuffixedName()
    {
        using var dir = new TempDir();

        var run = await RenameOntoATakenNameAsync(dir, budgetOverPlanned: SuffixCost);

        var renamed = Assert.Single(run.Result.Renamed);
        Assert.Equal($"{dir.Root.Replace('\\', '/')}/{SuffixedBasename}", renamed.NewPath);
        Assert.Empty(run.Result.Skipped);

        Assert.Equal("A-bytes", File.ReadAllText(Path.Combine(dir.Root, SuffixedBasename)));
        Assert.Equal(SuffixedBasename, run.DbBasename);
        Assert.Single(run.Bus.Published);
    }
}
