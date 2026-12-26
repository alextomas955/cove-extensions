using WhisparrSync.Linking;
using WhisparrSync.Renaming;

namespace WhisparrSync.Import;

// A file that is now in the library. RemoteId is the scene its delivery named, and is null where it named
// none. DetailsSaved is set by the one delivery that gave the video its details.
internal sealed record TakenFile(
    int VideoId, int FileId, string? RemoteId, bool InATree, bool MayBeNew, bool DetailsSaved);

// What the ingest leaves to do once a file is in the library, away from the delivery, because
// Whisparr waits for the answer to a delivery.
internal sealed record ImportFollowUp(
    FollowUpScanCoalescer Scan, ArrivedScenes Arrived, RenamerFollowUp Renamer, RenamerPresence RenamerPresence)
{
    private readonly Lock _gate = new();
    private readonly HashSet<int> _renaming = [];

    // Renamer acts on an update, and Cove raises only a creation for a new video, before it has the
    // details Renamer names it from. So the update is raised here, once: by the delivery that saved the
    // details, or by the job that links the scene, where a rename would otherwise make Whisparr lose
    // the file. Both note the file for the scan after the rename. The rename is not waited for, because
    // it can copy the file to another drive and Whisparr waits for the answer to a delivery.
    //
    // Cove itself raises an update for a new file of a video it already has. No answer says when that
    // rename ends, so while Renamer is active no scan starts before the quiet period.
    public async Task StartAsync(TakenFile file, CoveLibraryPort library, CancellationToken ct)
    {
        if (!RenamerPresence.IsActive())
        {
            await Scan.NoteImportedAsync(file.FileId, library, ct).ConfigureAwait(false);
        }
        else if (file is { RemoteId: { } remoteId, InATree: false })
        {
            Renamer.NoteToLink(new DownloadToLink(
                file.VideoId, remoteId, file.FileId, file.MayBeNew || file.DetailsSaved));
        }
        else if (file.DetailsSaved)
        {
            _ = RenameThenScanAsync(file.VideoId, file.FileId);
        }
        else
        {
            NoteUnlessRenaming(file.FileId);
        }
    }

    // The scan reads a file's name when it starts, so the file is noted for it once Renamer is done.
    private async Task RenameThenScanAsync(int videoId, int fileId)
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
    private void NoteUnlessRenaming(int fileId)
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
