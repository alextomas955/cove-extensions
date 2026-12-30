using WhisparrSync.Jobs;
using WhisparrSync.Linking;
using WhisparrSync.Setup;
using CoreJobProgress = Cove.Core.Interfaces.IJobProgress;
using JobUnitOutcome = Cove.Core.Interfaces.JobUnitOutcome;

namespace WhisparrSync.Deleting;

internal sealed class CleanUpDeletedFilesJob(
    SetupRecheck setup, LinkAiming aiming, DeletedFilesCleanUp deletedFiles)
{
    internal const string JobId = "clean-up-deleted-files";

    internal async Task RunAsync(bool readsLinks, CoreJobProgress progress, CancellationToken ct)
    {
        var (refused, checkedAddress) = await setup.ReadAsync(ct).ConfigureAwait(false);
        if (refused is not null)
        {
            // Nobody pressed this job, and the next one takes the same links, so it does not fail.
            RunReport.ReportLinking(progress, JobUnitOutcome.Failed);
            progress.SetSummary(SetupGate.NothingChangedSentence + " " + refused);
            return;
        }

        var run = await aiming.AtAsync(checkedAddress, "No links were removed.", ct).ConfigureAwait(false)
            is { } target
                ? await deletedFiles.RunAsync(target, readsLinks, keepsOldLinksOf: null, progress, ct).ConfigureAwait(false)
                : new LinkRun();

        new RunReport(LinkSummary.OfCleanUp(run), run.Ending)
        {
            Unfinished = run.ScenesNotChanged > 0,
        }.End(progress, ct);
    }
}
