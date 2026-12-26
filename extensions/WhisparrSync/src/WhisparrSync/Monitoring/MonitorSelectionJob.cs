using Cove.Plugins;
using Microsoft.Extensions.DependencyInjection;
using WhisparrSync.Addressing;
using WhisparrSync.Contracts;
using WhisparrSync.Jobs;
using WhisparrSync.Linking;
using WhisparrSync.Missing;
using WhisparrSync.Refusals;
using WhisparrSync.Setup;
// The SDK declares a job-progress interface of its own, and the one the host's job service hands a
// work delegate is the core's. An unqualified reference compiles and means the other one.
using CoreJobProgress = Cove.Core.Interfaces.IJobProgress;

namespace WhisparrSync.Monitoring;

internal sealed class MonitorSelectionJob(
    IServiceProvider services, SetupRecheck setup, SelectionRun selection)
{
    internal async Task RunAsync(MonitorBulkBatch batch, CoreJobProgress progress, CancellationToken ct)
    {
        var (setupRefusal, checkedAddress) = await setup.ReadAsync(ct).ConfigureAwait(false);
        if (setupRefusal is not null)
        {
            throw RunReport.NothingDone(SetupGate.NothingChangedSentence + " " + setupRefusal, progress);
        }

        var acting = new BulkVerbs(batch, services, checkedAddress, progress);
        var run = await selection.RunAsync(acting.Selection, progress, ct).ConfigureAwait(false);
        if (run.Ending is RunEnding.Reached)
        {
            await acting.Linking.LinkMonitoredAsync(acting.Target, setup, ct)
                .ConfigureAwait(false);
        }

        // The instance the run reached, which is null when nothing resolved. With no instance there
        // are no readings to file.
        if (acting.Target is not null)
        {
            await OutboundRefusalProjector.RecordAsync(
                    services.GetRequiredService<IExtensionServiceScopeFactory>(),
                    acting.Linking.AddressRefusals)
                .ConfigureAwait(false);
        }

        // Every entity's own unit closed with its monitoring, so a later step needs its own.
        new RunReport(
            SummaryOf(run, batch, acting),
            acting.Linking.StoppedAnswering ? RunEnding.StoppedAnswering : run.Ending)
        {
            Unfinished = acting.Linking.LeftWorkUndone,
            NothingWorked = run.EveryOneFailed,
        }.End(progress, ct);
    }

    private static string SummaryOf(SelectionCounts run, MonitorBulkBatch batch, BulkVerbs acting)
    {
        if (acting.CancelledBehindASearch)
        {
            return SummaryCounts.CancelledBehindASearch;
        }

        var summary = acting.Linking.NotLinkedBecause is { } refused
            ? MonitoringBulkJob.SummaryOf(run, batch.Kind, batch.Verb, acting.AlreadyInThatState)
                + " " + LinkAiming.NothingLinkedSentence(acting.Linking.MarksListed) + " " + refused
            : MonitoringBulkJob.SummaryOf(
                run, batch.Kind, batch.Verb, acting.AlreadyInThatState, acting.Linking.Summary);
        if (acting.GoneQualityProfile is { } gone)
        {
            summary += " " + RunRefusal.SentenceFor(
                new Refusal(MonitorRefusalKind.ChosenQualityProfileGone, gone));
        }

        if (acting.Linking.Marking is { } marked)
        {
            summary += " " + MissingBulkJob.SummaryAfterItsEntities(marked);
            if (acting.Linking.ListsNotRead
                && marked.Outcome
                    is not (MissingBulkRunOutcome.ScenesNotRead or MissingBulkRunOutcome.NotStarted))
            {
                summary += " Some scene lists could not be read.";
            }
        }

        return acting.Linking.MarkingRefusal is { } markingRefused
            ? summary + " " + markingRefused
            : summary;
    }
}
