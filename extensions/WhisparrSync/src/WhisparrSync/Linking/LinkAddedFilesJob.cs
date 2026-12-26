using Cove.Core.Interfaces;
using Cove.Plugins;
using Microsoft.Extensions.DependencyInjection;
using WhisparrSync.Addressing;
using WhisparrSync.Jobs;
using WhisparrSync.Monitoring;
using WhisparrSync.Setup;
using CoreJobProgress = Cove.Core.Interfaces.IJobProgress;

namespace WhisparrSync.Linking;

/// <summary>Links the files Cove added since the last such job.</summary>
internal sealed class LinkAddedFilesJob(
    SetupRecheck setup,
    LinkAiming aiming,
    AddedFilesLinkState state,
    LinkingSizes sizes,
    IServiceProvider services)
{
    internal static bool IsPending(JobQueue jobs)
        => jobs.Find(ReflectOwnedJob.AddedFilesJobId, JobStatus.Pending) is not null;

    internal static void Enqueue(JobQueue jobs)
        => jobs.EnqueueUnless<LinkAddedFilesJob>(
            [JobStatus.Pending],
            ReflectOwnedJob.AddedFilesJobId,
            "Link the files a Cove scan added",
            (job, progress, ct) => job.RunAsync(progress, ct));

    internal async Task RunAsync(CoreJobProgress progress, CancellationToken ct)
    {
        var afterScan = state.TakeScanAsked();
        var (refused, checkedAddress) = await setup.ReadAsync(ct).ConfigureAwait(false);
        if (refused is not null)
        {
            // Nobody pressed this job, and the next one takes the same files, so it does not fail.
            RunReport.ReportUnfinished(progress);
            progress.SetSummary(SetupGate.NothingChangedSentence + " " + refused);
            return;
        }

        ReflectOwnedRun run;
        AddedFilesLeft? left;
        try
        {
            (run, left) = await ReflectOwnedJob.RunAddedFilesAsync(
                    services,
                    aimCt => aiming.AtAsync(checkedAddress, LinkAiming.NothingLinked, aimCt),
                    sizes.AddedFilesInOnePage,
                    afterScan,
                    row => state.ReadsThrough = row,
                    ct)
                .ConfigureAwait(false);
        }
        finally
        {
            state.ReadsThrough = 0;
        }

        await OutboundRefusalProjector.RecordAsync(
                services.GetRequiredService<IExtensionServiceScopeFactory>(), run.AddressRefusals)
            .ConfigureAwait(false);

        new RunReport(ReflectOwnedJob.SummaryOf(run, left))
        {
            Unfinished = run.LeftFilesUnlinked || left is AddedFilesLeft.UnreadAnswer,
        }.End(progress, ct);
    }
}
