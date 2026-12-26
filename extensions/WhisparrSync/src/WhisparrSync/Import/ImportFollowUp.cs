using WhisparrSync.Linking;
using WhisparrSync.Renaming;

namespace WhisparrSync.Import;

// What the ingest leaves to do once a file is in the library, away from the delivery, because
// Whisparr waits for the answer to a delivery.
internal sealed record ImportFollowUp(
    FollowUpScanCoalescer Scan, ArrivedScenes Arrived, RenamerFollowUp Renamer, RenamerPresence RenamerPresence)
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
