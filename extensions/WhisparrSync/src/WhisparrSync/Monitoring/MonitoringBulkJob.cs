using Cove.Core.Auth;
using Cove.Core.Interfaces;
using WhisparrSync.Contracts;
using WhisparrSync.Jobs;
using WhisparrSync.Linking;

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

/// <summary>The bulk monitoring job's id and the line it reports.</summary>
internal static class MonitoringBulkJob
{
    public const string JobId = "monitoring-bulk";

    // Counts, never a list: a sentence naming every entity would grow with the selection. The
    // per-entity answers are the run's own units.
    // The linking work is reported apart from the monitor outcomes, because a monitor that took
    // while linking was passed over is not a refused monitor. Linking runs after every monitor, so
    // a stop while linking is stated on the linking line rather than on the monitor counts.
    // An entity already in the state asked for is not one the run changed, so it is counted apart. Of
    // the failed ones that Whisparr did not refuse, it did not say what it did.
    internal static string SummaryOf(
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

    // Every member is named, so a refusal kind added without an arm throws rather than arriving
    // under whichever outcome a fallthrough chose.
    // A refusal taken before contacting the instance is a skip; only an answer from the instance is
    // a failure. An instance holding no such entity is the one instance answer that is still a skip,
    // because nothing was sent that failed. A change the instance did not report is a failure: the
    // request was accepted, so the entity is not known to be monitored.
    internal static JobUnitOutcome UnitOutcomeFor(MonitorRefusalKind refusal)
        => refusal switch
        {
            MonitorRefusalKind.None => JobUnitOutcome.Succeeded,
            MonitorRefusalKind.InstanceRefused
                or MonitorRefusalKind.DidNotReachWhisparr
                or MonitorRefusalKind.AnswerTooLargeToRead
                or MonitorRefusalKind.MetadataSourceNotRead
                or MonitorRefusalKind.InstanceDidNotReportTheChange => JobUnitOutcome.Failed,
            MonitorRefusalKind.NotConfigured
                or MonitorRefusalKind.CallerMayNotReachThisEntity
                or MonitorRefusalKind.NoIdentityInThisNamespace
                or MonitorRefusalKind.SeveralIdentitiesInThisNamespace
                or MonitorRefusalKind.NoQualityProfile
                or MonitorRefusalKind.NoRootFolder
                or MonitorRefusalKind.NoAgreedRootForThisEntity
                or MonitorRefusalKind.NoRootFolderInThisLibraryPath
                or MonitorRefusalKind.ChosenQualityProfileGone
                or MonitorRefusalKind.InstanceHoldsNoSuchEntity => JobUnitOutcome.Skipped,
            _ => throw new ArgumentOutOfRangeException(
                nameof(refusal), refusal, "This refusal kind has no unit outcome written down for it."),
        };
}
