using Cove.Core.Auth;
using WhisparrSync.Contracts;
using WhisparrSync.Jobs;
using WhisparrSync.Linking;
using WhisparrSync.Missing;
using WhisparrSync.Refusals;
// The SDK declares a job-progress interface of its own, and Cove's job service hands a job the
// core's. An unqualified name compiles and means the other one.
using CoreJobProgress = Cove.Core.Interfaces.IJobProgress;

namespace WhisparrSync.Monitoring;

/// <summary>
/// What one enqueued batch was asked to do, and who asked. The caller is null where the request
/// carried no principal.
/// </summary>
internal sealed record MonitorBulkBatch(
    WhisparrEntityKind Kind, MonitorBulkVerb Verb, MonitorScope? Scope, int[] EntityIds)
{
    internal required CovePrincipal? Caller { get; init; }

    internal MonitorScope ScopeOrDefault => Scope ?? MonitorScope.FutureScenes;
}

internal static class MonitorBulkVerbs
{
    /// <summary>Whether the run links files after its entities, which has a unit of its own.</summary>
    internal static bool LinksAfter(this MonitorBulkVerb verb)
        => verb is MonitorBulkVerb.Monitor or MonitorBulkVerb.SyncScenes;
}

internal sealed class MonitoringBulkJob(
    SetupRecheck setup,
    SelectionRun selection,
    BulkVerbs acting,
    SceneAdding adding,
    BulkLinking linking)
{
    public const string JobId = "monitoring-bulk";

    internal async Task RunAsync(MonitorBulkBatch batch, CoreJobProgress progress, CancellationToken ct)
    {
        var checkedAddress = batch.Verb is MonitorBulkVerb.SearchAllMonitored
            ? await setup.RequireForSearchAsync(batch.Caller, progress, ct).ConfigureAwait(false)
            : await setup.RequireAsync(progress, ct).ConfigureAwait(false);

        var run = await selection.RunAsync(acting.SelectionOf(batch, checkedAddress, progress), progress, ct)
            .ConfigureAwait(false);
        if (batch.Verb is MonitorBulkVerb.SyncScenes
            && run.Ending is RunEnding.Reached
            && acting.Target is { } target)
        {
            run = run with
            {
                Ending = await RunReport.EndingOfAsync(
                    () => adding.CountWithoutAnIdAsync(batch.Kind, target, ct), ct).ConfigureAwait(false),
            };
        }

        if (run.Ending is RunEnding.Reached)
        {
            await linking.LinkAsync(batch.Kind, acting.Target, progress, ct, adding.Progress).ConfigureAwait(false);
        }

        var synced = batch.Verb is MonitorBulkVerb.SyncScenes ? SyncSummaryOf(run, batch.Kind) : null;

        // Every entity's own unit closed with its first part, so the later step has its own.
        if (batch.Verb.LinksAfter() && run.Ending is RunEnding.Reached)
        {
            RunReport.ReportLinking(progress, synced?.Outcome ?? linking.Outcome);
        }

        new RunReport(
            synced?.ToString() ?? SummaryOf(run, batch),
            linking.StoppedAnswering ? RunEnding.StoppedAnswering : run.Ending)
        {
            NothingWorked = run.EveryOneFailed,
        }.End(progress, ct);
    }

    private SyncSummary SyncSummaryOf(SelectionCounts run, WhisparrEntityKind kind)
    {
        var noun = NounOf(kind);
        var refused = acting.RefusedByWhisparr;
        var notConfirmed = run.Failed - refused;
        var source = acting.Target?.Source;
        return adding.SummaryOf(run.Ending, linking, source) with
        {
            Entities =
            [
                (run.Skipped, noun.For(run.Skipped) + " " + acting.Skipped.Words(source)),
                (refused, noun.For(refused) + " " + SummaryCounts.RefusedByWhisparr),
                (notConfirmed, noun.For(notConfirmed) + " " + SummaryCounts.NotConfirmed),
            ],
            EntitiesRefused = refused,
        };
    }

    private static CountedNoun NounOf(WhisparrEntityKind kind)
        => kind == WhisparrEntityKind.Studio
            ? new CountedNoun("studio", "studios")
            : new CountedNoun("performer", "performers");

    private string SummaryOf(SelectionCounts run, MonitorBulkBatch batch)
    {
        if (acting.CancelledBehindASearch)
        {
            return SummaryCounts.CancelledBehindASearch;
        }

        var line = CountsLineOf(run, batch.Kind, batch.Verb);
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

        if (linking.MarkingRefusal is { } markingRefused)
        {
            summary += " " + markingRefused;
        }

        // The listed scenes can say it too. One result says it once.
        var first = summary.IndexOf(RunRefusal.ReasonIsInItsLog, StringComparison.Ordinal);
        if (first >= 0)
        {
            var after = first + RunRefusal.ReasonIsInItsLog.Length;
            summary = summary[..after]
                + summary[after..].Replace(" " + RunRefusal.ReasonIsInItsLog, string.Empty, StringComparison.Ordinal);
        }

        return summary;
    }

    // The linking is reported apart from the monitor counts, because a monitor that worked while
    // linking was passed over is not a refused one. Linking runs after every monitor, so a stop
    // while linking is stated on the linking line.
    private string CountsLineOf(SelectionCounts run, WhisparrEntityKind kind, MonitorBulkVerb verb)
    {
        var refused = acting.RefusedByWhisparr;
        var noTag = acting.StartDatesWithNoTag;
        var changed = run.Succeeded - acting.AlreadyInThatState;
        var skipped = acting.Skipped.Words(acting.Target?.Source);

        var noun = NounOf(kind);
        var done = verb switch
        {
            MonitorBulkVerb.Monitor => "monitored",
            MonitorBulkVerb.Unmonitor => "unmonitored",
            MonitorBulkVerb.SearchAllMonitored => "searched",
            MonitorBulkVerb.SyncScenes => throw new ArgumentException("SyncSummary words this verb.", nameof(verb)),
            _ => throw new ArgumentOutOfRangeException(
                nameof(verb), verb, "This verb has no past tense written down for it."),
        };

        var line = verb == MonitorBulkVerb.SearchAllMonitored && changed > 0
            ? SummaryCounts.SearchStarted(
                "the monitored scenes of " + noun.Counted(changed),
                run.Ending,
                (run.Skipped, skipped),
                (refused, SummaryCounts.RefusedByWhisparr),
                (run.Failed - refused, SummaryCounts.NotConfirmed))
            : SummaryCounts.Outcome(
                done,
                noun,
                changed,
                run.Ending,
                (acting.AlreadyInThatState, "already " + done),
                (run.Skipped, skipped),
                (refused, SummaryCounts.RefusedByWhisparr),
                (noTag, "not set to new releases"),
                (run.Failed - refused - noTag, SummaryCounts.NotConfirmed));

        return SummaryCounts.WithWhereTheReasonIs(line, refused, run.Ending)
            + (linking is { NotLinkedBecause: null, Summary: { } linked }
                ? " " + LinkSummary.Of(linked)
                : string.Empty);
    }
}
