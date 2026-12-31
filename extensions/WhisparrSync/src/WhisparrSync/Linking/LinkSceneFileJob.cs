using WhisparrSync.Jobs;
using WhisparrSync.Setup;
using CoreJobProgress = Cove.Core.Interfaces.IJobProgress;
using JobUnitOutcome = Cove.Core.Interfaces.JobUnitOutcome;

namespace WhisparrSync.Linking;

// The user asked for this one scene, so a setup check that failed fails the job.
internal sealed class LinkSceneFileJob(SetupRecheck setup, LinkAiming aiming, SceneHandOver scenes)
{
    internal async Task RunAsync(string remoteId, CoreJobProgress progress, CancellationToken ct)
    {
        var (refused, checkedAddress) = await setup.ReadAsync(ct).ConfigureAwait(false);
        if (refused is not null)
        {
            var notReady = SetupGate.NothingChangedSentence + " " + refused;
            RunReport.ReportLinking(progress, JobUnitOutcome.Failed);
            progress.SetSummary(notReady);
            throw new InvalidOperationException(notReady);
        }

        var target = await aiming.AtAsync(checkedAddress, LinkAiming.NothingLinked, ct).ConfigureAwait(false);
        var run = await aiming.RunAsync(target, pass => scenes.HandOverAsync(pass, remoteId, ct), ct)
            .ConfigureAwait(false);

        // The user named the scene, so one Whisparr has no entry for is work left undone. An entity's run
        // passes over such scenes, because its scope can leave them out on purpose.
        new RunReport(LinkSummary.Of(run), run.Ending)
        {
            Unfinished = run.LeftFilesUnlinked || run.ScenesWithoutAnEntry > 0,
        }.End(progress, ct);
    }
}
