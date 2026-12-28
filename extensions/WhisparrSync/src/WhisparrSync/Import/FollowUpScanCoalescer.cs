using Microsoft.Extensions.Logging;
using WhisparrSync.Diagnostics;

namespace WhisparrSync.Import;

// Collects imports into batches, because Cove's job enqueue deduplicates nothing and defaults to
// exclusive, so one scan per file would run one after another. The batch is held in memory only:
// never persist a per-file collection. The take and the note run under one lock, so a file noted
// while a batch starts is in the next one. Files are held by row, because a file can be renamed
// while its batch waits.
internal sealed class FollowUpScanCoalescer(TimeProvider clock, ILogger<FollowUpScanCoalescer> log)
{
    public static readonly TimeSpan QuietPeriod = TimeSpan.FromSeconds(5);

    // The most files one scan covers. Every import restarts the quiet period, so without this a
    // long burst would grow the batch and start nothing.
    public const int PendingCeiling = 100;

    private readonly Lock _gate = new();
    private readonly HashSet<int> _pending = [];
    private DateTimeOffset _notedAt;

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

    // Starts nothing, also at the ceiling. For a caller that knows a rename may be going on.
    public void Note(int fileId)
    {
        lock (_gate)
        {
            NoteUnderTheLock(fileId);
        }
    }

    // Starts the batch only at the ceiling. A flush starts every other one.
    public async Task NoteImportedAsync(int fileId, CoveLibraryPort library, CancellationToken ct)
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

    // Whatever the quiet period says.
    public Task FlushAsync(CoveLibraryPort library, CancellationToken ct)
        => StartAsync(Take(), library, ct);

    public async Task FlushIfQuietAsync(CoveLibraryPort library, CancellationToken ct)
    {
        int[] batch;
        lock (_gate)
        {
            batch = HasFallenQuiet() ? TakeUnderTheLock() : [];
        }

        await StartAsync(batch, library, ct).ConfigureAwait(false);
    }

    // For shutdown. The next read of Whisparr's history notes again only the files whose record no
    // finished read has taken yet.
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

    private static async Task StartAsync(int[] batch, CoveLibraryPort library, CancellationToken ct)
    {
        foreach (var files in batch.Chunk(PendingCeiling))
        {
            await library.StartFollowUpScanAsync(files, ct).ConfigureAwait(false);
        }
    }
}
