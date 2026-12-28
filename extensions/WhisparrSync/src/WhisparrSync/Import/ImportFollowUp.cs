using WhisparrSync.Linking;
using WhisparrSync.Renaming;

namespace WhisparrSync.Import;

// A file that is now in the library. RemoteId is null where its delivery named no scene.
// DetailsSaved is set by the one delivery that gave the video its details. FollowedBefore is set
// where an earlier pass took the same record and the library has held the file since.
internal sealed record TakenFile(
    int VideoId,
    int FileId,
    string? RemoteId,
    bool InATree,
    bool MayBeNew,
    bool DetailsSaved,
    bool FollowedBefore = false);

// Runs after the delivery is answered, because Whisparr waits for the answer.
internal sealed class ImportFollowUp(
    FollowUpScanCoalescer scan, ArrivedScenes arrived, DownloadsToLink downloads, RenamerPresence renamer)
{
    private readonly Lock _gate = new();
    private readonly HashSet<int> _renaming = [];

    // Renamer acts on an update, and Cove raises only a creation for a new video, before it has the
    // details Renamer names it from. So the update is raised here, once: by the delivery that saved
    // the details, or by the job that links the scene, where a rename before the link would make
    // Whisparr lose the file. The rename is not waited for, because it can copy the file to another
    // drive.
    //
    // Cove itself raises an update for a new file of a video it already has. Nothing says when that
    // rename ends, so while Renamer is active no scan starts before the quiet period.
    //
    // A file followed before is covered, except for what waited on the details of its video.
    public async Task StartAsync(TakenFile file, CoveLibraryPort library, CancellationToken ct)
    {
        var renamerIsActive = renamer.IsActive();
        if (file.FollowedBefore && !(file.DetailsSaved && renamerIsActive))
        {
            return;
        }

        if (!renamerIsActive)
        {
            await scan.NoteImportedAsync(file.FileId, library, ct).ConfigureAwait(false);
        }
        else if (file is { RemoteId: { } remoteId, InATree: false })
        {
            downloads.Note(new DownloadToLink(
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

    // With Renamer active the batch waits its quiet period, so the renames those imports caused run
    // before the scan reads where the files are.
    public Task ScanImportedAsync(CoveLibraryPort library, CancellationToken ct)
        => renamer.IsActive() ? scan.FlushIfQuietAsync(library, ct) : scan.FlushAsync(library, ct);

    // The performers of the scene are listed in Whisparr later.
    public void NoteScene(string remoteId) => arrived.Note(remoteId);

    // The scan reads a file's name when it starts, so the file is noted once Renamer is done.
    private async Task RenameThenScanAsync(int videoId, int fileId)
    {
        lock (_gate)
        {
            _renaming.Add(fileId);
        }

        try
        {
            await renamer.RaiseUpdatedAsync(videoId).ConfigureAwait(false);
        }
        finally
        {
            lock (_gate)
            {
                _renaming.Remove(fileId);
            }

            scan.Note(fileId);
        }
    }

    // A pass can read the record of a file Renamer still works on. That file is noted when the
    // rename ends.
    private void NoteUnlessRenaming(int fileId)
    {
        lock (_gate)
        {
            if (_renaming.Contains(fileId))
            {
                return;
            }
        }

        scan.Note(fileId);
    }
}
