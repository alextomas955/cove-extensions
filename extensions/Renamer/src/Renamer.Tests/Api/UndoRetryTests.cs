using Cove.Core.Auth;
using Cove.Core.Entities;
using Microsoft.EntityFrameworkCore;
using Renamer.Contracts;
using Renamer.Execution;
using Renamer.Options;
using Renamer.Tests.TestSupport;
using static Renamer.Tests.TestSupport.HttpResultUnwrap;
using Renamed = Renamer.Tests.TestSupport.RenamedBatchFixture.Renamed;

namespace Renamer.Tests.Api;

public sealed class UndoRetryTests
{
    private const string RunId = "retry-run";

    [Fact]
    public async Task APartialUndo_RetiresOnlyTheRowsThatCameBack_AndLeavesTheRestInTheTable()
    {
        using var dir = new TempDir();
        await using var db = await CoveContextFactory.CreateSqliteContextAsync();
        var (ext, comes, stays) = await RenameTwoAsync(db, dir);

        // Undo does not overwrite this, so the entry fails and its row stays.
        File.WriteAllText(stays.OldFull, "someone else's file");

        var undo = ValueOf<UndoResult>(await ext.UndoAsync(Write, new RecordingAuthorizationService(), default));

        Assert.Equal(1, undo.Undone);
        Assert.Single(undo.SkippedSample);
        Assert.Equal(1, undo.SkippedCount);
        Assert.Empty(undo.FailedSample);
        Assert.Equal(0, undo.FailedCount);
        Assert.True(File.Exists(comes.OldFull), "the restorable file is back");
        Assert.True(File.Exists(stays.NewFull), "the blocked file never moved");

        await using var journal = new CoveRevertJournal(db);
        var open = await JournalPageReader.ReadWholeUndoTargetAsync(journal);
        Assert.NotNull(open);
        var remaining = Assert.Single(open.Rows);
        Assert.Equal(stays.FileId, remaining.FileId);
    }

    [Fact]
    public async Task AnUndoCancelledPartWay_KeepsTheRecordOfWhatItRestored_AndTheNextOneFinishes()
    {
        using var dir = new TempDir();
        await using var db = await CoveContextFactory.CreateSqliteContextAsync();
        var (_, first, second) = await RenameTwoAsync(db, dir);
        using var request = new CancellationTokenSource();
        var bus = new CapturingEventBus { OnPublish = request.Cancel };
        var (ext, _) = await ExtensionHarness.CreateWithSharedContextAsync(db, new RenamerOptions(), bus);

        // The event follows the save of the first restored file, so one is back and one is still renamed.
        await Assert.ThrowsAnyAsync<OperationCanceledException>(
            () => ext.UndoAsync(Write, new RecordingAuthorizationService(), request.Token));

        await using var journal = new CoveRevertJournal(db);
        var cancelled = await journal.ReadUndoTargetAsync();
        Assert.Equal(1, cancelled!.Value.RestoredCount);
        Assert.Equal(1, cancelled.Value.Remaining);

        var undo = ValueOf<UndoResult>(await ext.UndoAsync(Write, new RecordingAuthorizationService(), default));

        Assert.Equal(1, undo.Undone);
        Assert.Equal(0, undo.SkippedCount);
        Assert.True(File.Exists(first.OldFull));
        Assert.True(File.Exists(second.OldFull));
        Assert.Equal(0, (await journal.ReadUndoTargetAsync())!.Value.Remaining);
    }

