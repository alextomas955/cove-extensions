using Microsoft.EntityFrameworkCore;

namespace Renamer.Execution;

// The undo journal. A row exists exactly as long as its file still has to be restored; the counters on the
// batch hold the totals.
//
// All parallel workers of a rename share one instance, because it numbers the rows. A DbContext is not
// thread-safe and Cove turns off EF's check for that, so without the write gate concurrent calls would
// corrupt data without an error.
public sealed class CoveRevertJournal : IAsyncDisposable
{
    /// <summary>The cursor for the first <see cref="ReadNextBatchAsync"/> call of an operation.</summary>
    public const long FirstBatchTicks = long.MaxValue;

    public const string FirstBatchRunId = "~";

    // Only how many rows are read at a time. An undo restores every row.
    public const int DefaultPageSize = 500;

    // How long an undo is possible, and what keeps the tables from growing: every automatic rename opens a
    // batch. A batch goes as a whole, because half of one would make an undo partial.
    public static readonly TimeSpan RetentionWindow = TimeSpan.FromDays(7);

    private readonly DbContext _db;

    // Held for reads too, because they use the same context. Each read first writes the buffered rows.
    private readonly SemaphoreSlim _writes = new(1, 1);

    // Numbered here, because an auto-number column is spelled differently in each database.
    private long _lastSeq;

    // One save per row would make every parallel worker wait for a round trip. The cost: when Cove dies during
    // a run, up to this many renamed files have no journal row and cannot be undone.
    public const int AppendFlushEvery = 500;

    // Not added to the context yet. The executor can share it, and its own save would then write these rows and
    // fail together with them.
    private readonly List<RevertRowEntity> _pending = new(AppendFlushEvery);

    // Counts to add to OriginalCount on the next flush. Added by a statement, which does nothing when the
    // batch has been purged meanwhile.
    private readonly Dictionary<string, int> _pendingCounts = new(StringComparer.Ordinal);

    // Whether this instance has purged. A library rename opens a batch per chunk and needs only one purge.
    private int _purged;

    public CoveRevertJournal(DbContext db) => _db = db;

    /// <remarks>
    /// <paramref name="nowUtc"/> starts the retention window. A library rename opens several batches with
    /// one <paramref name="operationId"/>, so an undo works on the operation and not on a batch.
    /// </remarks>
    public async Task BeginBatchAsync(
        string runId, string operationId, RenamerFileKind kind, DateTime nowUtc,
        CancellationToken ct = default)
    {
        // Before the gate, because the purge takes it.
        if (Interlocked.Exchange(ref _purged, 1) == 0)
        {
            await PurgeExpiredAsync(nowUtc, ct);
        }

        await _writes.WaitAsync(ct);
        try
        {
            await FlushAsync(ct);

            Interlocked.Exchange(ref _lastSeq, 0);

            var batch = new RevertBatchEntity
            {
                RunId = runId,
                OpenedAtUtcTicks = nowUtc.Ticks,
                Kind = kind.ToString(),
                OperationId = operationId,
            };
            _db.Set<RevertBatchEntity>().Add(batch);

            await _db.SaveChangesAsync(ct);
            _db.Entry(batch).State = EntityState.Detached;
        }
        finally
        {
            _writes.Release();
        }
    }

    /// <summary>Adds a file to its batch. The <see cref="RevertRow.Seq"/> passed in is ignored.</summary>
    public async Task AppendAsync(RevertRow row, CancellationToken ct = default)
    {
        await _writes.WaitAsync(ct);
        try
        {
            var entity = new RevertRowEntity
            {
                RunId = row.RunId,
                Seq = Interlocked.Increment(ref _lastSeq),
                EntityId = row.EntityId,
                FileId = row.FileId,
                OldPath = row.OldPath,
                SidecarsJson = row.SidecarsJson,
            };
            _pending.Add(entity);
            _pendingCounts[row.RunId] = _pendingCounts.GetValueOrDefault(row.RunId) + 1;

            if (_pending.Count >= AppendFlushEvery)
            {
                await FlushAsync(ct);
            }
        }
        finally
        {
            _writes.Release();
        }
    }

