using Cove.Plugins;
using WhisparrSync.Addressing;
using WhisparrSync.Contracts;
using WhisparrSync.Jobs;
using WhisparrSync.Linking;
using WhisparrSync.Missing;
using WhisparrSync.Setup;
// The SDK declares a job-progress interface of its own, and the one the host's job service hands a
// work delegate is the core's. An unqualified reference compiles and means the other one.
using CoreJobProgress = Cove.Core.Interfaces.IJobProgress;

namespace WhisparrSync.Monitoring;

/// <summary>Runs one verb on a selection of studios or performers, and links the files of those it monitored.</summary>
internal sealed class MonitorSelectionJob(
    SetupRecheck setup,
    SelectionRun selection,
    BulkVerbs acting,
    BulkLinking linking,
    IExtensionServiceScopeFactory scopes)
{
    internal async Task RunAsync(MonitorBulkBatch batch, CoreJobProgress progress, CancellationToken ct)
    {
        var (setupRefusal, checkedAddress) = await setup.ReadAsync(ct).ConfigureAwait(false);
        if (setupRefusal is not null)
        {
            throw RunReport.NothingDone(SetupGate.NothingChangedSentence + " " + setupRefusal, progress);
        }

        var run = await selection.RunAsync(acting.SelectionOf(batch, checkedAddress), progress, ct)
            .ConfigureAwait(false);
        if (run.Ending is RunEnding.Reached)
        {
            await linking.LinkMonitoredAsync(batch.Kind, acting.Target, progress, ct).ConfigureAwait(false);
        }

        // The instance the run reached, which is null when nothing resolved. With no instance there
        // are no readings to file.
        if (acting.Target is not null)
        {
            await OutboundRefusalProjector.RecordAsync(scopes, linking.AddressRefusals).ConfigureAwait(false);
        }

        // Every entity's own unit closed with its monitoring, so the later step has its own.
        if (batch.Verb is MonitorBulkVerb.Monitor && run.Ending is RunEnding.Reached)
        {
            RunReport.ReportLinking(progress, linking.Outcome);
        }

        new RunReport(
            SummaryOf(run, batch),
            linking.StoppedAnswering ? RunEnding.StoppedAnswering : run.Ending)
        {
            NothingWorked = run.EveryOneFailed,
        }.End(progress, ct);
    }

    private string SummaryOf(SelectionCounts run, MonitorBulkBatch batch)
    {
        if (acting.CancelledBehindASearch)
        {
            return SummaryCounts.CancelledBehindASearch;
        }

        var line = MonitoringBulkJob.SummaryOf(
            run,
            batch.Kind,
            batch.Verb,
            acting.AlreadyInThatState,
            acting.RefusedByWhisparr,
            linking.NotLinkedBecause is null ? linking.Summary : null);
        if (linking.NotLinkedBecause is { } refused)
        {
            line += " " + LinkAiming.NothingLinkedSentence(linking.MarksListed) + " " + refused;
        }

        var summary = acting.NotAdded.After(line);
        if (linking.Marking is { } marked)
        {
            summary += " " + MissingBulkJob.SummaryAfterItsEntities(marked);
            if (linking.ListsNotRead
                && marked.Outcome
                    is not (MissingBulkRunOutcome.ScenesNotRead or MissingBulkRunOutcome.NotStarted))
            {
                summary += " Some scene lists could not be read.";
            }
        }

        return linking.MarkingRefusal is { } markingRefused
            ? summary + " " + markingRefused
            : summary;
    }
}
