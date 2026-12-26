using Cove.Core.Auth;
using Cove.Core.Interfaces;
using WhisparrSync.Contracts;
using WhisparrSync.Jobs;
using WhisparrSync.Monitoring;
using WhisparrSync.Refusals;

namespace WhisparrSync.Scene;

// Caller is the account that pressed the control, and null where the request carried none.
internal sealed record SceneBatch(SceneBatchVerb Verb, int[] CoveIds)
{
    internal required CovePrincipal? Caller { get; init; }
}

// What acting on one scene answered. SearchUnconfirmed is a search Whisparr took that the read after
// it did not confirm, which is neither a refusal nor a search known to be running.
internal readonly record struct SceneBatchActed(SceneRefusalKind Refusal, bool SearchUnconfirmed = false)
{
    public static implicit operator SceneBatchActed(SceneRefusalKind refusal) => new(refusal);

    internal static SceneBatchActed From(SceneBatchVerb verb, SceneActionResult answered)
        => new(
            answered.Refusal,
            verb is SceneBatchVerb.Search
                && answered is { Refusal: SceneRefusalKind.None, SearchIsWithWhisparr: false });

    public override string ToString()
        => SearchUnconfirmed ? "SearchNotConfirmed" : Refusal.ToString();
}

// Counts only: a member listing the identifiers would grow with the selection.
// AlreadyInThatState is part of the succeeded scenes, which needed nothing, and Unconfirmed is part of
// the failed ones.
internal sealed record SceneBatchRun(SelectionCounts Counts, int AlreadyInThatState = 0, int Unconfirmed = 0)
{
    internal bool CancelledBehindASearch { get; init; }

    internal int Applied => Counts.Succeeded - AlreadyInThatState;

    internal int Failed => Counts.Failed - Unconfirmed;

    internal bool EverySceneFailed => Counts.EveryOneFailed && Unconfirmed == 0;
}

/// <summary>The scene batch job's id, and what each scene of a selection counts as.</summary>
public static class SceneBatchJob
{
    public const string JobId = "scene-batch";

    // Counts, never a list: a sentence naming every scene would grow with the selection. The
    // per-scene answers are the run's own units. goneQualityProfile names the chosen profile that the
    // instance no longer has, where an add of the run was refused for it. The counts do not say that.
    internal static string SummaryOf(
        SceneBatchRun run, SceneBatchVerb verb, string? goneQualityProfile = null)
    {
        ArgumentNullException.ThrowIfNull(run);

        var ending = run.Counts.Ending;
        var skipped = (run.Counts.Skipped, "skipped");
        var failed = (run.Failed, "failed");

        if (verb == SceneBatchVerb.Search && run.Applied > 0)
        {
            return SummaryCounts.SearchStarted(
                    CountedNoun.Scene.Counted(run.Applied),
                    run.CancelledBehindASearch ? RunEnding.Reached : ending,
                    skipped,
                    failed,
                    (run.Unconfirmed, SummaryCounts.NotConfirmed))
                + (run.CancelledBehindASearch ? " " + SummaryCounts.CancelledBehindASearch : string.Empty);
        }

        if (run.CancelledBehindASearch)
        {
            return SummaryCounts.CancelledBehindASearch;
        }

        if (run.Unconfirmed > 0)
        {
            return SummaryCounts.WithOthers(SummaryCounts.SearchNotConfirmed, ending, skipped, failed);
        }

        // No refusal a search meets is an already state, so its line never states that figure.
        var (past, state) = verb switch
        {
            SceneBatchVerb.Add => ("added", "in Whisparr"),
            SceneBatchVerb.Monitor => ("monitored", "monitored"),
            SceneBatchVerb.Unmonitor => ("unmonitored", "unmonitored"),
            SceneBatchVerb.Search => ("searched", "searched"),
            SceneBatchVerb.Exclude => ("excluded", "excluded"),
            SceneBatchVerb.RemoveExclusion => ("removed from the exclusion list", "not excluded"),
            _ => throw new ArgumentOutOfRangeException(
                nameof(verb), verb, "This verb has no summary words written down for it."),
        };

        return SummaryCounts.Outcome(
                past,
                CountedNoun.Scene,
                run.Applied,
                ending,
                (run.AlreadyInThatState, "already " + state),
                skipped,
                failed)
            + (goneQualityProfile is null
                ? string.Empty
                : " " + RunRefusal.SentenceFor(
                    new Refusal(MonitorRefusalKind.ChosenQualityProfileGone, goneQualityProfile)));
    }

    // Every member is named, so a refusal kind added without an arm throws rather than arriving
    // under whichever count a fallthrough chose.
    // A scene already in the asked-for state needed nothing, so it succeeded and is counted apart: an
    // add the instance already holds, a monitor or an unmonitor of a scene already in that state, an
    // exclude the list already names, and a remove exclusion the list does not name. Any other refusal
    // taken before contacting the instance is a skip. Only an answer from the instance, or a request
    // that produced none, is a failure.
    internal static (JobUnitOutcome Unit, bool AlreadyInThatState) OutcomeOf(SceneRefusalKind refusal)
        => refusal switch
        {
            SceneRefusalKind.None => (JobUnitOutcome.Succeeded, false),
            SceneRefusalKind.WhisparrAlreadyHoldsThisScene
                or SceneRefusalKind.SceneIsAlreadyExcluded
                or SceneRefusalKind.SceneIsNotExcluded
                or SceneRefusalKind.SceneIsAlreadyInThatState => (JobUnitOutcome.Succeeded, true),
            SceneRefusalKind.DidNotReachWhisparr
                or SceneRefusalKind.InstanceRefused
                or SceneRefusalKind.AnswerTooLargeToRead => (JobUnitOutcome.Failed, false),
            SceneRefusalKind.NoInstanceConnected
                or SceneRefusalKind.CallerMayNotReachThisScene
                or SceneRefusalKind.NoIdentityInThisNamespace
                or SceneRefusalKind.SeveralIdentitiesInThisNamespace
                or SceneRefusalKind.InstanceOffersNoQualityProfile
                or SceneRefusalKind.InstanceOffersNoRootFolder
                or SceneRefusalKind.NoAgreedRootForThisEntity
                or SceneRefusalKind.NoRootFolderInThisLibraryPath
                or SceneRefusalKind.ChosenQualityProfileGone
                or SceneRefusalKind.WhisparrHasNoEntryForScene
                or SceneRefusalKind.WhisparrIsNotMonitoringThisScene
                or SceneRefusalKind.SceneIsExcluded => (JobUnitOutcome.Skipped, false),
            _ => throw new ArgumentOutOfRangeException(
                nameof(refusal), refusal, "This refusal kind has no count written down for it."),
        };
}