    /// <summary>
    /// The operation an undo acts on: the newest one with rows left, else the newest one. Null when there
    /// is none.
    /// </summary>
    /// <remarks>
    /// The settings page describes the same value, so the text and the button cannot name different
    /// operations. An operation with no rows left is still returned so that the page can describe it.
    /// </remarks>
    public async Task<RevertOperationSummary?> ReadUndoTargetAsync(CancellationToken ct = default)
    {
        await _writes.WaitAsync(ct);
        try
        {
            await FlushAsync(ct);

            var rows = _db.Set<RevertRowEntity>();

            var operation = await _db.Set<RevertBatchEntity>().AsNoTracking()
                .Select(b => new
                {
                    OperationId = b.OperationId == "" ? b.RunId : b.OperationId,
                    b.OpenedAtUtcTicks,
                    b.OriginalCount,
                    b.RestoredCount,
                    b.UnrestorableCount,
                    HasRows = rows.Any(r => r.RunId == b.RunId) ? 1 : 0,
                })
                .GroupBy(b => b.OperationId)
                .Select(g => new
                {
                    OperationId = g.Key,
                    // The earliest batch is when the user clicked. The latest one decides which operation is newest.
                    OpenedAtUtcTicks = g.Min(b => b.OpenedAtUtcTicks),
                    NewestAtUtcTicks = g.Max(b => b.OpenedAtUtcTicks),
                    OriginalCount = g.Sum(b => b.OriginalCount),
                    RestoredCount = g.Sum(b => b.RestoredCount),
                    UnrestorableCount = g.Sum(b => b.UnrestorableCount),
                    HasRows = g.Max(b => b.HasRows),
                })
                .OrderByDescending(g => g.HasRows)
                .ThenByDescending(g => g.NewestAtUtcTicks)
                // So that a tie always gives the same operation.
                .ThenByDescending(g => g.OperationId)
                .FirstOrDefaultAsync(ct);

            return operation is null
                ? null
                : new RevertOperationSummary(
                    operation.OperationId,
                    operation.OpenedAtUtcTicks,
                    operation.OriginalCount,
                    operation.RestoredCount,
                    operation.UnrestorableCount);
        }
        finally
        {
            _writes.Release();
        }
    }

    /// <summary>The next older batch of the operation that still has rows, or null.</summary>
    /// <remarks>
    /// Reads below a cursor, because a row that could not be restored stays: without the cursor its batch
    /// would be returned forever. Newest first, for the reason <see cref="ReadBatchPageAsync"/> gives.
    /// </remarks>
    public async Task<RevertBatchSummary?> ReadNextBatchAsync(
        string operationId, long beforeOpenedAtTicks, string beforeRunId, CancellationToken ct = default)
    {
        await _writes.WaitAsync(ct);
        try
        {
            await FlushAsync(ct);

            var rows = _db.Set<RevertRowEntity>();

            var batch = await _db.Set<RevertBatchEntity>().AsNoTracking()
                .Where(b => (b.OperationId == "" ? b.RunId : b.OperationId) == operationId)
                .Where(b => b.OpenedAtUtcTicks < beforeOpenedAtTicks
                    || (b.OpenedAtUtcTicks == beforeOpenedAtTicks
                        && b.RunId.CompareTo(beforeRunId) < 0))
                .Where(b => rows.Any(r => r.RunId == b.RunId))
                .OrderByDescending(b => b.OpenedAtUtcTicks)
                .ThenByDescending(b => b.RunId)
                .FirstOrDefaultAsync(ct);

            return batch is null ? null : Summarize(batch);
        }
        finally
        {
            _writes.Release();
        }
    }

    /// <summary>The kinds the operation renamed, so that the undo can check permission for all of them.</summary>
    public async Task<IReadOnlyList<RenamerFileKind>> ReadOperationKindsAsync(
        string operationId, CancellationToken ct = default)
    {
        await _writes.WaitAsync(ct);
        try
        {
            await FlushAsync(ct);

            var stored = await _db.Set<RevertBatchEntity>().AsNoTracking()
                .Where(b => (b.OperationId == "" ? b.RunId : b.OperationId) == operationId)
                .Select(b => b.Kind)
                .Distinct()
                .ToListAsync(ct);

            return [.. stored.Select(ParseKind)];
        }
        finally
        {
            _writes.Release();
        }
    }

    /// <summary>The next rows with a sequence below <paramref name="belowSeq"/>, newest first.</summary>
    /// <remarks>
    /// Pass <see cref="long.MaxValue"/> first, then the lowest sequence of the last page. An offset would
    /// skip rows, because restored rows are deleted during the walk. The order matters: one run can rename
    /// A to B and then B to C, and only the reverse order frees each name before the next file needs it.
    /// </remarks>
    public async Task<IReadOnlyList<RevertRow>> ReadBatchPageAsync(
        string runId, long belowSeq, int limit, CancellationToken ct = default)
    {
        await _writes.WaitAsync(ct);
        try
        {
            await FlushAsync(ct);

            var page = await _db.Set<RevertRowEntity>().AsNoTracking()
                .Where(r => r.RunId == runId && r.Seq < belowSeq)
                .OrderByDescending(r => r.Seq)
                .Take(limit)
                .ToListAsync(ct);

            return [.. page.Select(r => new RevertRow(r.RunId, r.Seq, r.EntityId, r.FileId, r.OldPath, r.SidecarsJson))];
        }
        finally
        {
            _writes.Release();
        }
    }

