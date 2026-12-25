using WhisparrSync.Setup;

namespace WhisparrSync.Renaming;

// One download in the library that Whisparr records under the library's own file name. The file is the
// row the follow-up scan covers once the scene is linked. TellRenamer is set where no update of the
// video was raised that Renamer could act on.
internal sealed record DownloadToLink(int VideoId, string RemoteId, int FileId, bool TellRenamer);

// What an import leaves to do where Renamer is active. Renamer renames the library's own file. A
// download outside the tree is recorded in Whisparr under that file's name, so a rename makes Whisparr
// lose the file and download it again. Linking the scene first makes Whisparr record the name in the
// tree, which no rename changes.
//
// Held in memory only. A download a restart loses keeps the library's name in Whisparr until its scene
// is linked.
internal sealed class RenamerFollowUp(
    RenamerPresence renamer,
    Action<IReadOnlyList<DownloadToLink>> startLinking,
    Func<int, Task> raiseUpdated)
{
    // What one job links, and the most that waits for a wake.
    internal const int BatchCeiling = 100;

    private readonly Lock _gate = new();
    private readonly List<DownloadToLink> _pending = [];

    // An unread answer counts as absent, so nothing changes for a reader who may not have Renamer.
    public bool IsActive => renamer.IsActive() is true;

    // Raises Cove's own event for a saved video, which Renamer's automatic rename listens to. Completes
    // once that rename has.
    public Task RaiseUpdatedAsync(int videoId) => raiseUpdated(videoId);

    public void NoteToLink(DownloadToLink download)
    {
        lock (_gate)
        {
            _pending.Add(download);
            if (_pending.Count < BatchCeiling)
            {
                return;
            }
        }

        StartLinking();
    }

    public void StartLinking()
    {
        DownloadToLink[] batch;
        lock (_gate)
        {
            batch = [.. _pending];
            _pending.Clear();
        }

        if (batch.Length > 0)
        {
            startLinking(batch);
        }
    }
}
