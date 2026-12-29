using Microsoft.Extensions.Logging;
using WhisparrSync.Contracts;
using WhisparrSync.Diagnostics;
using WhisparrSync.Identity;
using WhisparrSync.Jobs;
using WhisparrSync.Missing;
using CoreJobProgress = Cove.Core.Interfaces.IJobProgress;

namespace WhisparrSync.Linking;

internal sealed class LinkEntityFilesJob(
    SetupRecheck setup,
    LinkAiming aiming,
    EntityLinking linking,
    SceneMarker marker,
    ILogger<LinkEntityFilesJob> log)
{
    // Also the id of the job that links one scene.
    internal const string JobId = "link-files";

    // markListed also monitors the scenes Whisparr lists that the library does not hold, after the
    // files are linked. Whisparr lists scenes unmonitored for an entity that wanted none before, and
    // where another studio or performer in the scene has a later start date.
    internal static Task<string> EnqueueAsync(
        EntityJobs jobs, WhisparrEntityKind kind, int coveId, bool markListed, CancellationToken ct)
        => jobs.EnqueueAsync<LinkEntityFilesJob>(
            new MonitoredEntity(kind, coveId),
            JobId,
            "Link my files",
            (job, progress, runCt) => job.RunAsync(kind, coveId, markListed, progress, runCt),
            ct);

    internal async Task RunAsync(
        WhisparrEntityKind kind,
        int coveId,
        bool markListed,
        CoreJobProgress progress,
        CancellationToken ct)
    {
        var nothingLinked = LinkAiming.NothingLinkedSentence(markListed);
        // A monitor can have started the run, so the line names only what the run left undone.
        var checkedAddress = await setup.RequireAsync(progress, ct, nothingLinked).ConfigureAwait(false);

        var run = await linking.RunAsync(
                await aiming.AtAsync(checkedAddress, nothingLinked, ct).ConfigureAwait(false),
                new MonitoredEntity(kind, coveId),
                progress,
                ct)
            .ConfigureAwait(false);

        WhisparrSyncLog.LinkingEnded(
            log,
            kind,
            run.Linked,
            run.FilesAttached,
            run.FilesRefused,
            run.ScenesWithoutAnEntry);

        var report = new RunReport(LinkSummary.Of(run), run.Ending)
        {
            Unfinished = run.LeftFilesUnlinked,
        };
        if (markListed && run.Ending is RunEnding.Reached)
        {
            var marked = await marker.RunAsync(
                    new MissingBulkBatch(kind, coveId, MissingBulkVerb.Monitor),
                    checkedAddress,
                    progress: null,
                    ct)
                .ConfigureAwait(false);
            if (!marked.FoundNoneToMark)
            {
                report = report with
                {
                    Summary = report.Summary + " " + MissingBulkJob.SummaryAfterItsEntities(marked),
                    Ending = marked.Ending,
                    Unfinished = report.Unfinished
                        || marked is
                    { Outcome: MissingBulkRunOutcome.ScenesNotRead or MissingBulkRunOutcome.NotStarted }
                            or { Scenes.Failed: > 0 },
                };
            }
        }

        report.End(progress, ct);
    }
}
