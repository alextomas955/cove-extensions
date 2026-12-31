using WhisparrSync.ChangedIds;
using WhisparrSync.Deleting;
using WhisparrSync.Linking;
using WhisparrSync.Renaming;
using WhisparrSync.Research;

namespace WhisparrSync.Import;

// A file that is now in the library. DetailsSaved is set by the one delivery that gave the video its details.
// FollowedBefore is set where an earlier pass took the same record and the library has held the file since.
// RenameCanBeLost is set for a file that an earlier run of Cove left. It is false for a movie, which Renamer
// is not told of: Whisparr finds the file of a movie by its name alone.
internal sealed record TakenFile(
    int VideoId,
    int FileId,
    bool DetailsSaved,
    bool FollowedBefore = false,
    bool RenameCanBeLost = false);

// Runs after the delivery is answered, because Whisparr waits for the answer.
internal sealed class ImportFollowUp(
    FollowUpScanCoalescer scan,
    ArrivedScenes arrived,
    RenamerPresence renamer,
    DeletedFilesQueue noted,
    ChangedIdsQueue changed,
    FilesToResearch toResearch)
{
    private readonly Lock _gate = new();
    private readonly HashSet<int> _renaming = [];

    // The row to go on after. Null once every file that an earlier run of Cove left is taken up. Only
    // the worker reads and sets it.
    private int? _resumeAfter = 0;

    // Renamer acts on an update, and Cove raises only a creation for a new video, before it has the
    // details Renamer names it from. So the update is raised here, by the delivery that saved the details.
    // The rename is not waited for, because it can copy the file to another drive. Whisparr is told of the
    // new place by the event of the rename itself.
    //
    // Cove itself raises an update for a new file of a video it already has. Nothing says when that
    // rename ends, so while Renamer is active no scan starts before the quiet period.
    //
    // A file followed before is covered, except for what waited on the details of its video.
    //
    // All that waits from here on is held in memory. The file is stored first, so that a restart does
    // not lose it.
    public async Task StartAsync(TakenFile file, CoveLibraryPort library, CancellationToken ct)
    {
        var renamerIsActive = renamer.IsActive();
        if (file.FollowedBefore && !(file.DetailsSaved && renamerIsActive))
        {
            return;
        }

        await toResearch.NoteAsync(file.FileId, ct).ConfigureAwait(false);

        // Renamer can be done with a new file of a video that Cove had. The event of that rename came before
        // the file was noted as one that Whisparr has, so it is looked at again.
        await noted.VideoSavedAsync(file.VideoId, ct).ConfigureAwait(false);
        await changed.VideoSavedAsync(file.VideoId, ct).ConfigureAwait(false);
        if (!renamerIsActive)
        {
            await scan.NoteImportedAsync(file.FileId, library, ct).ConfigureAwait(false);
        }
        else if (file.DetailsSaved
            || (file.RenameCanBeLost && !await library.HasNoDetailsAsync(file.VideoId, ct).ConfigureAwait(false)))
        {
            _ = RenameThenScanAsync(file.VideoId, file.FileId);
        }
        else
        {
            NoteUnlessRenaming(file.FileId);
        }
    }

    // Takes up the files that an earlier run of Cove left, one batch at each call. A file of this run is
    // among them where it came before, and what waits for it already takes it once.
    public async Task ResumeAsync(CoveLibraryPort library, CancellationToken ct)
    {
        if (_resumeAfter is not { } after)
        {
            return;
        }

        await toResearch.ForgetGoneAsync(ct).ConfigureAwait(false);
        var left = await toResearch.NextAsync(after, FollowUpScanCoalescer.PendingCeiling, ct).ConfigureAwait(false);
        foreach (var file in left)
        {
            await StartAsync(
                    new TakenFile(
                        file.VideoId,
                        file.FileId,
                        DetailsSaved: false,
                        RenameCanBeLost: !file.IsMovie),
                    library,
                    ct)
                .ConfigureAwait(false);
        }

        _resumeAfter = left.Count == FollowUpScanCoalescer.PendingCeiling ? left[^1].FileId : null;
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
