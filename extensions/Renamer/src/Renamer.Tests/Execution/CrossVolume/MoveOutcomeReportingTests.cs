using Renamer.Execution;
using Renamer.Options;
using Renamer.Planner;
using Renamer.Tests.TestSupport;

namespace Renamer.Tests.Execution.CrossVolume;

// A move to another drive, because the seam after the copy can stop one on every platform. The collection is
// there because it maps a drive letter.
[Collection(SubstDriveScope.CollectionName)]
public sealed class MoveOutcomeReportingTests
{
    // The user has to do something about a move that failed, and a cancel is their own.
    [Theory]
    [InlineData(RenamerStatus.SkipVerifyFailed, true)]
    [InlineData(RenamerStatus.SkipNoSpace, true)]
    [InlineData(RenamerStatus.SkipCancelled, false)]
    public async Task AMoveThatDidNotHappen_IsReportedWithItsCause_AndTheFileStays(RenamerStatus cause, bool countsAsFailed)
    {
        Assert.SkipUnless(SecondVolume.IsAvailable, SecondVolume.UnavailableReason);

        using var src = new TempDir();
        using var dst = new SecondVolume();
        await using var db = await CoveContextFactory.CreateSqliteContextAsync();
        string srcFolder = src.Root.Replace('\\', '/');
        string dstFolder = dst.Root.Replace('\\', '/').TrimEnd('/');
        var (_, videoId, fileId) =
            await ExecutorTestSeed.SeedVideoAsync(db, srcFolder, "clip.mkv", "My Film");

        string oldFull = srcFolder + "/clip.mkv";
        File.WriteAllText(Path.Combine(src.Root, "clip.mkv"), "the real bytes");

        string newFull = dstFolder + "/My Film.mkv";
        Assert.False(
            VolumeClassifier.SameVolume(oldFull, newFull),
            "precondition: the destination must be on a second filesystem, or the same-volume mover "
                + "runs and there is no copy to verify");

        var cross = new CrossVolumeMover(
            (inFlight, ct) => cause == RenamerStatus.SkipCancelled
                ? throw new OperationCanceledException()
                : File.WriteAllTextAsync(inFlight, "corrupted", ct));
        var executor = new RenamerExecutor(
            new CoveRenamerDataPort(db), new CapturingEventBus(), new CoveRevertJournal(db),
            "run-test", cross)
        {
            FreeSpaceProbe = _ => cause == RenamerStatus.SkipNoSpace ? 0 : long.MaxValue,
        };

        var plan = new RenamerPlan(videoId, RenamerFileKind.Video,
        [
            new RenamerPlanItem(
                fileId, oldFull, newFull, RenamerStatus.Move, "My Film.mkv", dstFolder),
        ]);

        var result = await executor.ExecuteAsync(plan, new RenamerOptions());

        var item = Assert.Single(countsAsFailed ? result.Failed : result.Skipped);
        Assert.Equal(cause, item.Status);
        Assert.Empty(result.Renamed);

        Assert.True(File.Exists(Path.Combine(src.Root, "clip.mkv")));
        Assert.Equal("the real bytes", File.ReadAllText(Path.Combine(src.Root, "clip.mkv")));
        Assert.False(File.Exists(Path.Combine(dst.Root, "My Film.mkv")));
    }
}
