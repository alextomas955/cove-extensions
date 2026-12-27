using Microsoft.EntityFrameworkCore;

namespace Renamer.Execution;

// The revert journal over Cove's own database: the one class that reads and writes the
// extension-owned journal tables. It speaks in the records of RevertRecords.cs, never an EF type.
//
// A row exists exactly while its file still needs restoring, so there is no per-row status to
// disagree with the row's own presence. The per-batch counters carry the totals the panel reports.
//
// The dependency is the base DbContext because Cove.Data, where CoveContext lives, is not referenced
// by this project. The host registers its context resolvable as DbContext, and the journal's entity
// types reach it through db.Set<T>().
//
// One instance wraps one scope's context and is shared by every parallel worker of a rename batch,
// because the sequence number that half-identifies a row is minted per instance. A DbContext is not
// thread-safe and Cove disables EF's thread-safety checks, so concurrent writes through one context
// corrupt silently instead of throwing. The write gate serializes them.
public sealed class CoveRevertJournal : IAsyncDisposable
{
    /// <summary>The batch cursor an operation's first <see cref="ReadNextBatchAsync"/> call passes.</summary>
    /// <remarks>
    /// No real batch's timestamp reaches <see cref="long.MaxValue"/>, so the first call admits every
    /// batch the operation has.
    /// </remarks>
    public const long FirstBatchTicks = long.MaxValue;

    public const string FirstBatchRunId = "~";

    // A read granularity, not a ceiling on what an undo restores: the run pages until a page comes back
    // empty, so the whole batch comes back however many pages that takes.
    public const int DefaultPageSize = 500;

    // The age past which a batch, and every row it still holds, is dropped.
    //
    // It is what bounds how much the table accumulates: the auto-renamer opens a batch per metadata
    // edit, so the table grows with how much the library is edited. A batch is wholly inside the window
    // or wholly gone, never partly; a sweep that left half a batch would make a later undo quietly
    // partial.
    public static readonly TimeSpan RetentionWindow = TimeSpan.FromDays(7);

    private readonly DbContext _db;

    // The single-writer gate over this instance's context. Held across the whole mutation, so a
    // concurrent worker never observes or saves a half-built change set. Reads are gated too, because
    // they materialize through the same context, and each one opens with a FlushAsync so buffered
    // appends reach the database before anything reads or deletes over them.
    private readonly SemaphoreSlim _writes = new(1, 1);

    // Minted here because an auto-numbering column would be provider-specific, and the shipped schema
    // has to run unchanged on every provider this extension is tested against.
    private long _lastSeq;

    // How many appended rows are held before they are written. A save per row costs a round-trip per
    // renamed file, which every parallel worker queues behind. What the buffer costs is the crash
    // window: a host that dies mid-run leaves up to this many already-renamed files with no journal
    // row, so undo cannot put those back. They are renamed correctly and recorded correctly in Cove's
    // own tables; only their reversal is lost.
    public const int AppendFlushEvery = 500;

    // The appended rows this instance has not written yet, in append order. Bounded by
    // AppendFlushEvery, so it does not grow with the run. Held as values rather than added to the
    // context, because a context can be shared with the code that is renaming: entities parked in its
    // change tracker would be written by that code's own SaveChangesAsync, and would be rolled into
    // its failures.
    private readonly List<RevertRowEntity> _pending = new(AppendFlushEvery);

    // How many buffered rows each batch is owed on its OriginalCount. Applied as a statement at the
    // flush rather than by mutating a tracked batch, so the journal holds nothing tracked between
    // flushes and a batch a purge removed under it updates nothing instead of throwing.
    private readonly Dictionary<string, int> _pendingCounts = new(StringComparer.Ordinal);

    // Whether this instance has already swept retention. One instance serves a whole rename run, and a
    // run opens a batch per chunk and per kind, so without the latch a whole-library rename sweeps the
    // table once per chunk. The sweep is over every batch and not over this run's, so the second call
    // and every one after it re-read the same rows to delete nothing.
    private int _purged;

    public CoveRevertJournal(DbContext db) => _db = db;

