using WhisparrSync.Adding;
using WhisparrSync.Connection;
using WhisparrSync.Contracts;
using WhisparrSync.Identity;
using WhisparrSync.Jobs;
using WhisparrSync.Linking;
using WhisparrSync.Missing;
using WhisparrSync.Refusals;

using IJobProgress = Cove.Core.Interfaces.IJobProgress;

namespace WhisparrSync.Monitoring;

/// <summary>Monitors one performer for new releases only.</summary>
internal sealed class MonitorNewReleasesJob(
    SetupRecheck setup,
    WhisparrTargets targets,
    PerformerNewReleases newReleases,
    AddDefaultsResolver adds,
    InstanceCatalogueCache cache,
    EntityJobs jobs)
{
    internal const string JobId = "monitor-new-releases";

    private const string NotMonitored = "New releases are not monitored.";

    internal static Task<string> EnqueueAsync(EntityJobs jobs, int coveId, CancellationToken ct)
        => jobs.EnqueueAsync<MonitorNewReleasesJob>(
            new MonitoredEntity(WhisparrEntityKind.Performer, coveId),
            JobId,
            "Monitor new releases",
            (job, progress, runCt) => job.RunAsync(coveId, progress, runCt),
            ct);

    internal async Task RunAsync(int coveId, IJobProgress progress, CancellationToken ct)
    {
        var checkedAddress = await setup.RequireAsync(progress, ct, NotMonitored).ConfigureAwait(false);
        if (await targets.ResolveForRunAsync(checkedAddress, ct).ConfigureAwait(false) is not { } target)
        {
            throw NothingMonitored(RefusalKind.NotConfigured, progress);
        }

        var refusal = default(Refusal);
        var ending = await RunReport.EndingOfAsync(MonitorAsync, ct).ConfigureAwait(false);

        // What is held can be from before Whisparr read the performer's scenes.
        cache.Forget();

        if (ending is not RunEnding.Reached)
        {
            new RunReport(SummaryCounts.AfterASentence(NotMonitored, ending), ending).End(progress, ct);
        }

        if (refusal.Kind is not RefusalKind.None)
        {
            throw NothingMonitored(refusal, progress);
        }

        await LinkEntityFilesJob.EnqueueAsync(jobs, WhisparrEntityKind.Performer, coveId, markListed: false, ct)
            .ConfigureAwait(false);
        progress.SetSummary("Monitored: new releases.");

        async Task MonitorAsync()
            => refusal = (await newReleases.MonitorAsync(
                coveId,
                target,
                addCt => adds.ForEntityInRunAsync(
                    target, new MonitoredEntity(WhisparrEntityKind.Performer, coveId), addCt),
                progress,
                ct).ConfigureAwait(false)).View.Refusal;
    }

    private static InvalidOperationException NothingMonitored(Refusal refusal, IJobProgress progress)
        => RunReport.NothingDone(NotMonitored + " " + RunRefusal.SentenceFor(refusal), progress);
}
