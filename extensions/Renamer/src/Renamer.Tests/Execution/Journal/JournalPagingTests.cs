using System.Data.Common;
using Cove.Core.Auth;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Diagnostics;
using Renamer.Contracts;
using Renamer.Execution;
using Renamer.Tests.TestSupport;
using static Renamer.Tests.TestSupport.HttpResultUnwrap;
using Renamed = Renamer.Tests.TestSupport.RenamedBatchFixture.Renamed;

namespace Renamer.Tests.Execution.Journal;

public sealed class JournalPagingTests
{
    // Three full pages and a short one.
    private const int PageLimit = 3;
    private const int RowCount = 10;

    // Fewer, because these are real files. Still more than one page.
    private const int UndoRowCount = 7;

    private const string RunId = "paging-run";

    private static readonly DateTime Opened = new(2026, 8, 11, 9, 0, 0, DateTimeKind.Utc);

    [Fact]
    public async Task ABatchLargerThanThePageLimit_PagesIntoEveryRowExactlyOnce_InOneDescendingSeries()
    {
        await using var db = await CoveContextFactory.CreateSqliteContextAsync();

        await using var journal = await SeedRowsAsync(db, RowCount);

        var pages = new List<IReadOnlyList<RevertRow>>();
        long cursor = long.MaxValue;
        while (true)
        {
            Assert.True(pages.Count <= RowCount, "the cursor stopped advancing - see the guard note below");
            var page = await journal.ReadBatchPageAsync(RunId, cursor, PageLimit);
            if (page.Count == 0)
            {
                break;
            }

            pages.Add(page);
            cursor = page[^1].Seq;
        }

        Assert.Equal(4, pages.Count);
        Assert.Equal([3, 3, 3, 1], pages.Select(p => p.Count));

        // Checked as one series, because an order defect shows at the page boundary.
        var series = pages.SelectMany(p => p.Select(r => r.Seq)).ToList();
        Assert.Equal(RowCount, series.Count);
        Assert.Equal(RowCount, series.Distinct().Count());
        Assert.Equal(series.OrderByDescending(s => s), series);
        Assert.Equal(Enumerable.Range(1, RowCount).Select(i => (long)i).Reverse(), series);
    }

    [Fact]
    public async Task APageNeverReturnsMoreRowsThanTheLimitItWasGiven()
    {
        await using var db = await CoveContextFactory.CreateSqliteContextAsync();

        await using var journal = await SeedRowsAsync(db, RowCount);

        Assert.Single(await journal.ReadBatchPageAsync(RunId, long.MaxValue, limit: 1));
        Assert.Equal(PageLimit, (await journal.ReadBatchPageAsync(RunId, long.MaxValue, PageLimit)).Count);

        Assert.Equal(RowCount, (await journal.ReadBatchPageAsync(RunId, long.MaxValue, RowCount * 10)).Count);
    }

    [Fact]
    public async Task RetiringRowsBetweenPages_NeitherSkipsNorRepeatsARow()
    {
        // Restored rows are deleted, so a second page by offset would skip rows.
        await using var db = await CoveContextFactory.CreateSqliteContextAsync();

        await using var journal = await SeedRowsAsync(db, RowCount);

        var seen = new List<long>();
        long cursor = long.MaxValue;
        for (int guard = 0; guard <= RowCount; guard++)
        {
            Assert.True(guard < RowCount, "the cursor stopped advancing");
            var page = await journal.ReadBatchPageAsync(RunId, cursor, PageLimit);
            if (page.Count == 0)
            {
                break;
            }

            seen.AddRange(page.Select(r => r.Seq));
            cursor = page[^1].Seq;

            foreach (var row in page)
            {
                await journal.DeleteRowAsync(row.RunId, row.Seq, unrestorable: false);
            }
        }

        Assert.Equal(Enumerable.Range(1, RowCount).Select(i => (long)i).Reverse(), seen);
        Assert.Empty(await JournalPageReader.ReadAllRowsAsync(journal, RunId, PageLimit));
    }

    [Fact]
    public async Task APageReadForARunWithNoRows_IsEmptyRatherThanAThrow()
    {
        await using var db = await CoveContextFactory.CreateSqliteContextAsync();

        await using var journal = await SeedRowsAsync(db, RowCount);

        Assert.Empty(await journal.ReadBatchPageAsync("no-such-run", long.MaxValue, PageLimit));

        Assert.Empty(await journal.ReadBatchPageAsync(RunId, belowSeq: 1, PageLimit));
    }

