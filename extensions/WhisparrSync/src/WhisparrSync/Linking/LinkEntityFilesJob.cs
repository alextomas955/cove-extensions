using Cove.Plugins;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;
using WhisparrSync.Addressing;
using WhisparrSync.Contracts;
using WhisparrSync.Diagnostics;
using WhisparrSync.Jobs;
using WhisparrSync.Missing;
using WhisparrSync.Monitoring;
using CoreJobProgress = Cove.Core.Interfaces.IJobProgress;

namespace WhisparrSync.Linking;

/// <summary>Links the files of one studio or performer.</summary>
/// <remarks>
/// Everything the run acts through is resolved when the run starts, because the hard-link setting is
/// the instance's to change between the route's read and the run.
/// </remarks>
internal sealed class LinkEntityFilesJob(
    SetupRecheck setup,
    LinkAiming aiming,
    ListedSceneMarker marker,
    IServiceProvider services,
    ILogger<LinkEntityFilesJob> log)
{
    // markListed also monitors the scenes the instance lists that the library does not hold, after
    // the files are linked.
    internal static Task<string> EnqueueAsync(
        EntityJobs jobs, WhisparrEntityKind kind, int coveId, bool markListed, CancellationToken ct)
        => jobs.EnqueueAsync<LinkEntityFilesJob>(
            new MonitoredEntity(kind, coveId),
            ReflectOwnedJob.JobId,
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
        var (refused, checkedAddress) = await setup.ReadAsync(ct).ConfigureAwait(false);
        if (refused is not null)
        {
            // A monitor can have started the run, so the line names only what the run left undone.
            throw RunReport.NothingDone(nothingLinked + " " + refused, progress);
        }

        var run = await ReflectOwnedJob.RunAsync(
                services,
                await aiming.AtAsync(checkedAddress, nothingLinked, ct).ConfigureAwait(false),
                kind,
                coveId,
                progress,
                ct)
            .ConfigureAwait(false);

        await OutboundRefusalProjector.RecordAsync(
                services.GetRequiredService<IExtensionServiceScopeFactory>(), run.AddressRefusals)
            .ConfigureAwait(false);

        WhisparrSyncLog.ReflectOwnedEnded(
            log,
            kind,
            run.LinksMade + run.LinksAlreadyThere,
            run.FilesAttached,
            run.FilesRefused,
            run.ScenesWithoutAnEntry);

        var report = new RunReport(ReflectOwnedJob.SummaryOf(run), run.Ending)
        {
            Unfinished = run.LeftFilesUnlinked,
        };
        if (markListed && run.Ending is RunEnding.Reached)
        {
            var marked = await marker.RunAsync(
                    new MissingMonitorAllBatch(kind, coveId, TitleSearch: null, Filters: null),
                    checkedAddress,
                    progress: null,
                    ct)
                .ConfigureAwait(false);
            if (marked.Outcome != MissingBulkRunOutcome.NothingToMark)
            {
                report = report with
                {
                    Summary = report.Summary + " " + MissingBulkJob.SummaryAfterItsEntities(marked),
                    Ending = marked.Ending,
                    Unfinished = report.Unfinished
                        || marked is
                    { Outcome: MissingBulkRunOutcome.ScenesNotRead or MissingBulkRunOutcome.NotStarted }
                            or { Failed: > 0 },
                };
            }
        }

        report.End(progress, ct);
    }
}