    [Fact]
    public async Task ARowWhoseFileLeftTheLibrary_IsRetiredAsUnrestorable_AndNeverOfferedAgain()
    {
        using var dir = new TempDir();
        await using var db = await CoveContextFactory.CreateSqliteContextAsync();
        var (ext, comes, gone) = await RenameTwoAsync(db, dir);

        // Nothing carries this id any more, so no later attempt can succeed.
        db.Set<VideoFile>().Remove(await db.Set<VideoFile>().SingleAsync(f => f.Id == gone.FileId));
        await db.SaveChangesAsync();

        var undo = ValueOf<UndoResult>(await ext.UndoAsync(Write, new RecordingAuthorizationService(), default));

        Assert.Equal(1, undo.Undone);
        Assert.Equal(1, undo.SkippedCount);
        var stopped = Assert.Single(undo.SkippedSample);
        Assert.Equal(gone.FileId, stopped.FileId);

        await using var journal = new CoveRevertJournal(db);

        Assert.Null(await JournalPageReader.ReadWholeUndoTargetAsync(journal));

        var summary = await journal.ReadUndoTargetAsync();
        Assert.NotNull(summary);
        Assert.Equal(2, summary.Value.OriginalCount);
        Assert.Equal(1, summary.Value.RestoredCount);
        Assert.Equal(1, summary.Value.UnrestorableCount);
        Assert.Equal(0, summary.Value.Remaining);
        Assert.True(File.Exists(comes.OldFull));
    }

    [Fact]
    public async Task TheOriginalCount_NeverMoves_SoRestoredPlusUnrestorablePlusRemainingAlwaysSumsToIt()
    {
        using var dir = new TempDir();
        await using var db = await CoveContextFactory.CreateSqliteContextAsync();
        // One comes back, one never can, and one is blocked for now.
        var (ext, seeded) = await RenameManyAsync(db, dir, ["comes", "gone", "blocked"]);
        var (comes, gone, blocked) = (seeded[0], seeded[1], seeded[2]);

        db.Set<VideoFile>().Remove(await db.Set<VideoFile>().SingleAsync(f => f.Id == gone.FileId));
        await db.SaveChangesAsync();
        File.WriteAllText(blocked.OldFull, "someone else's file");

        await ext.UndoAsync(Write, new RecordingAuthorizationService(), default);

        await using var journal = new CoveRevertJournal(db);
        var afterFirst = await journal.ReadUndoTargetAsync();
        Assert.NotNull(afterFirst);
        Assert.Equal(3, afterFirst.Value.OriginalCount);
        Assert.Equal(1, afterFirst.Value.RestoredCount);
        Assert.Equal(1, afterFirst.Value.UnrestorableCount);
        Assert.Equal(1, afterFirst.Value.Remaining);
        AssertReconciles(afterFirst.Value);

        File.Delete(blocked.OldFull);
        await ext.UndoAsync(Write, new RecordingAuthorizationService(), default);

        var afterRetry = await journal.ReadUndoTargetAsync();
        Assert.NotNull(afterRetry);
        Assert.Equal(3, afterRetry.Value.OriginalCount);
        Assert.Equal(2, afterRetry.Value.RestoredCount);
        Assert.Equal(1, afterRetry.Value.UnrestorableCount);
        Assert.Equal(0, afterRetry.Value.Remaining);
        AssertReconciles(afterRetry.Value);
        Assert.True(File.Exists(comes.OldFull));
        Assert.True(File.Exists(blocked.OldFull));
    }

    private static void AssertReconciles(RevertOperationSummary summary) =>
        Assert.Equal(
            summary.OriginalCount,
            summary.RestoredCount + summary.UnrestorableCount + summary.Remaining);

    private static FakePrincipalAccessor Write =>
        FakePrincipalAccessor.WithPermissions(Permissions.VideosRead, Permissions.VideosWrite);

    private static async Task<(RenamerHost ext, Renamed first, Renamed second)> RenameTwoAsync(
        DbContext db, TempDir dir)
    {
        var (ext, seeded) = await RenameManyAsync(db, dir, ["one", "two"]);
        return (ext, seeded[0], seeded[1]);
    }

    private static Task<(RenamerHost ext, IReadOnlyList<Renamed> seeded)> RenameManyAsync(
        DbContext db, TempDir dir, IReadOnlyList<string> stems)
        => RenamedBatchFixture.CreateAsync(dir, db, RunId, stems);
}