    /// <summary>
    /// Opens a batch, recording its run id, the operation it belongs to, its entity kind and the
    /// moment it opened, with all three counters at zero.
    /// </summary>
    /// <remarks>
    /// <paramref name="nowUtc"/> is the caller's clock, read back much later to decide whether the
    /// batch is still within its retention window. The original count accrues one per
    /// <see cref="AppendAsync"/>, so a batch that stops early records what it journalled. A
    /// whole-library rename opens one batch per kind, which is why an undo acts on the operation.
    /// </remarks>
    public async Task BeginBatchAsync(
        string runId, string operationId, RenamerFileKind kind, DateTime nowUtc,
        CancellationToken ct = default)
    {
        // Retention runs here and nowhere else. Opening a batch is the only place a batch is created, so
        // it is the only place the window can be crossed by new work, and no timer or background service
        // is needed. Outside the gate because the purge takes it. The undo endpoint sweeps through
        // PurgeExpiredAsync directly, which the latch does not cover: it has to refuse a batch that
        // expired since the last rename.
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

    /// <summary>Appends one restorable file to <paramref name="row"/>'s batch and counts it on that batch.</summary>
    /// <remarks>
    /// The sequence number is assigned here; <see cref="RevertRow.Seq"/> on the argument is ignored.
    /// </remarks>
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
    /// The operation an undo would act on: the newest operation that still has rows to restore, or,
    /// when none has any, the newest operation there is. Null when no batch is left, which is also the
    /// state once retention has swept them all.
    /// </summary>
    /// <remarks>
    /// Both the undo endpoint and the panel's summary endpoint call this, so the sentence the panel
    /// renders and the work the button does come from one value. The fallback to a spent operation
    /// is what lets the panel still describe it, and a further undo over it is a clean no-op.
    /// </remarks>
    public async Task<RevertOperationSummary?> ReadUndoTargetAsync(CancellationToken ct = default)
    {
        await _writes.WaitAsync(ct);
        try
        {
            await FlushAsync(ct);

            var rows = _db.Set<RevertRowEntity>();

            // Having a row left is the first sort key, so an operation that can still be replayed
            // outranks a newer one that is settled. Ties fall back to the newest operation, which keeps
            // a fully-settled rename describable.
            var operation = await _db.Set<RevertBatchEntity>().AsNoTracking()
                .Select(b => new
                {
                    OperationId = b.OperationId == "" ? b.RunId : b.OperationId,
                    b.OpenedAtUtcTicks,
                    b.OriginalCount,
                    b.RestoredCount,
                    b.UnrestorableCount,
                    // Projected per batch and maxed below: the question is whether any of this
                    // operation's batches has a row left.
                    HasRows = rows.Any(r => r.RunId == b.RunId) ? 1 : 0,
                })
                .GroupBy(b => b.OperationId)
                .Select(g => new
                {
                    OperationId = g.Key,
                    // The minimum is when the user clicked, which the panel states; the maximum decides
                    // which operation is the most recent one.
                    OpenedAtUtcTicks = g.Min(b => b.OpenedAtUtcTicks),
                    NewestAtUtcTicks = g.Max(b => b.OpenedAtUtcTicks),
                    OriginalCount = g.Sum(b => b.OriginalCount),
                    RestoredCount = g.Sum(b => b.RestoredCount),
                    UnrestorableCount = g.Sum(b => b.UnrestorableCount),
                    HasRows = g.Max(b => b.HasRows),
                })
                .OrderByDescending(g => g.HasRows)
                .ThenByDescending(g => g.NewestAtUtcTicks)
                // Ties broken by operation id so the newest operation is one deterministic operation and
                // not whichever row the provider returned first.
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

    /// <summary>
    /// The next batch of <paramref name="operationId"/> that still holds rows, strictly older than
    /// the (<paramref name="beforeOpenedAtTicks"/>, <paramref name="beforeRunId"/>) cursor. Null when
    /// the operation has no such batch left.
    /// </summary>
    /// <remarks>
    /// A keyset cursor, not a set of batches already seen: a row that failed for a reason the world
    /// can clear stays in the journal, so without a cursor the loop would offer its batch forever.
    /// Newest-first for the reason <see cref="ReadBatchPageAsync"/> gives. The first call passes
    /// <see cref="FirstBatchTicks"/> and <see cref="FirstBatchRunId"/>.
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
                // The keyset is strictly below the cursor on (opened, run id), so the caller's loop
                // advances even when a batch it just tried still holds every row it started with.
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

    /// <summary>The distinct entity kinds <paramref name="operationId"/>'s batches name, at most four.</summary>
    /// <remarks>
    /// Lets the undo endpoint re-gate on every kind the operation touched before it restores any.
    /// Bounded by the renamable kinds, so this is the one journal read with no page.
    /// </remarks>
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

    /// <summary>
    /// At most <paramref name="limit"/> of <paramref name="runId"/>'s rows whose sequence is strictly
    /// below <paramref name="belowSeq"/>, newest-first. Empty when the batch has no such row left.
    /// </summary>
    /// <remarks>
    /// No read returns a whole batch, so an undo holds one page at a time: pass
    /// <see cref="long.MaxValue"/> first, then the lowest sequence the previous page returned. The
    /// cursor is a keyset because rows are deleted as they restore, and an offset over a shrinking
    /// table silently skips work. Newest-first is a correctness requirement that must hold across a
    /// page boundary: one run can rename A to B and then B to C, and reversing in reverse-append
    /// order is what frees each slot before the next row needs it.
    /// </remarks>
    public async Task<IReadOnlyList<RevertRow>> ReadBatchPageAsync(
        string runId, long belowSeq, int limit, CancellationToken ct = default)
    {
        await _writes.WaitAsync(ct);
        try
        {
            await FlushAsync(ct);

            // The Take keeps this materialization bounded by the page and not by the library.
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

    /// <summary>
    /// Retires one row: removes it, and counts it on its batch as restored, or as unrestorable when
    /// <paramref name="unrestorable"/> is set.
    /// </summary>
    /// <remarks>
    /// The row goes away either way: a file that can never be restored must stop being offered as
    /// pending work, or its batch never reaches spent and the panel keeps promising an undo that
    /// cannot complete. The flag only chooses which counter moves. Retiring a row that is already
    /// gone does nothing, so a retried undo is safe.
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
                }
            }

            // The removal and the counter move commit together, so the aggregate can never describe a
            // batch that still holds the row it just counted as settled.
            await _db.SaveChangesAsync(ct);
        }
        finally
        {
            _writes.Release();
        }
    }

    /// <summary>Drops every batch whose retention window closed before <paramref name="nowUtc"/>, rows and all.</summary>
    /// <remarks>
    /// A batch expires whole. Half a batch surviving would leave a later undo silently partial, with
    /// nothing to say so.
    /// </remarks>
    public async Task PurgeExpiredAsync(DateTime nowUtc, CancellationToken ct = default)
    {
        await _writes.WaitAsync(ct);
        try
        {
            await FlushAsync(ct);

            long cutoff = (nowUtc - RetentionWindow).Ticks;

            // Keyed on the batch's own open timestamp and never on a row. There is no per-row age to
            // disagree with the batch's, so no sweep can leave half a batch behind and turn a later undo
            // silently partial.
            var expired = _db.Set<RevertBatchEntity>().Where(b => b.OpenedAtUtcTicks < cutoff);

            // The run ids are not materialized into an in list. The auto-renamer opens a batch per
            // metadata edit, so the number of expired batches is unbounded input, and a parameter per
            // batch or a delete per row would make the purge grow with the library.
            await _db.Set<RevertRowEntity>()
                .Where(r => expired.Any(b => b.RunId == r.RunId))
                .ExecuteDeleteAsync(ct);

            // Rows first, while their batch row is still there to correlate against.
            await expired.ExecuteDeleteAsync(ct);
        }
        finally
        {
            _writes.Release();
        }
    }

    /// <summary>Writes whatever is still buffered, then disposes the write gate.</summary>
    /// <remarks>
    /// A buffered row that never reaches the database is an undo the user was told they have. Whoever
    /// appends rows disposes the journal before its scope: a save fails once the scope is being
    /// disposed. The context belongs to the scope and is not disposed here.
    /// </remarks>
    public async ValueTask DisposeAsync()
    {
        await FlushAsync(CancellationToken.None);
        _writes.Dispose();
    }

    private static RevertBatchSummary Summarize(RevertBatchEntity batch) =>
        new(batch.RunId, ParseKind(batch.Kind), batch.OpenedAtUtcTicks);

    // Writes the buffered rows and detaches them. The caller holds the write gate.
    //
    // Detaching rather than clearing the change tracker: one context can be shared with the executor
    // that is renaming, and clearing it would detach the rows that executor is mid-save on.
    private async Task FlushAsync(CancellationToken ct)
    {
        if (_pending.Count == 0 && _pendingCounts.Count == 0)
        {
            return;
        }

        _db.Set<RevertRowEntity>().AddRange(_pending);
        await _db.SaveChangesAsync(ct);

        // One context lives for the whole run, so tracked saved rows would make the change tracker grow
        // with the run. Detaching keeps this instance's memory flat.
        foreach (var written in _pending)
        {
            _db.Entry(written).State = EntityState.Detached;
        }

        _pending.Clear();

        // After the rows, so a tally never counts a row that is not there yet. A batch that expired
        // under this instance matches nothing and updates nothing.
        foreach (var (runId, appended) in _pendingCounts)
        {
            await _db.Set<RevertBatchEntity>()
                .Where(b => b.RunId == runId)
                .ExecuteUpdateAsync(u => u.SetProperty(b => b.OriginalCount, b => b.OriginalCount + appended), ct);
        }

        _pendingCounts.Clear();
    }

    // Keyed lookup, not a predicate query: the run id is the batch's primary key, so a keyed read
    // answers from the change tracker when the batch is already tracked.
    private ValueTask<RevertBatchEntity?> FindBatchAsync(string runId, CancellationToken ct) =>
        _db.Set<RevertBatchEntity>().FindAsync([runId], ct);

    // This column is written from a renamable kind by this extension alone, so a value that is not one
    // is corrupt state and not input to tolerate. Undo re-gates on the kind the batch names, so a
    // tolerant read that fell back to a default kind would undo a row under the wrong permission.
    // TryParse also accepts a number that names no kind, which is why the result is checked.
    private static RenamerFileKind ParseKind(string stored) =>
        Enum.TryParse<RenamerFileKind>(stored, out var kind) && Enum.IsDefined(kind)
            ? kind
            : throw new InvalidOperationException(
                $"revert batch names entity kind '{stored}', which this extension does not rename");
}
