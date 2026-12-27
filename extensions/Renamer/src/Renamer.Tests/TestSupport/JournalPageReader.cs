using Renamer.Execution;

namespace Renamer.Tests.TestSupport;

// Reads a whole batch at once. Kept out of the journal, because a production read must not hold a whole
// batch in memory.
public static class JournalPageReader
{
    public const int TestPageSize = 64;

    // Null when the newest operation has no rows left.
    public static async Task<RevertBatch?> ReadWholeUndoTargetAsync(
        CoveRevertJournal journal, int pageSize = TestPageSize, CancellationToken ct = default)
    {
        var target = await journal.ReadUndoTargetAsync(ct);
        if (target is null)
        {
            return null;
        }

        var batch = await journal.ReadNextBatchAsync(
            target.Value.OperationId, CoveRevertJournal.FirstBatchTicks, CoveRevertJournal.FirstBatchRunId, ct);
        if (batch is null)
        {
            return null;
        }

        var rows = await ReadAllRowsAsync(journal, batch.Value.RunId, pageSize, ct);
        return rows.Count == 0 ? null : new RevertBatch(batch.Value.RunId, batch.Value.Kind, rows);
    }

    public static async Task<IReadOnlyList<RevertRow>> ReadAllRowsAsync(
        CoveRevertJournal journal, string runId, int pageSize = TestPageSize, CancellationToken ct = default)
    {
        var all = new List<RevertRow>();
        long cursor = long.MaxValue;

        while (true)
        {
            var page = await journal.ReadBatchPageAsync(runId, cursor, pageSize, ct);
            if (page.Count == 0)
            {
                return all;
            }

            all.AddRange(page);
            cursor = page[^1].Seq;
        }
    }
}
