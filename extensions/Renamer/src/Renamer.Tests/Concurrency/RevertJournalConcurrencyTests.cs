using Renamer.Execution;
using Renamer.Tests.TestSupport;

namespace Renamer.Tests.Concurrency;

public sealed class RevertJournalConcurrencyTests
{
    private const int N = 200;

    private static readonly DateTime Opened = new(2026, 8, 3, 10, 0, 0, DateTimeKind.Utc);

    [Fact]
    public async Task ParallelAppendsToOneBatch_EachLandAsTheirOwnRow_WithDistinctSequenceNumbers()
    {
        await using var db = await CoveContextFactory.CreateSqliteContextAsync();

        await using var journal = new CoveRevertJournal(db);
        await journal.BeginBatchAsync("R-parallel", "R-parallel", RenamerFileKind.Video, Opened);

        // The yield makes the appends overlap.
        await Task.WhenAll(Enumerable.Range(0, N).Select(async i =>
        {
            await Task.Yield();
            await journal.AppendAsync(
                new RevertRow("R-parallel", Seq: 0, EntityId: 1000 + i, FileId: 5000 + i, $"media/old-{i}.mkv", ""));
        }));

        var batch = await JournalPageReader.ReadWholeUndoTargetAsync(journal);
        Assert.NotNull(batch);
        Assert.Equal("R-parallel", batch.RunId);

        // A lost append shows as a short count, and a collision as a repeated number.
        Assert.Equal(N, batch.Rows.Count);
        Assert.Equal(N, batch.Rows.Select(r => r.Seq).Distinct().Count());
        Assert.Equal(N, batch.Rows.Select(r => r.FileId).Distinct().Count());

        var byFileId = batch.Rows.ToDictionary(r => r.FileId);
        for (int i = 0; i < N; i++)
        {
            Assert.True(byFileId.TryGetValue(5000 + i, out var row), $"missing fileId {5000 + i}");
            Assert.Equal(1000 + i, row.EntityId);
            Assert.Equal($"media/old-{i}.mkv", row.OldPath);
        }

        var summary = await journal.ReadUndoTargetAsync();
        Assert.NotNull(summary);
        Assert.Equal(N, summary.Value.OriginalCount);
    }

    [Fact]
    public async Task ConcurrentAppendsAndReads_NeverThrow_AndTheReadsSeeAConsistentBatch()
    {
        await using var db = await CoveContextFactory.CreateSqliteContextAsync();

        await using var journal = new CoveRevertJournal(db);
        await journal.BeginBatchAsync("R-mixed", "R-mixed", RenamerFileKind.Video, Opened);

        var appends = Enumerable.Range(0, N).Select(async i =>
        {
            await Task.Yield();
            await journal.AppendAsync(
                new RevertRow("R-mixed", Seq: 0, EntityId: 2000 + i, FileId: 6000 + i, $"media/m-{i}.mkv", ""));
        });

        var reads = Enumerable.Range(0, 40).Select(async _ =>
        {
            await Task.Yield();
            var seen = await journal.ReadUndoTargetAsync();
            Assert.NotNull(seen);

            Assert.InRange(seen.Value.OriginalCount, 0, N);
            Assert.Equal(seen.Value.OriginalCount, seen.Value.Remaining);
        });

        await Task.WhenAll(appends.Concat(reads));

        var batch = await JournalPageReader.ReadWholeUndoTargetAsync(journal);
        Assert.NotNull(batch);
        Assert.Equal(N, batch.Rows.Count);
        Assert.Equal(N, batch.Rows.Select(r => r.Seq).Distinct().Count());
    }
}
