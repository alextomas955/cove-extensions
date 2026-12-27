using Microsoft.EntityFrameworkCore;
using Renamer.Execution;

namespace Renamer.Tests.Execution.Journal;

public sealed class RevertJournalBufferedAppendTests
{
    private static readonly DateTime Opened = new(2026, 9, 19, 10, 0, 0, DateTimeKind.Utc);

    private static RevertRow Row(string runId, int i) =>
        new(runId, Seq: 0, EntityId: 100 + i, FileId: 200 + i, $"/media/old/{i}.mkv", "");

    private static async Task AppendAsync(CoveRevertJournal journal, string runId, int rows)
    {
        for (int i = 0; i < rows; i++)
        {
            await journal.AppendAsync(Row(runId, i));
        }
    }

    [Theory]
    [InlineData(1)]
    [InlineData(CoveRevertJournal.AppendFlushEvery - 1)]
    [InlineData(CoveRevertJournal.AppendFlushEvery)]
    [InlineData(CoveRevertJournal.AppendFlushEvery + 1)]
    [InlineData((CoveRevertJournal.AppendFlushEvery * 2) + 7)]
    public async Task AFinishedRun_HasEveryRowAndATallyThatMatches(int rows)
    {
        await using var db = await CoveContextFactory.CreateSqliteContextAsync();

        await using (var journal = new CoveRevertJournal(db))
        {
            await journal.BeginBatchAsync("run", "op", RenamerFileKind.Video, Opened);
            await AppendAsync(journal, "run", rows);
        }

        // From the table, because a row still in the buffer is the loss this looks for.
        Assert.Equal(rows, await db.Set<RevertRowEntity>().AsNoTracking().CountAsync());

        var batch = await db.Set<RevertBatchEntity>().AsNoTracking().SingleAsync();
        Assert.Equal(rows, batch.OriginalCount);

        var seqs = await db.Set<RevertRowEntity>().AsNoTracking().Select(r => r.Seq).ToListAsync();
        Assert.Equal(rows, seqs.Distinct().Count());
    }

    [Fact]
    public async Task ARunUnderTheFlushSize_HasWrittenNothingYet_AndWritesItAllOnDisposal()
    {
        await using var db = await CoveContextFactory.CreateSqliteContextAsync();

        var journal = new CoveRevertJournal(db);
        await journal.BeginBatchAsync("run", "op", RenamerFileKind.Video, Opened);
        await AppendAsync(journal, "run", CoveRevertJournal.AppendFlushEvery - 1);

        // These rows would be lost if the process ended now.
        Assert.Equal(0, await db.Set<RevertRowEntity>().AsNoTracking().CountAsync());

        await journal.DisposeAsync();

        Assert.Equal(
            CoveRevertJournal.AppendFlushEvery - 1,
            await db.Set<RevertRowEntity>().AsNoTracking().CountAsync());
    }

    [Fact]
    public async Task AReadOnTheWritingInstance_SeesWhatIsStillBuffered()
    {
        await using var db = await CoveContextFactory.CreateSqliteContextAsync();

        await using var journal = new CoveRevertJournal(db);
        await journal.BeginBatchAsync("run", "op", RenamerFileKind.Video, Opened);
        await AppendAsync(journal, "run", rows: 3);

        var target = await journal.ReadUndoTargetAsync();

        Assert.NotNull(target);
        Assert.Equal(3, target!.Value.OriginalCount);
        Assert.Equal(3, target.Value.Remaining);
        Assert.Equal(3, (await journal.ReadBatchPageAsync("run", long.MaxValue, limit: 100)).Count);
    }
}
