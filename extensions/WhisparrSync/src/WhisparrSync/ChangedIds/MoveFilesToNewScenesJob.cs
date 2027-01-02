using WhisparrSync.Jobs;
using WhisparrSync.Linking;
using WhisparrSync.Setup;
using CoreJobProgress = Cove.Core.Interfaces.IJobProgress;
using JobUnitOutcome = Cove.Core.Interfaces.JobUnitOutcome;

namespace WhisparrSync.ChangedIds;

internal sealed class MoveFilesToNewScenesJob(
    SetupRecheck setup, LinkAiming aiming, ChangedIdsState state, MovedFiles files)
{
    internal const string JobId = "move-files-to-new-scenes";

    internal async Task RunAsync(CoreJobProgress progress, CancellationToken ct)
    {
        var (refused, checkedAddress) = await setup.ReadAsync(ct).ConfigureAwait(false);
        if (refused is not null)
        {
            // Nobody pressed this job, and the next one takes the same files, so it does not fail.
            state.WaitForWhisparr();
            RunReport.ReportLinking(progress, JobUnitOutcome.Failed);
            progress.SetSummary(refused + " " + SetupGate.NothingChangedSentence + " Cove tries again by itself.");
            return;
        }

        var run = await aiming.AtAsync(checkedAddress, "Nothing was changed.", ct).ConfigureAwait(false)
            is { } target
                ? (await files.MoveAsync(target, progress, ct).ConfigureAwait(false)).Whole
                : new LinkRun();

        new RunReport(LinkSummary.OfMovedFiles(run), run.Ending)
        {
            Unfinished = run.LeftFilesUnlinked || run.OldScenesLeft > 0,
        }.End(progress, ct);
    }
}
