using Cove.Core.Interfaces;
using WhisparrSync.Import;
using WhisparrSync.Jobs;
using WhisparrSync.Renaming;
using WhisparrSync.Setup;

namespace WhisparrSync.Linking;

// One download that Whisparr records under the library's own file name. TellRenamer is set where no
// update of the video was raised that Renamer could act on. IsBesideALinkedFile is set where Cove
// linked a file of another video in the same folder. Unanswered counts the jobs that got no answer about it.
internal sealed record DownloadToLink(
    int VideoId, string RemoteId, int FileId, bool TellRenamer, bool IsBesideALinkedFile, int Unanswered = 0);

// The downloads to link before Renamer renames them. Whisparr records a download outside the tree
// under the library's own file name. It finds a file renamed in its folder at its next scan, but it
// loses one that Renamer moves to another folder, and downloads it again. Linking the scene first
// makes it record the name in the tree, which no rename or move changes.
//
// Also the ones beside a linked file of another video, with and without Renamer. Whisparr reads that
// whole folder for the scene until the scene is in the tree.
//
// A download stays here until a job that has started takes it, because Cove drops a job cancelled
// before it started without running any of it.
//
// Held in memory only. ImportFollowUp stores each file first and notes it here again after a restart. A
// download that Whisparr refused, or gave no answer about in the last job, is not noted again. It keeps
// the library's name in Whisparr until its scene is linked.
internal sealed class DownloadsToLink(
    FollowUpScanCoalescer scan, RenamerPresence renamer, SetupReadingHold setup, JobQueue jobs)
{
    internal const int BatchCeiling = 100;

    // The jobs one download is given to while Whisparr answers none of them. Without a last one, a
    // scene Whisparr always fails on would hold back every later download.
    internal const int UnansweredCeiling = 3;

    private readonly Lock _gate = new();

    // By video, because Whisparr records one file for a scene.
    private readonly OrderedDictionary<int, DownloadToLink> _toLink = [];

    // The files that a job took and whose link has not ended.
    private readonly HashSet<int> _taken = [];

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

    /// <summary>Whether the file waits for a job to link it, or for the end of one that does.</summary>
    public bool IsWaiting(int fileId)
    {
        lock (_gate)
        {
            return _taken.Contains(fileId) || _toLink.Values.Any(download => download.FileId == fileId);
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
                _taken.Add(download.FileId);
            }

            return batch;
        }
    }

    // Not called for a download that a cancelled job did not link, or whose link could not be stored. Its
    // stored file then stays, and the next start of Cove links it.
    public void Ended(IEnumerable<DownloadToLink> taken)
    {
        lock (_gate)
        {
            _taken.ExceptWith(taken.Select(download => download.FileId));
        }
    }

    // Keeps every download, and those a job took and could not link, until SetupIsReady. Nothing
    // says when that will be, so their files are left to the scan now.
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

    // Keeps the downloads Whisparr gave no answer about for a later job. That job waits for the
    // setup checks too, because a Whisparr that stopped answering fails them.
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

    // Only a held setup reading is consulted, as a scan does. With Renamer turned off, no rename is
    // left to protect the downloads from, except those beside a linked file.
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

            if (!renamerIsActive && !LeaveThoseForRenamerUnderTheLock())
            {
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

    // A job still waiting to start takes what has arrived when it does, so no second one is
    // enqueued. Exclusive for the reason one scene's is.
    private void Enqueue()
        => jobs.EnqueueUnless<LinkDownloadsJob>(
            [JobStatus.Pending],
            LinkDownloadsJob.JobId,
            "Link new downloads",
            (job, progress, ct) => job.RunAsync(progress, ct),
            exclusive: true);

    // Of two files of one video the later one is Whisparr's now. The other still needs its
    // previews.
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

    // Answers whether any download is left.
    private bool LeaveThoseForRenamerUnderTheLock()
    {
        foreach (var download in _toLink.Values.Where(download => !download.IsBesideALinkedFile).ToArray())
        {
            scan.Note(download.FileId);
            _toLink.Remove(download.VideoId);
        }

        return _toLink.Count > 0;
    }

    private void NoteAllForTheScanUnderTheLock()
    {
        foreach (var download in _toLink.Values)
        {
            scan.Note(download.FileId);
        }
    }
}