    [Fact]
    public async Task AMultiPageUndoWhereEveryRowStopsRetryably_Terminates_AttemptsEachRowOnce_AndLeavesThemAll()
    {
        // A row that can be retried stays in the table. A cursor that does not pass it reads the first page for
        // ever, and the command budget turns that into a failure.
        using var dir = new TempDir();
        using var budget = new CommandBudget();
        await using var db = await CoveContextFactory.CreateSqliteContextAsync(budget);
        var (ext, seeded) = await RenameManyAsync(db, dir, UndoRowCount);

        // Undo does not overwrite, so no row can be restored.
        foreach (var s in seeded)
        {
            File.WriteAllText(s.OldFull, "someone else's file");
        }

        budget.Arm(MaxUndoCommands);
        UndoResult undo;
        try
        {
            undo = ValueOf<UndoResult>(await ext.UndoAsync(
                Write, new RecordingAuthorizationService(), budget.Token));
        }
        catch (OperationCanceledException)
        {
            Assert.Fail(
                $"the undo issued over {MaxUndoCommands} commands for {UndoRowCount} rows, "
                + "so its paging cursor stopped advancing");
            throw;
        }

        Assert.Equal(0, undo.Undone);
        Assert.Equal(UndoRowCount, undo.SkippedCount);
        Assert.Equal(
            seeded.Select(s => s.FileId).Order(),
            undo.SkippedSample.Select(e => e.FileId).Order());

        await using var journal = new CoveRevertJournal(db);
        Assert.Equal(UndoRowCount, (await JournalPageReader.ReadAllRowsAsync(journal, RunId, PageLimit)).Count);

        var summary = await journal.ReadUndoTargetAsync();
        Assert.NotNull(summary);
        Assert.Equal(UndoRowCount, summary.Value.Remaining);
        Assert.Equal(0, summary.Value.RestoredCount);
    }

    [Fact]
    public async Task AMultiPageUndo_RestoresEveryRestorableRow_AndTheAggregateReconciles()
    {
        using var dir = new TempDir();
        await using var db = await CoveContextFactory.CreateSqliteContextAsync();
        var (ext, seeded) = await RenameManyAsync(db, dir, UndoRowCount);

        var undo = ValueOf<UndoResult>(await ext.UndoAsync(Write, new RecordingAuthorizationService(), default));

        Assert.Equal(UndoRowCount, undo.Undone);
        Assert.Equal(0, undo.SkippedCount);
        Assert.Equal(0, undo.FailedCount);

        foreach (var s in seeded)
        {
            Assert.True(File.Exists(s.OldFull), $"restored {s.OldFull}");
            Assert.False(File.Exists(s.NewFull));
        }

        await using var journal = new CoveRevertJournal(db);
        Assert.Empty(await JournalPageReader.ReadAllRowsAsync(journal, RunId, PageLimit));

        var summary = await journal.ReadUndoTargetAsync();
        Assert.NotNull(summary);
        Assert.Equal(UndoRowCount, summary.Value.OriginalCount);
        Assert.Equal(UndoRowCount, summary.Value.RestoredCount);
        Assert.Equal(0, summary.Value.Remaining);
        Assert.Equal(
            summary.Value.OriginalCount,
            summary.Value.RestoredCount + summary.Value.UnrestorableCount + summary.Value.Remaining);
    }

    // Far more than a correct undo needs.
    private const int MaxUndoCommands = 5_000;

    private static FakePrincipalAccessor Write =>
        FakePrincipalAccessor.WithPermissions(Permissions.VideosRead, Permissions.VideosWrite);

    private sealed class CommandBudget : DbCommandInterceptor, IDisposable
    {
        private readonly CancellationTokenSource _cts = new();
        private int _remaining = int.MaxValue;

        public CancellationToken Token => _cts.Token;

        public void Arm(int commands) => Volatile.Write(ref _remaining, commands);

        public void Dispose() => _cts.Dispose();

        public override InterceptionResult<DbDataReader> ReaderExecuting(
            DbCommand command, CommandEventData eventData, InterceptionResult<DbDataReader> result)
        {
            Spend();
            return result;
        }

        public override ValueTask<InterceptionResult<DbDataReader>> ReaderExecutingAsync(
            DbCommand command, CommandEventData eventData, InterceptionResult<DbDataReader> result,
            CancellationToken cancellationToken = default)
        {
            Spend();
            return ValueTask.FromResult(result);
        }

        public override InterceptionResult<int> NonQueryExecuting(
            DbCommand command, CommandEventData eventData, InterceptionResult<int> result)
        {
            Spend();
            return result;
        }

        public override ValueTask<InterceptionResult<int>> NonQueryExecutingAsync(
            DbCommand command, CommandEventData eventData, InterceptionResult<int> result,
            CancellationToken cancellationToken = default)
        {
            Spend();
            return ValueTask.FromResult(result);
        }

        private void Spend()
        {
            if (Interlocked.Decrement(ref _remaining) < 0)
            {
                _cts.Cancel();
            }
        }
    }


    private static async Task<CoveRevertJournal> SeedRowsAsync(DbContext db, int rows)
    {
        var journal = new CoveRevertJournal(db);
        await journal.BeginBatchAsync(RunId, RunId, RenamerFileKind.Video, Opened);

        for (int i = 1; i <= rows; i++)
        {
            await journal.AppendAsync(
                new RevertRow(RunId, Seq: 0, EntityId: 100 + i, FileId: 200 + i, $"/media/old/{i}.mkv", ""));
        }

        return journal;
    }

    private static Task<(RenamerHost ext, IReadOnlyList<Renamed> seeded)> RenameManyAsync(
        DbContext db, TempDir dir, int count)
        => RenamedBatchFixture.CreateAsync(dir, db, RunId, count, undoPageSize: PageLimit);
}
