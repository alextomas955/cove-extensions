using System.Globalization;
using Cove.Core.DTOs;
using Cove.Core.Entities;
using Cove.Core.Interfaces;
using Cove.Extensions.Shared;
using Cove.Plugins;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using IJobProgress = Cove.Core.Interfaces.IJobProgress;

namespace ResearchAfterScan;

/// <summary>Researches every video without a match, one group after the other.</summary>
internal sealed class ResearchRun(
    IJobService jobs,
    IGenerateService generate,
    IIdentifyService research,
    CoveConfiguration configuration,
    IExtensionServiceScopeFactory scopes,
    TimeProvider clock)
{
    // The hash job of a group holds Cove's exclusive queue, so a larger group would delay a person's own
    // scan for longer.
    private const int GroupSize = 250;

    private const int FailuresThatStop = 25;

    private static readonly TimeSpan PollInterval = TimeSpan.FromSeconds(2);

    /// <summary>The addresses of the metadata servers a person set in Cove.</summary>
    public List<string> MetadataServers()
        => [.. configuration.Scraping.MetadataServers
            .Select(server => server.Endpoint)
            .Where(endpoint => !string.IsNullOrWhiteSpace(endpoint))];

    /// <summary>The highest id of a video to research, or null when there is none.</summary>
    public Task<int?> NewestVideoAsync(CancellationToken ct)
        => InLibraryAsync(db => UnmatchedVideos.In(db).MaxAsync(video => (int?)video.Id, ct));

    /// <summary>
    /// Goes down from <paramref name="newest"/>, takes videos added meanwhile first, and tries the videos
    /// that failed in an earlier run last.
    /// </summary>
    public async Task RunAsync(int newest, IJobProgress progress, CancellationToken ct)
    {
        // Cove stores no result for a video when its Research breaks, so the ids that were visited are what
        // keeps a run from asking for a video twice: low to high, and retryBelow for the earlier failures.
        var (low, high, retryBelow) = (newest + 1, newest, newest + 1);
        var started = clock.GetUtcNow().UtcDateTime;
        var (matched, notMatched, failed) = (0, 0, 0);

        while (MetadataServers() is { Count: > 0 } servers
            && await NextGroupAsync(low, high, retryBelow, started, ct) is { Videos.Count: > 0 } group)
        {
            var lowest = group.Videos.Min(video => video.Id);
            if (group.FailedBefore)
            {
                retryBelow = lowest;
            }
            else
            {
                low = Math.Min(low, lowest);
                high = Math.Max(high, group.Videos.Max(video => video.Id));
            }

            var done = matched + notMatched + failed;
            var total = done + group.Remaining;

            await HashAsync(group.Videos, job => progress.Report(
                (double)done / total,
                job.Status == JobStatus.Pending ? "Waiting for another job" : "Making perceptual hashes"), ct);

            // Cove overwrites filled fields when FieldStrategies is null. Empty means fill empty fields only.
            // Without Sources Cove also uses its scrapers, and they replace a filled studio and a chosen cover.
            var researching = research.Start(new IdentifyOptionsDto
            {
                Sources = servers,
                VideoIds = [.. group.Videos.Select(video => video.Id)],
                FieldStrategies = [],
            });
            var ended = await FollowAsync(
                researching,
                job =>
                {
                    if (job.UnitsFailed >= FailuresThatStop && job.UnitsFailed == job.UnitsCompleted)
                    {
                        throw new InvalidOperationException(
                            "Research stopped: the metadata servers did not answer. The next scan tries again.");
                    }

                    var researched = done + (job.UnitsCompleted ?? 0);
                    progress.Report((double)researched / total, $"Researched {researched} of {Counted(total)}");
                },
                ct);
            matched += ended.UnitsSucceeded ?? 0;
            notMatched += ended.UnitsSkipped ?? 0;
            failed += ended.UnitsFailed ?? 0;
        }

        var summary = $"Researched {Counted(matched + notMatched + failed)}: {matched} matched, {notMatched} not matched";
        progress.SetSummary(failed == 0
            ? $"{summary}."
            : $"{summary}, {failed} failed. The next scan tries the failed ones again.");
    }

    private async Task HashAsync(List<GroupVideo> videos, Action<JobInfo> report, CancellationToken ct)
    {
        var withoutHash = videos.Where(video => !video.HasHash).Select(video => video.Id).ToList();
        if (withoutHash.Count > 0)
        {
            var hashing = generate.Start(
                new GenerateOptionsDto { VideoIds = withoutHash, Phashes = true, Thumbnails = false });
            await FollowAsync(hashing, report, ct);
        }
    }

    /// <summary>Waits until the job has completed, and cancels it when the wait ends for another reason.</summary>
    private async Task<JobInfo> FollowAsync(string jobId, Action<JobInfo> report, CancellationToken ct)
    {
        try
        {
            while (true)
            {
                var job = jobs.GetJob(jobId);
                if (job is null or { Status: JobStatus.Failed or JobStatus.Cancelled })
                {
                    throw new InvalidOperationException(
                        "Research stopped: a job it waited for did not finish. The next scan tries again.");
                }

                report(job);
                if (job.Status == JobStatus.Completed)
                {
                    return job;
                }

                await Task.Delay(PollInterval, clock, ct);
            }
        }
        finally
        {
            jobs.Cancel(jobId);
        }
    }

    // Cove picks the order inside a group. Earlier failures in the same group could come first, fail again
    // and stop the run before a new video had its turn, so they get groups of their own.
    private Task<Group> NextGroupAsync(int low, int high, int retryBelow, DateTime started, CancellationToken ct)
        => InLibraryAsync(async db =>
        {
            var results = db.Set<VideoMatchResult>();
            var added = UnmatchedVideos.In(db).Where(video =>
                video.Id > high && !results.Any(result => result.VideoId == video.Id));
            var older = UnmatchedVideos.In(db).Where(video =>
                video.Id < low && !results.Any(result => result.VideoId == video.Id));
            var failedBefore = UnmatchedVideos.In(db).Where(video =>
                video.Id < retryBelow
                && results.Any(result => result.VideoId == video.Id && result.EvaluatedAt < started));
            var remaining = await added.CountAsync(ct) + await older.CountAsync(ct) + await failedBefore.CountAsync(ct);

            var videos = await TakeAsync(added.OrderBy(video => video.Id), GroupSize, ct);
            videos.AddRange(await TakeAsync(
                older.OrderByDescending(video => video.Id), GroupSize - videos.Count, ct));
            return videos.Count > 0
                ? new Group(videos, FailedBefore: false, remaining)
                : new Group(
                    await TakeAsync(failedBefore.OrderByDescending(video => video.Id), GroupSize, ct),
                    FailedBefore: true,
                    remaining);
        });

    // Cove blanks the hash of a file whose content changed.
    private static Task<List<GroupVideo>> TakeAsync(IQueryable<Video> videos, int count, CancellationToken ct)
        => videos
            .Take(count)
            .Select(video => new GroupVideo(
                video.Id,
                video.Files.Any(file => file.Fingerprints.Any(hash => hash.Type == "phash" && hash.Value != ""))))
            .ToListAsync(ct);

    // A run can last for hours, so each read has a context of its own.
    private Task<T> InLibraryAsync<T>(Func<DbContext, Task<T>> read)
        => RunAsSystem.RunInSystemScopeAsync(scopes, services => read(services.GetRequiredService<DbContext>()));

    private static string Counted(int count)
        => count == 1 ? "1 video" : string.Create(CultureInfo.InvariantCulture, $"{count} videos");

    private sealed record GroupVideo(int Id, bool HasHash);

    private sealed record Group(List<GroupVideo> Videos, bool FailedBefore, int Remaining);
}
