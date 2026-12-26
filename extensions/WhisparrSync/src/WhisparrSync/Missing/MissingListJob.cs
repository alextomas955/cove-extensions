using WhisparrSync.Jobs;
using WhisparrSync.Setup;
using CoreJobProgress = Cove.Core.Interfaces.IJobProgress;

namespace WhisparrSync.Missing;

/// <summary>Marks every scene Whisparr lists for one studio or performer.</summary>
internal sealed class MissingListJob(SetupRecheck setup, ListedSceneMarker marker)
{
    internal async Task RunAsync(
        MissingMonitorAllBatch batch, CoreJobProgress progress, CancellationToken ct)
    {
        var (refused, checkedAddress) = await setup.ReadAsync(ct).ConfigureAwait(false);
        if (refused is not null)
        {
            throw RunReport.NothingDone(SetupGate.NothingChangedSentence + " " + refused, progress);
        }

        var run = await marker.RunAsync(batch, checkedAddress, progress, ct)
            .ConfigureAwait(false);

        new RunReport(MissingBulkJob.SummaryOf(run, batch.Verb), run.Ending)
        {
            NothingWorked = run.NothingWorked,
        }.End(progress, ct);
    }
}