    /// <summary>Removes a row and counts it as restored, or as unrestorable.</summary>
    /// <remarks>
    /// A file that can never be restored loses its row too, or the settings page would offer an undo that
    /// cannot finish. Does nothing when the row is already gone, so an undo can be repeated.
    /// The newer rows of a restored file go with it. An automatic rename during a long job can be older than the
    /// last batch of the job, and its row would later move the file away from where this undo put it.
    /// </remarks>
    public async Task DeleteRowAsync(
        string runId, long seq, bool unrestorable, CancellationToken ct = default)
    {
        await _writes.WaitAsync(ct);
        try
        {
            await FlushAsync(ct);

            var row = await _db.Set<RevertRowEntity>()
                .FirstOrDefaultAsync(r => r.RunId == runId && r.Seq == seq, ct);

            if (row is null)
            {
                return;
            }

            _db.Set<RevertRowEntity>().Remove(row);

            var batch = await FindBatchAsync(runId, ct);
            if (batch is not null)
            {
                if (unrestorable)
                {
                    batch.UnrestorableCount++;
                }
                else
                {
                    batch.RestoredCount++;
                    await RemoveNewerRowsOfFileAsync(row, batch, ct);
                }
            }

            // One save, so that the counters never disagree with the rows.
            await _db.SaveChangesAsync(ct);
        }
        finally
        {
            _writes.Release();
        }
    }

    /// <summary>Drops every batch older than the retention window, with all of its rows.</summary>
    public async Task PurgeExpiredAsync(DateTime nowUtc, CancellationToken ct = default)
    {
        await _writes.WaitAsync(ct);
        try
        {
            await FlushAsync(ct);

            long cutoff = (nowUtc - RetentionWindow).Ticks;

            var expired = _db.Set<RevertBatchEntity>().Where(b => b.OpenedAtUtcTicks < cutoff);

            // A subquery and not a list of ids, because the number of expired batches has no limit.
            await _db.Set<RevertRowEntity>()
                .Where(r => expired.Any(b => b.RunId == r.RunId))
                .ExecuteDeleteAsync(ct);

            await expired.ExecuteDeleteAsync(ct);
        }
        finally
        {
            _writes.Release();
        }
    }

    /// <summary>Writes the rows still buffered. Without this the last files of a run cannot be undone.</summary>
    /// <remarks>
    /// Whoever appends rows disposes the journal before its scope, because Cove cannot save once the scope
    /// is being disposed.
    /// </remarks>
    public async ValueTask DisposeAsync()
    {
        await FlushAsync(CancellationToken.None);
        _writes.Dispose();
    }

    private static RevertBatchSummary Summarize(RevertBatchEntity batch) =>
        new(batch.RunId, ParseKind(batch.Kind), batch.OpenedAtUtcTicks);

    // The caller holds the write gate. Detaches only its own rows: clearing the change tracker would also
    // detach what the executor is about to save.
    private async Task FlushAsync(CancellationToken ct)
    {
        if (_pending.Count == 0 && _pendingCounts.Count == 0)
        {
            return;
        }

        _db.Set<RevertRowEntity>().AddRange(_pending);
        await _db.SaveChangesAsync(ct);

        foreach (var written in _pending)
        {
            _db.Entry(written).State = EntityState.Detached;
        }

        _pending.Clear();

        // After the rows, so that a count never includes a row that is not there yet.
        foreach (var (runId, appended) in _pendingCounts)
        {
            await _db.Set<RevertBatchEntity>()
                .Where(b => b.RunId == runId)
                .ExecuteUpdateAsync(u => u.SetProperty(b => b.OriginalCount, b => b.OriginalCount + appended), ct);
        }

        _pendingCounts.Clear();
    }

    // The caller holds the write gate, and saves.
    private async Task RemoveNewerRowsOfFileAsync(RevertRowEntity restored, RevertBatchEntity batch, CancellationToken ct)
    {
        var newer = await _db.Set<RevertRowEntity>()
            .Where(r => r.FileId == restored.FileId)
            .Join(_db.Set<RevertBatchEntity>(), r => r.RunId, b => b.RunId, (Row, Batch) => new { Row, Batch })
            .Where(n => n.Batch.OpenedAtUtcTicks > batch.OpenedAtUtcTicks
                || (n.Row.RunId == restored.RunId && n.Row.Seq > restored.Seq))
            .ToListAsync(ct);

        foreach (var one in newer)
        {
            _db.Set<RevertRowEntity>().Remove(one.Row);
            one.Batch.RestoredCount++;
        }
    }

    private ValueTask<RevertBatchEntity?> FindBatchAsync(string runId, CancellationToken ct) =>
        _db.Set<RevertBatchEntity>().FindAsync([runId], ct);

    // Throws on an unknown kind. A default kind would let an undo run under the wrong permission. TryParse also
    // accepts a number that names no kind, so the result is checked.
    private static RenamerFileKind ParseKind(string stored) =>
        Enum.TryParse<RenamerFileKind>(stored, out var kind) && Enum.IsDefined(kind)
            ? kind
            : throw new InvalidOperationException(
                $"revert batch names entity kind '{stored}', which this extension does not rename");
}
