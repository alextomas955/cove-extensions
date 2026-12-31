using Cove.Core.DTOs;
using Cove.Core.Interfaces;
using WhisparrSync.Linking;
using WhisparrSync.Renaming;

namespace WhisparrSync.Research;

/// <summary>
/// Has Cove's Research look at the videos of a follow-up scan. It fills in the details that a video
/// lacks, such as its ID on another metadata server. A video whose link it questions stays as it is,
/// and Cove lists it as one with a link in question.
/// </summary>
// Research compares the perceptual hash too, and the scan makes it, so a batch waits for its scan to
// end. The scans are held in memory only. FilesToResearch keeps their files over a restart, and
// ImportFollowUp has those scanned again.
internal sealed class DownloadResearch(
    IJobService jobs,
    IIdentifyService cove,
    CoveConfiguration config,
    RenamerPresence renamer,
    FilesToResearch files,
    DownloadsToLink downloads)
{
    // Cove questions a link only where another scene is at least this sure. A less sure one that reaches
    // the user's own limit would take the place of the link, and nobody would be asked.
    private const int LowestConfidence = 90;

    private readonly Lock _gate = new();
    private readonly List<(string ScanJobId, IReadOnlyList<int> FileIds)> _waiting = [];

    public void NoteScan(string scanJobId, IReadOnlyList<int> fileIds)
    {
        lock (_gate)
        {
            _waiting.Add((scanJobId, fileIds));
        }
    }

    /// <summary>
    /// Call it as System. The job keeps the principal it is started under, and passes over a video that
    /// one may not see.
    /// </summary>
    public async Task StartAfterScansAsync(CancellationToken ct)
    {
        List<(string ScanJobId, IReadOnlyList<int> FileIds)> scanned;
        lock (_gate)
        {
            scanned = [.. _waiting.Where(batch => !IsUnfinished(batch.ScanJobId))];
        }

        if (scanned.Count == 0)
        {
            return;
        }

        List<int> fileIds = [.. scanned.SelectMany(batch => batch.FileIds).Distinct()];
        List<string> servers =
        [
            .. config.Scraping.MetadataServers
                .Select(server => server.Endpoint)
                .Where(endpoint => !string.IsNullOrWhiteSpace(endpoint)),
        ];

        // A file that waits for its link stays stored, because after a restart nothing else would link it. Asked
        // before the files are read, because a link can end meanwhile and its video then needs another Research.
        List<int> finished = [.. fileIds.Where(file => !downloads.IsWaiting(file))];

        // Cove takes an empty list of sources as all of them, its scrapers too.
        if (servers.Count > 0)
        {
            Start(await files.ReadAsync(fileIds, ct).ConfigureAwait(false), servers);
        }

        // Taken off last, so a start that failed is tried again.
        await files.ForgetAsync(finished, ct).ConfigureAwait(false);
        lock (_gate)
        {
            _waiting.RemoveAll(scanned.Contains);
        }
    }

    // Cove adds tags and performers to the ones a video has, and would put back one that the user
    // removed. The two switches are for a whole run, so the videos that differ in them get a run each.
    //
    // A change to a video has Renamer rename its files. A download that is not linked yet would then be
    // lost to Whisparr, so its Research changes nothing. It is started again once the file is linked. Of
    // several files of one video, Whisparr has the latest.
    //
    // Research looks for a scene, and could take a movie for one of its scenes.
    private void Start(IReadOnlyList<FileToResearch> scanned, List<string> servers)
    {
        var renamerIsActive = renamer.IsActive();
        var runs = scanned
            .Where(file => !file.IsMovie)
            .GroupBy(file => file.VideoId)
            .GroupBy(
                video => (
                    video.First().HasTags,
                    video.First().HasPerformers,
                    IsToBeLinked: renamerIsActive && video.MaxBy(file => file.FileId)!.SceneToLink is not null),
                video => video.Key);
        foreach (var run in runs)
        {
            // MarkOrganized is not set, so that Cove follows the default that the user chose for Research.
            cove.Start(new IdentifyOptionsDto
            {
                VideoIds = [.. run],

                // Without them Cove also uses its scrapers, and they replace a studio and a chosen cover.
                Sources = servers,

                // Cove overwrites filled fields where this is null. Empty fills blank fields only.
                FieldStrategies = [],
                SetTags = !run.Key.HasTags,
                SetPerformers = !run.Key.HasPerformers,
                MinConfidence = Math.Max(LowestConfidence, config.Scraping.IdentifyDefaults.AutoApplyMinConfidence),
                DryRun = run.Key.IsToBeLinked,
            });
        }
    }

    // Cove forgets an old job, so one it does not know is over.
    private bool IsUnfinished(string jobId)
        => jobs.GetJob(jobId)?.Status is JobStatus.Pending or JobStatus.Running;
}
