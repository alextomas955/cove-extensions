using Cove.Plugins;
using WhisparrSync.Import;

namespace WhisparrSync.Renaming;

// One download in the library that Whisparr records under the library's own file name. The file is the
// row the follow-up scan covers once the scene is linked. TellRenamer is set where no update of the
// video was raised that Renamer could act on. Unanswered counts the jobs that got no answer about it.
internal sealed record DownloadToLink(
    int VideoId, string RemoteId, int FileId, bool TellRenamer, int Unanswered = 0);

// What an import leaves to do where Renamer is active. Renamer renames the library's own file. A
// download outside the tree is recorded in Whisparr under that file's name, so a rename makes Whisparr
// lose the file and download it again. Linking the scene first makes Whisparr record the name in the
// tree, which no rename changes.
//
// A download stays here until a job that has started takes it, because Cove drops a job cancelled
// before it started without running any of it.
//
// Held in memory only. A download a restart loses keeps the library's name in Whisparr until its scene
// is linked.
internal sealed class RenamerFollowUp(
    RenamerPresence renamer,
    FollowUpScanCoalescer scan,
    ExtensionManager extensions)
{
    // The most downloads one job links.
    internal const int BatchCeiling = 100;

    // The jobs one download is given to while Whisparr answers none of them. Without a last one, a
    // scene Whisparr always fails on would start a job for ever and hold back every later download.
    internal const int UnansweredCeiling = 3;

    private readonly Lock _gate = new();

    // By video, because Whisparr records one file for a scene.
    private readonly OrderedDictionary<int, DownloadToLink> _toLink = [];
    private bool _waitsForSetup;

    public bool IsActive => renamer.IsActive();

    // Raises Cove's own event for a saved video, which Renamer's automatic rename listens to. Completes
    // once that rename has, which Cove's own event bus does not tell.
    public Task RaiseUpdatedAsync(int videoId)
        => Task.Run(() => extensions.DispatchEventAsync(new ExtensionEvent("video.updated", "video", videoId)));

    public bool AnyToLink
    {
        get
        {
            lock (_gate)
            {
                return _toLink.Count > 0;
            }
        }
    }

    // Whether the downloads wait for the setup checks to pass, so no job is started for them.
    public bool WaitsForSetup
    {
        get
        {
            lock (_gate)
            {
                return _waitsForSetup && _toLink.Count > 0;
            }
        }
    }

    public void NoteToLink(DownloadToLink download)
    {
        lock (_gate)
        {
            KeepUnderTheLock(download);
            if (_waitsForSetup)
            {
                scan.Note(download.FileId);
            }
        }
    }

    public IReadOnlyList<DownloadToLink> Take()
    {
        lock (_gate)
        {
            DownloadToLink[] batch = [.. _toLink.Values.Take(BatchCeiling)];
            foreach (var download in batch)
            {
                _toLink.Remove(download.VideoId);
            }

            return batch;
        }
    }

    // Keeps every download, and those a job took and could not link, until SetupIsReady. Nothing says
    // when that will be, so their files are left to the scan now.
    public void WaitForSetup(IReadOnlyList<DownloadToLink> taken)
    {
        lock (_gate)
        {
            foreach (var download in taken)
            {
                KeepUnderTheLock(download);
            }

            _waitsForSetup = true;
            NoteAllForTheScanUnderTheLock();
        }
    }

    // Of what a job took, keeps the downloads Whisparr gave no answer about for a later job. That job
    // waits for the setup checks too, because an instance that stopped answering fails them.
    public void Unanswered(IEnumerable<DownloadToLink> taken)
    {
        DownloadToLink[] again =
        [
            .. taken
                .Select(download => download with { Unanswered = download.Unanswered + 1 })
                .Where(download => download.Unanswered < UnansweredCeiling),
        ];
        if (again.Length > 0)
        {
            WaitForSetup(again);
        }
    }

    public void SetupIsReady()
    {
        lock (_gate)
        {
            _waitsForSetup = false;
        }
    }

    // For a Renamer that was turned off: no rename is left to protect the downloads from.
    public void LeaveToTheScan()
    {
        lock (_gate)
        {
            NoteAllForTheScanUnderTheLock();
            _toLink.Clear();
            _waitsForSetup = false;
        }
    }

    // Of two files of one video the later one is Whisparr's now. The other still needs its previews.
    private void KeepUnderTheLock(DownloadToLink download)
    {
        if (_toLink.TryGetValue(download.VideoId, out var other))
        {
            var (later, earlier) = other.FileId > download.FileId ? (other, download) : (download, other);
            if (later.FileId != earlier.FileId)
            {
                scan.Note(earlier.FileId);
            }

            download = later with { TellRenamer = later.TellRenamer || earlier.TellRenamer };
        }

        _toLink[download.VideoId] = download;
    }

    private void NoteAllForTheScanUnderTheLock()
    {
        foreach (var download in _toLink.Values)
        {
            scan.Note(download.FileId);
        }
    }
}
