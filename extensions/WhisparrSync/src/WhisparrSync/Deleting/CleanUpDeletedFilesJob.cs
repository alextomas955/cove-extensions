using WhisparrSync.ChangedIds;
using WhisparrSync.Jobs;
using WhisparrSync.Linking;
using WhisparrSync.Setup;
using CoreJobProgress = Cove.Core.Interfaces.IJobProgress;
using JobUnitOutcome = Cove.Core.Interfaces.JobUnitOutcome;

namespace WhisparrSync.Deleting;

internal sealed class CleanUpDeletedFilesJob(
    SetupRecheck setup, LinkAiming aiming, DeletedFilesCleanUp deletedFiles, ChangedIdsQueue changedIds)
{
    internal const string JobId = "clean-up-deleted-files";

    internal async Task RunAsync(CoreJobProgress progress, CancellationToken ct)
    {
        var (refused, checkedAddress) = await setup.ReadAsync(ct).ConfigureAwait(false);
        if (refused is not null)
        {
            // Nobody pressed this job, and the next one takes the same scenes, so it does not fail.
            RunReport.ReportLinking(progress, JobUnitOutcome.Failed);
            progress.SetSummary(refused + " " + SetupGate.NothingChangedSentence + " " + LinkSummary.NextScanOrSync);
            return;
        }

        var run = await aiming.AtAsync(checkedAddress, "Nothing was changed.", ct).ConfigureAwait(false)
            is { } target
                ? await deletedFiles.RunAsync(target, progress, ct).ConfigureAwait(false)
                : new LinkRun();

        // Another video can have the scene, and Whisparr gets the file of that one.
        await changedIds.TryAgainAsync(ct).ConfigureAwait(false);

        new RunReport(LinkSummary.OfCleanUp(run), run.Ending)
        {
            Unfinished = run.NotChanged > 0,
        }.End(progress, ct);
    }
}
