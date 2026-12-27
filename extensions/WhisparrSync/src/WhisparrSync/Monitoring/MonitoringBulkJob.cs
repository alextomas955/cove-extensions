using Cove.Core.Auth;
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

/// <summary>What one enqueued batch was asked to do, and who asked.</summary>
/// <remarks>
/// A null scope means the verb takes none or the request named none. The caller is null where the
/// request carried no principal.
/// </remarks>
internal sealed record MonitorBulkBatch(
    WhisparrEntityKind Kind, MonitorBulkVerb Verb, MonitorScope? Scope, int[] EntityIds)
{
    internal required CovePrincipal? Caller { get; init; }
}

/// <summary>Runs one verb on a selection of studios or performers, and links the files of those it monitored.</summary>
internal sealed class MonitoringBulkJob(
    SetupRecheck setup,
    SelectionRun selection,
    BulkVerbs acting,
    BulkLinking linking,
    IExtensionServiceScopeFactory scopes)
{
    public const string JobId = "monitoring-bulk";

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

        var line = CountsLineOf(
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

    // Counts, never a list: a sentence naming every entity would grow with the selection. The
    // per-entity answers are the run's own units.
    // The linking work is reported apart from the monitor outcomes, because a monitor that took
    // while linking was passed over is not a refused monitor. Linking runs after every monitor, so
    // a stop while linking is stated on the linking line rather than on the monitor counts.
    // An entity already in the state asked for is not one the run changed, so it is counted apart. Of
    // the failed ones that Whisparr did not refuse, it did not say what it did.
    private static string CountsLineOf(
        SelectionCounts run,
        WhisparrEntityKind kind,
        MonitorBulkVerb verb,
        int alreadyInThatState,
        int refused,
        LinkRun? linking = null)
    {
        var changed = run.Succeeded - alreadyInThatState;

        var noun = kind == WhisparrEntityKind.Studio
            ? new CountedNoun("studio", "studios")
            : new CountedNoun("performer", "performers");
        var done = verb switch
        {
            MonitorBulkVerb.Monitor => "monitored",
            MonitorBulkVerb.Unmonitor => "unmonitored",
            MonitorBulkVerb.SearchAllMonitored => "searched",
            _ => throw new ArgumentOutOfRangeException(
                nameof(verb), verb, "This verb has no past tense written down for it."),
        };

        var line = verb == MonitorBulkVerb.SearchAllMonitored && changed > 0
            ? SummaryCounts.SearchStarted(
                "the monitored scenes of " + noun.Counted(changed),
                run.Ending,
                (run.Skipped, "skipped"),
                (refused, SummaryCounts.RefusedByWhisparr),
                (run.Failed - refused, SummaryCounts.NotConfirmed))
            : SummaryCounts.Outcome(
                done,
                noun,
                changed,
                run.Ending,
                (alreadyInThatState, "already " + done),
                (run.Skipped, "skipped"),
                (refused, SummaryCounts.RefusedByWhisparr),
                (run.Failed - refused, SummaryCounts.NotConfirmed));

        return line
            + (linking is { } linked
                ? " " + LinkSummary.Of(linked)
                : string.Empty);
    }
}
