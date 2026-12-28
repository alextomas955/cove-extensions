using WhisparrSync.Adding;
using WhisparrSync.Connection;
using WhisparrSync.Contracts;
using WhisparrSync.Identity;
using WhisparrSync.Jobs;
using WhisparrSync.Linking;
using WhisparrSync.Missing;
using WhisparrSync.Providers;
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

    private const string DidNotFinish = "Monitor new releases did not finish.";

    internal static Task<string> EnqueueAsync(
        EntityJobs jobs, NewReleasesPresses presses, int coveId, CancellationToken ct)
        => presses.EnqueueAsync([coveId], press => jobs.EnqueueAsync<MonitorNewReleasesJob>(
            new MonitoredEntity(WhisparrEntityKind.Performer, coveId),
            JobId,
            "Monitor new releases",
            async (job, progress, runCt) =>
            {
                try
                {
                    await job.RunAsync(coveId, progress, runCt).ConfigureAwait(false);
                }
                finally
                {
                    presses.End(press);
                }
            },
            ct));

    internal async Task RunAsync(int coveId, IJobProgress progress, CancellationToken ct)
    {
        var checkedAddress = await setup.RequireAsync(progress, ct, DidNotFinish).ConfigureAwait(false);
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
            new RunReport(SummaryCounts.AfterASentence(DidNotFinish, ending) + WhatIsMonitoredNow(), ending)
                .End(progress, ct);
        }

        if (refusal.Kind is RefusalKind.MonitoringChangedSince)
        {
            progress.SetSummary(RunRefusal.SentenceFor(refusal));
            return;
        }

        if (refusal.Kind is not RefusalKind.None)
        {
            throw NothingMonitored(refusal, progress);
        }

        await LinkEntityFilesJob.EnqueueAsync(jobs, WhisparrEntityKind.Performer, coveId, markListed: false, ct)
            .ConfigureAwait(false);
        progress.SetSummary(newReleases.SourceListsNoScenes && target.Source is { } source
            ? $"Monitored: new releases. {MetadataSourceName.Of(source)} lists no scenes for this performer. "
                + "Check the ID in Cove."
            : "Monitored: new releases.");

        async Task MonitorAsync()
            => refusal = (await newReleases.MonitorAsync(
                coveId,
                target,
                addCt => adds.ForEntityInRunAsync(
                    target, new MonitoredEntity(WhisparrEntityKind.Performer, coveId), addCt),
                progress,
                ct).ConfigureAwait(false)).View.Refusal;
    }

    private InvalidOperationException NothingMonitored(Refusal refusal, IJobProgress progress)
        => RunReport.NothingDone(
            DidNotFinish + " " + RunRefusal.SentenceFor(refusal) + WhatIsMonitoredNow(), progress);

    private string WhatIsMonitoredNow()
        => newReleases.AllScenesKept switch
        {
            true => " All scenes are still monitored.",
            false => " This performer can now be unmonitored. Select Monitor all scenes to monitor it again.",
            null => string.Empty,
        };
}
