using Microsoft.EntityFrameworkCore;
using Renamer.Execution;
using Renamer.Tests.TestSupport;

namespace Renamer.Tests.Execution.Journal;

public sealed class RevertJournalRetentionTests
{
    private static readonly DateTime Opened = new(2026, 8, 3, 10, 0, 0, DateTimeKind.Utc);

    private static DateTime JustOutside => Opened + CoveRevertJournal.RetentionWindow + TimeSpan.FromHours(1);

    private static DateTime JustInside => Opened + CoveRevertJournal.RetentionWindow - TimeSpan.FromHours(1);

    [Theory]
    [MemberData(nameof(MomentsTheNextBatchOpens))]
    public async Task TheOlderBatchIsPurgedOnlyWhenTheNextBatchOpensOutsideTheWindow(
        DateTime now, int survivingBatches, int survivingRows)
    {
        await using var db = await CoveContextFactory.CreateSqliteContextAsync();

        await SeedBatchAsync(db, "run-old", Opened, rows: 3);

        // Opening a batch is the only trigger of the purge.
        await new CoveRevertJournal(db).BeginBatchAsync("run-new", "run-new", RenamerFileKind.Video, now);

        Assert.Equal(survivingBatches, (await BatchRunIdsAsync(db, "run-old")).Count);
        Assert.Equal(survivingRows, (await RowRunIdsAsync(db, "run-old")).Count);

        Assert.Single(await BatchRunIdsAsync(db, "run-new"));
    }

    public static TheoryData<DateTime, int, int> MomentsTheNextBatchOpens() => new()
    {
        { JustOutside, 0, 0 },

        // Otherwise one automatic rename would destroy the undo of a deliberate run.
        { JustInside, 1, 3 },
    };

    [Fact]
    public async Task APartiallyRestoredBatchOutsideTheWindow_LosesItsRemainingRowsAndItsBatchRow()
    {
        // Half a batch would make a later undo partial, and nothing would say so.
        await using var db = await CoveContextFactory.CreateSqliteContextAsync();

        var journal = await SeedBatchAsync(db, "run-old", Opened, rows: 4);
        await journal.DeleteRowAsync("run-old", seq: 1, unrestorable: false);
        await journal.DeleteRowAsync("run-old", seq: 2, unrestorable: true);
        Assert.Equal(2, (await RowRunIdsAsync(db, "run-old")).Count);

        await new CoveRevertJournal(db).BeginBatchAsync("run-new", "run-new", RenamerFileKind.Video, JustOutside);

        Assert.Empty(await RowRunIdsAsync(db, "run-old"));
        Assert.Empty(await BatchRunIdsAsync(db, "run-old"));
    }

    [Fact]
    public async Task TheNewestBatchIsNotExempt_ItExpiresLikeAnyOther()
    {
        await using var db = await CoveContextFactory.CreateSqliteContextAsync();

        var journal = await SeedBatchAsync(db, "run-only", Opened, rows: 2);

        await journal.PurgeExpiredAsync(JustOutside);

        Assert.Empty(await BatchRunIdsAsync(db, "run-only"));
        Assert.Empty(await RowRunIdsAsync(db, "run-only"));
        Assert.Null(await journal.ReadUndoTargetAsync());
    }

    [Fact]
    public async Task OnePurge_RemovesOnlyTheBatchOpenedBeforeTheCutoff()
    {
        await using var db = await CoveContextFactory.CreateSqliteContextAsync();

        var now = new DateTime(2026, 9, 1, 0, 0, 0, DateTimeKind.Utc);
        await SeedBatchAsync(db, "run-expired", now - CoveRevertJournal.RetentionWindow - TimeSpan.FromMinutes(1), rows: 2);
        await SeedBatchAsync(db, "run-live", now - CoveRevertJournal.RetentionWindow + TimeSpan.FromMinutes(1), rows: 2);

        await new CoveRevertJournal(db).PurgeExpiredAsync(now);

        Assert.Empty(await BatchRunIdsAsync(db, "run-expired"));
        Assert.Empty(await RowRunIdsAsync(db, "run-expired"));
        Assert.Single(await BatchRunIdsAsync(db, "run-live"));
        Assert.Equal(2, (await RowRunIdsAsync(db, "run-live")).Count);
    }

    [Fact]
    public async Task PurgingAManyRowBatch_IssuesABoundedNumberOfStatements_NotOnePerRow()
    {
        // A batch can hold as many rows as the library has files, so one delete for each row is not acceptable.
        const int rows = 300;
        var counter = new CommandCountingInterceptor();
        await using var db = await CoveContextFactory.CreateSqliteContextAsync(counter);
        await SeedBatchAsync(db, "run-old", Opened, rows);

        counter.ReaderCount = 0;
        counter.NonQueryTexts.Clear();
        await new CoveRevertJournal(db).PurgeExpiredAsync(JustOutside);

        Assert.Empty(await RowRunIdsAsync(db, "run-old"));
        Assert.InRange(counter.ReaderCount + counter.NonQueryTexts.Count, 1, 8);
    }

    // Disposing the journal writes its buffered rows.
    private static async Task<CoveRevertJournal> SeedBatchAsync(
        DbContext db, string runId, DateTime openedAt, int rows)
    {
        await using (var writing = new CoveRevertJournal(db))
        {
            await writing.BeginBatchAsync(runId, runId, RenamerFileKind.Video, openedAt);

            for (int i = 1; i <= rows; i++)
            {
                await writing.AppendAsync(
                    new RevertRow(runId, Seq: 0, EntityId: 100 + i, FileId: 200 + i, $"/media/{runId}/{i}.mkv", ""));
            }
        }

        return new CoveRevertJournal(db);
    }

    // From the table, because the journal's own readers answer only about the newest batch.
    private static Task<List<string>> BatchRunIdsAsync(DbContext db, string runId) =>
        db.Set<RevertBatchEntity>().AsNoTracking().Where(b => b.RunId == runId).Select(b => b.RunId).ToListAsync();

    private static Task<List<long>> RowRunIdsAsync(DbContext db, string runId) =>
        db.Set<RevertRowEntity>().AsNoTracking().Where(r => r.RunId == runId).Select(r => r.Seq).ToListAsync();
}
