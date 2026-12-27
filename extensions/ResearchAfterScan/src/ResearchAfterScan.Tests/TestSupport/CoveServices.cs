using Cove.Core.DTOs;
using Cove.Core.Entities;
using Cove.Core.Interfaces;
using Cove.Data;
using Microsoft.EntityFrameworkCore;

namespace ResearchAfterScan.Tests.TestSupport;

/// <summary>Queues a Generate job that stores a hash for each video it is given.</summary>
internal sealed class Generate(RunningJobService jobs, Func<CoveContext> newContext) : IGenerateService
{
    public const string JobType = "generate";

    public List<GenerateOptionsDto> Started { get; } = [];

    /// <summary>What the job does before it stores the hashes.</summary>
    public Func<CancellationToken, Task> Before { get; set; } = _ => Task.CompletedTask;

    public string Start(GenerateOptionsDto options)
    {
        Started.Add(options);
        return jobs.Enqueue(JobType, "Generating content", async (_, ct) =>
        {
            await Before(ct);
            await using var db = newContext();
            await foreach (var file in db.Set<VideoFile>()
                .Where(file => options.VideoIds!.Contains(file.VideoId!.Value)).AsAsyncEnumerable().WithCancellation(ct))
            {
                file.Fingerprints.Add(new FileFingerprint { Type = "phash", Value = "a hash" });
            }

            await db.SaveChangesAsync(ct);
        });
    }
}

/// <summary>Queues a Research job that stores a result for each video it is given, the lowest id first.</summary>
internal sealed class Research(RunningJobService jobs, Func<CoveContext> newContext) : IIdentifyService
{
    public const string JobType = "identify";

    public List<IdentifyOptionsDto> Started { get; } = [];

    /// <summary>What the job does before it takes the video at a position in its order.</summary>
    public Func<int, CancellationToken, Task> Before { get; set; } = (_, _) => Task.CompletedTask;

    /// <summary>What Cove finds for the video at a position in that order.</summary>
    public Func<int, string> Outcome { get; set; } = _ => VideoMatchOutcomes.Applied;

    /// <summary>False when the Research of each video breaks before Cove stores its result.</summary>
    public bool Stores { get; set; } = true;

    public string Start(IdentifyOptionsDto? options)
    {
        Started.Add(options!);
        return jobs.Enqueue(
            JobType,
            "Researching videos",
            async (progress, ct) =>
            {
                await Task.Yield();
                foreach (var (position, id) in options!.VideoIds!.Order().Index())
                {
                    await Before(position, ct);
                    ct.ThrowIfCancellationRequested();
                    var outcome = Outcome(position);
                    if (Stores)
                    {
                        await StoreAsync(id, outcome, ct);
                    }

                    ((RunningJobService.Job)progress).Complete(outcome switch
                    {
                        VideoMatchOutcomes.Applied => JobUnitOutcome.Succeeded,
                        VideoMatchOutcomes.Failed => JobUnitOutcome.Failed,
                        _ => JobUnitOutcome.Skipped,
                    });
                }
            },
            exclusive: false);
    }

    private async Task StoreAsync(int videoId, string outcome, CancellationToken ct)
    {
        await using var db = newContext();
        await db.VideoMatchResults.Where(result => result.VideoId == videoId).ExecuteDeleteAsync(ct);
        db.Add(new VideoMatchResult { VideoId = videoId, Outcome = outcome });
        await db.SaveChangesAsync(ct);
    }
}
