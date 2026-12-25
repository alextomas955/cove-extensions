using Microsoft.Extensions.Logging;

namespace WhisparrSync.Import;

// Imports are collected into batches because the host's job enqueue deduplicates nothing and
// defaults to exclusive, so one scan per imported file turns a burst of grabs into that many
// serialised library scans.
// The pending batch is held in memory only. A per-file collection must never be persisted to
// extension storage.
// A file is taken by exactly one batch: the take and the note run under one lock, so a file noted
// while a batch starts belongs to the next batch.
// Files are held by row and not by path, because a file can be renamed while its batch waits.
internal sealed class FollowUpScanCoalescer(TimeProvider clock, ILogger<FollowUpScanCoalescer> log)
{
    public static readonly TimeSpan QuietPeriod = TimeSpan.FromSeconds(5);

    // The most files one scan covers. A burst arriving faster than the quiet period restarts that
    // period on every import, so without this ceiling the batch would grow with the burst and start
    // nothing.
    public const int PendingCeiling = 100;

    private readonly Lock _gate = new();
    private readonly HashSet<int> _pending = [];
    private DateTimeOffset _notedAt;

    // Read before opening a scope, so a worker with nothing to cover resolves no host service.
    public bool ScanIsDue
    {
        get
        {
            lock (_gate)
            {
                return _pending.Count > 0 && HasFallenQuiet();
            }
        }
    }

    // Starts nothing, also at the ceiling. For a caller that knows of a rename that may be going on.
    public void Note(int fileId)
    {
        lock (_gate)
        {
            NoteUnderTheLock(fileId);
        }
    }

    // Starts the batch here only at the ceiling. Every other batch is started by a flush.
    public async Task NoteImportedAsync(int fileId, ICoveLibraryPort library, CancellationToken ct)
    {
        int[] full;
        lock (_gate)
        {
            NoteUnderTheLock(fileId);
            if (_pending.Count < PendingCeiling)
            {
                return;
            }

            full = TakeUnderTheLock();
        }

        await StartAsync(full, library, ct).ConfigureAwait(false);
    }

    // Starts the scans over everything pending, whatever the quiet period says: a pass boundary is a
    // batch boundary.
    public Task FlushAsync(ICoveLibraryPort library, CancellationToken ct)
        => StartAsync(Take(), library, ct);

    public async Task FlushIfQuietAsync(ICoveLibraryPort library, CancellationToken ct)
    {
        int[] batch;
        lock (_gate)
        {
            batch = HasFallenQuiet() ? TakeUnderTheLock() : [];
        }

        await StartAsync(batch, library, ct).ConfigureAwait(false);
    }

    // Drops the pending batch during shutdown rather than starting a scan against a stopping host.
    // The files are on disk and Cove's own library scan finds them, so the drop is recoverable.
    public void Drop()
    {
        var dropped = Take();
        if (dropped.Length > 0)
        {
            WhisparrSyncLog.FollowUpBatchDropped(log, dropped.Length);
        }
    }

    private bool HasFallenQuiet() => clock.GetUtcNow() - _notedAt >= QuietPeriod;

    private int[] Take()
    {
        lock (_gate)
        {
            return TakeUnderTheLock();
        }
    }

    private void NoteUnderTheLock(int fileId)
    {
        _pending.Add(fileId);
        _notedAt = clock.GetUtcNow();
    }

    private int[] TakeUnderTheLock()
    {
        if (_pending.Count == 0)
        {
            return [];
        }

        var batch = _pending.ToArray();
        _pending.Clear();
        return batch;
    }

    private async Task StartAsync(int[] batch, ICoveLibraryPort library, CancellationToken ct)
    {
        ArgumentNullException.ThrowIfNull(library);

        foreach (var files in batch.Chunk(PendingCeiling))
        {
            if (!await library.StartFollowUpScanAsync(files, ct).ConfigureAwait(false))
            {
                WhisparrSyncLog.FollowUpScanUnavailable(log, files.Length);
            }
        }
    }
}
