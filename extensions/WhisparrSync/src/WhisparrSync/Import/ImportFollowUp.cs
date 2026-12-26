using WhisparrSync.Renaming;

namespace WhisparrSync.Import;

// What the ingest leaves to do once a file is in the library, away from the delivery, because
// Whisparr waits for the answer to a delivery.
internal sealed record ImportFollowUp(
    FollowUpScanCoalescer Scan, ArrivedScenes Arrived, RenamerFollowUp Renamer)
{
    private readonly Lock _gate = new();
    private readonly HashSet<int> _renaming = [];

    // The scan reads a file's name when it starts, so the file is noted for it once Renamer is done.
    public async Task RenameThenScanAsync(int videoId, int fileId)
    {
        lock (_gate)
        {
            _renaming.Add(fileId);
        }

        try
        {
            await Renamer.RaiseUpdatedAsync(videoId).ConfigureAwait(false);
        }
        finally
        {
            lock (_gate)
            {
                _renaming.Remove(fileId);
            }

            Scan.Note(fileId);
        }
    }

    // A pass can read the record of a file Renamer still works on, because a rename to another drive
    // copies the file. That file is noted when the rename ends.
    public void NoteUnlessRenaming(int fileId)
    {
        lock (_gate)
        {
            if (_renaming.Contains(fileId))
            {
                return;
            }
        }

        Scan.Note(fileId);
    }
}

// The scenes whose file the library has just taken, until their performers are listed in Whisparr.
// Held in memory only, and emptied after every page of a backstop walk, so it does not grow with the
// history the walk reads. A scene a delivery noted is noted again by the next backstop pass, so a
// batch that a restart or an unanswered request lost is tried again.
internal sealed class ArrivedScenes(Func<IReadOnlyCollection<string>, CancellationToken, Task> listPerformers)
{
    private readonly Lock _gate = new();
    private readonly HashSet<string> _pending = new(StringComparer.OrdinalIgnoreCase);

    public void Note(string remoteId)
    {
        lock (_gate)
        {
            _pending.Add(remoteId);
        }
    }

    public async Task ListPerformersAsync(CancellationToken ct)
    {
        string[] batch;
        lock (_gate)
        {
            batch = [.. _pending];
            _pending.Clear();
        }

        if (batch.Length > 0)
        {
            await listPerformers(batch, ct).ConfigureAwait(false);
        }
    }
}
