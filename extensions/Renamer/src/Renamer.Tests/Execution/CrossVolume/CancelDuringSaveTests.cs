using Microsoft.EntityFrameworkCore;
using Renamer.Execution;
using Renamer.Options;
using Renamer.Planner;
using Renamer.Tests.TestSupport;

namespace Renamer.Tests.Execution.CrossVolume;

// Across volumes, because only that rollback copies and so can be stopped part way by a cancel.
[Collection(SubstDriveScope.CollectionName)]
public sealed class CancelDuringSaveTests
{
    private const string RunId = "run-test";

    [Fact]
    public async Task ACommittedRename_StillGetsItsUndoRow()
    {
        Assert.SkipUnless(SecondVolume.IsAvailable, SecondVolume.UnavailableReason);

        using var source = new TempDir();
        using var destination = new SecondVolume();
        var (db, conn) = await CoveContextFactory.CreateSqliteContextAsync();
        try
        {
            var (plan, fileId) = await SeedMoveAsync(db, source.Root, destination.Root);
            await using var journal = new CoveRevertJournal(db);
            await journal.BeginBatchAsync(RunId, RunId, RenamerFileKind.Video, DateTime.UtcNow);

            await RunCancelledAsync(db, journal, plan, SaveEnd.Commits);

            Assert.True(File.Exists(Path.Combine(destination.Root, "b.mkv")));
            Assert.Equal(fileId, Assert.Single(await JournalPageReader.ReadAllRowsAsync(journal, RunId)).FileId);
        }
        finally
        {
            await db.DisposeAsync();
            await conn.DisposeAsync();
        }
    }

    [Theory]
    [InlineData(SaveEnd.Refused)]
    [InlineData(SaveEnd.CommitsAnotherPath)]
    public async Task AFailedRename_GoesAllTheWayBack(SaveEnd end)
    {
        Assert.SkipUnless(SecondVolume.IsAvailable, SecondVolume.UnavailableReason);

        using var source = new TempDir();
        using var destination = new SecondVolume();
        var (db, conn) = await CoveContextFactory.CreateSqliteContextAsync();
        try
        {
            var (plan, fileId) = await SeedMoveAsync(db, source.Root, destination.Root);

            await RunCancelledAsync(db, new CoveRevertJournal(db), plan, end);

            Assert.True(File.Exists(Path.Combine(source.Root, "a.mkv")));
            Assert.False(File.Exists(Path.Combine(destination.Root, "b.mkv")));
            Assert.Equal(
                plan.Items[0].OldFullPath, (await ExecutorTestSeed.ReadFileAsync(db, fileId)).path);
        }
        finally
        {
            await db.DisposeAsync();
            await conn.DisposeAsync();
        }
    }

    // The run may end by throwing the cancel. What it leaves behind is what each case asserts.
    private static async Task RunCancelledAsync(DbContext db, CoveRevertJournal journal, RenamerPlan plan, SaveEnd end)
    {
        using var run = new CancellationTokenSource();
        var executor = new RenamerExecutor(
            new CancelDuringSaveDataPort(db, run, end), new CapturingEventBus(), journal, RunId);
        await Record.ExceptionAsync(() => executor.ExecuteAsync(plan, new RenamerOptions(), ct: run.Token));
    }

    private static async Task<(RenamerPlan Plan, int FileId)> SeedMoveAsync(
        DbContext db, string sourceRoot, string destinationRoot)
    {
        string sourceFolder = sourceRoot.Replace('\\', '/').TrimEnd('/');
        string destinationFolder = destinationRoot.Replace('\\', '/').TrimEnd('/');
        var (_, videoId, fileId) = await ExecutorTestSeed.SeedVideoAsync(db, sourceFolder, "a.mkv", "Film A");
        await File.WriteAllTextAsync(Path.Combine(sourceRoot, "a.mkv"), "bytes");

        return (new RenamerPlan(videoId, RenamerFileKind.Video,
        [
            new RenamerPlanItem(fileId, sourceFolder + "/a.mkv", destinationFolder + "/b.mkv",
                RenamerStatus.Move, "b.mkv", destinationFolder),
        ]), fileId);
    }
}
