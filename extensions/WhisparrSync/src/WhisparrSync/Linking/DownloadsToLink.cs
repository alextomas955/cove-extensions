using Cove.Core.Interfaces;
using WhisparrSync.Import;
using WhisparrSync.Jobs;
using WhisparrSync.Renaming;
using WhisparrSync.Setup;

namespace WhisparrSync.Linking;

// One download in the library that Whisparr records under the library's own file name. The file is the
// row the follow-up scan covers once the scene is linked. TellRenamer is set where no update of the
// video was raised that Renamer could act on. Unanswered counts the jobs that got no answer about it.
internal sealed record DownloadToLink(
    int VideoId, string RemoteId, int FileId, bool TellRenamer, int Unanswered = 0);

// The downloads to link before Renamer renames them, and what starts the job that does it. Renamer
// renames the library's own file. A download outside the tree is recorded in Whisparr under that file's
// name, so a rename makes Whisparr lose the file and download it again. Linking the scene first makes
// Whisparr record the name in the tree, which no rename changes.
//
// A download stays here until a job that has started takes it, because Cove drops a job cancelled
// before it started without running any of it.
//
// Held in memory only. A download a restart loses keeps the library's name in Whisparr until its scene
// is linked.
internal sealed class DownloadsToLink(
    FollowUpScanCoalescer scan, RenamerPresence renamer, SetupReadingHold setup, JobQueue jobs)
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

    public void Note(DownloadToLink download)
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

    // Only a held setup reading is consulted, as a scan does: the job would refuse and send nothing. With
    // Renamer turned off, no rename is left to protect the downloads from.
    public void StartLinking()
    {
        var renamerIsActive = renamer.IsActive();
        var setupIsNotReady = setup.HeldNotReady;
        lock (_gate)
        {
            if (_toLink.Count == 0)
            {
                return;
            }

            if (!renamerIsActive)
            {
                NoteAllForTheScanUnderTheLock();
                _toLink.Clear();
                _waitsForSetup = false;
                return;
            }

            if (_waitsForSetup)
            {
                return;
            }

            if (setupIsNotReady)
            {
                _waitsForSetup = true;
                NoteAllForTheScanUnderTheLock();
                return;
            }
        }

        // Outside the lock, because the job list has a lock of its own.
        Enqueue();
    }

    public async Task ReadSetupAsync(CancellationToken ct)
    {
        if (IsWaitingForSetup() && (await setup.ReadAsync(ct).ConfigureAwait(false)).View.Ready)
        {
            SetupIsReady();
        }
    }

    private bool IsWaitingForSetup()
    {
        lock (_gate)
        {
            return _waitsForSetup && _toLink.Count > 0;
        }
    }

    // A job still waiting to start takes what has arrived when it does, so no second one is enqueued.
    // Exclusive for the reason one scene's is.
    private void Enqueue()
        => jobs.EnqueueUnless<LinkDownloadsJob>(
            [JobStatus.Pending],
            LinkDownloadsJob.JobId,
            "Link new downloads",
            (job, progress, ct) => job.RunAsync(progress, ct),
            exclusive: true);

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
