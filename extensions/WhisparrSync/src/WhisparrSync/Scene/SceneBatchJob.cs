using Cove.Core.Interfaces;
using Microsoft.Extensions.DependencyInjection;
using WhisparrSync.Contracts;
using WhisparrSync.Monitoring;
using WhisparrSync.Refusals;
using WhisparrSync.Whisparr;

namespace WhisparrSync.Scene;

internal enum SceneBatchRunOutcome
{
    Completed,

    NothingToDo,

    // A stop part way. What was applied before it stands.
    Cancelled,
    // Whisparr stopped answering part way, so the scenes after it were not acted on.
    StoppedAnswering,
}

// Counts only: a member listing the identifiers would grow with the selection.
// Skipped and Failed split as the run's unit outcomes do. The host counts an already-state scene as
// succeeded, so its succeeded figure is Applied plus AlreadyInThatState.
internal sealed record SceneBatchRun(
    SceneBatchRunOutcome Outcome, int Applied, int AlreadyInThatState, int Skipped, int Failed)
{
    internal bool EverySceneFailed
        => Outcome is SceneBatchRunOutcome.Completed && Applied + AlreadyInThatState + Skipped == 0;
}

/// <summary>The scene batch job's id and the scene loop one selection's run goes through.</summary>
public static class SceneBatchJob
{
    public const string JobId = "scene-batch";

    // Deduplicated before any per-scene work: a selection can carry one video twice, and acting
    // twice issues two requests.
    // Runs as System: the job carries no principal, and Cove's per-principal filters answer an
    // anonymous reader with zero rows and no error, reporting every scene as carrying no identity.
    // So the caller's own reach is decided first, and a scene outside it is refused unsent.
    // A stop classifies as cancelled, not failed. The host stops a job by cancelling its token, so a
    // failure here would report a shutdown as a fault.
    internal static async Task<SceneBatchRun> RunAsync(
        IReadOnlyList<int> coveIds,
        IServiceScopeFactory scopes,
        SelectionRun.AllowedSelection reach,
        Func<IServiceProvider, int, CancellationToken, Task<SceneRefusalKind>> act,
        IJobProgress progress,
        CancellationToken ct)
    {
        ArgumentNullException.ThrowIfNull(coveIds);
        ArgumentNullException.ThrowIfNull(scopes);
        ArgumentNullException.ThrowIfNull(reach);
        ArgumentNullException.ThrowIfNull(act);
        ArgumentNullException.ThrowIfNull(progress);

        List<int> selected = [.. coveIds.Distinct()];
        if (selected.Count == 0)
        {
            return Untaken;
        }

        var applied = 0;
        var alreadyInThatState = 0;
        var skipped = 0;
        var failed = 0;

        SceneBatchRunOutcome outcome;
        try
        {
            outcome = await SelectionRun.RunAsync(
                    selected,
                    scopes,
                    reach,
                    act,
                    SceneRefusalKind.CallerMayNotReachThisScene,
                    (_, refusal) =>
                    {
                        switch (TallyFor(refusal))
                        {
                            case SceneBatchTally.Applied:
                                applied++;
                                break;
                            case SceneBatchTally.AlreadyInThatState:
                                alreadyInThatState++;
                                break;
                            case SceneBatchTally.Skipped:
                                skipped++;
                                break;
                            default:
                                failed++;
                                break;
                        }

                        return UnitOutcomeFor(refusal);
                    },
                    progress,
                    ct)
                .ConfigureAwait(false)
                ? SceneBatchRunOutcome.Completed
                : SceneBatchRunOutcome.Cancelled;
        }
        catch (WhisparrStoppedAnsweringException)
        {
            outcome = SceneBatchRunOutcome.StoppedAnswering;
        }

        return new SceneBatchRun(
            outcome,
            applied,
            alreadyInThatState,
            skipped,
            failed);
    }

    // Counts, never a list: a sentence naming every scene would grow with the selection. The
    // per-scene answers are the run's own units. goneChoice is why an add of the run was refused where
    // the instance no longer has a chosen value, which the counts do not say.
    internal static string SummaryOf(
        SceneBatchRun run, SceneBatchVerb verb, Refusal? goneChoice = null)
    {
        ArgumentNullException.ThrowIfNull(run);

        if (run.Outcome == SceneBatchRunOutcome.NothingToDo)
        {
            return "Nothing was selected.";
        }

        var ending = run.Outcome switch
        {
            SceneBatchRunOutcome.Cancelled => ", then stopped",
            SceneBatchRunOutcome.StoppedAnswering => ", then Whisparr stopped answering",
            _ => string.Empty,
        };

        // No refusal a search meets is an already state, so its line names none.
        var (past, state) = verb switch
        {
            SceneBatchVerb.Add => ("added", "in Whisparr"),
            SceneBatchVerb.Monitor => ("monitored", "monitored"),
            SceneBatchVerb.Unmonitor => ("unmonitored", "unmonitored"),
            SceneBatchVerb.Search => ("searched", null),
            SceneBatchVerb.Exclude => ("excluded", "excluded"),
            SceneBatchVerb.RemoveExclusion => ("removed from the exclusion list", "not excluded"),
            _ => throw new ArgumentOutOfRangeException(
                nameof(verb), verb, "This verb has no summary words written down for it."),
        };

        var applied = (run.Applied, $"{SummaryCounts.Scenes(run.Applied)} {past}");
        var skipped = (run.Skipped, "skipped");
        var failed = (run.Failed, "failed");

        var counts = state is null
            ? SummaryCounts.Figures(applied, skipped, failed)
            : SummaryCounts.Figures(
                applied, (run.AlreadyInThatState, "already " + state), skipped, failed);

        return counts + ending + "."
            + (goneChoice is { } gone ? " " + RunRefusal.SentenceFor(gone) : string.Empty);
    }

    internal static SceneBatchRun Untaken { get; } =
        new(SceneBatchRunOutcome.NothingToDo, 0, 0, 0, 0);

    private enum SceneBatchTally
    {
        Applied,
        AlreadyInThatState,
        Skipped,
        Failed,
    }

    // Every member is named, so a refusal kind added without an arm throws rather than arriving
    // under whichever count a fallthrough chose.
    // Four outcomes are neither applied nor refused: an add the instance already holds, a monitor or
    // an unmonitor of a scene already in that state, an exclude the list already names, and a remove
    // exclusion the list does not name. Every other refusal splits as UnitOutcomeFor does: one taken
    // before contacting the instance is skipped, and an answer from the instance or a request that
    // produced none is failed.
    private static SceneBatchTally TallyFor(SceneRefusalKind refusal)
        => refusal switch
        {
            SceneRefusalKind.None => SceneBatchTally.Applied,
            SceneRefusalKind.WhisparrAlreadyHoldsThisScene
                or SceneRefusalKind.SceneIsAlreadyExcluded
                or SceneRefusalKind.SceneIsNotExcluded
                or SceneRefusalKind.SceneIsAlreadyInThatState => SceneBatchTally.AlreadyInThatState,
            SceneRefusalKind.DidNotReachWhisparr
                or SceneRefusalKind.InstanceRefused
                or SceneRefusalKind.AnswerTooLargeToRead => SceneBatchTally.Failed,
            SceneRefusalKind.NoInstanceConnected
                or SceneRefusalKind.CallerMayNotReachThisScene
                or SceneRefusalKind.NoIdentityInThisNamespace
                or SceneRefusalKind.SeveralIdentitiesInThisNamespace
                or SceneRefusalKind.InstanceOffersNoQualityProfile
                or SceneRefusalKind.InstanceOffersNoRootFolder
                or SceneRefusalKind.NoAgreedRootForThisEntity
                or SceneRefusalKind.NoRootFolderInThisLibraryPath
                or SceneRefusalKind.ChosenQualityProfileGone
                or SceneRefusalKind.ChosenRootFolderGone
                or SceneRefusalKind.WhisparrHasNoEntryForScene
                or SceneRefusalKind.WhisparrIsNotMonitoringThisScene
                or SceneRefusalKind.SceneIsExcluded => SceneBatchTally.Skipped,
            _ => throw new ArgumentOutOfRangeException(
                nameof(refusal), refusal, "This refusal kind has no count written down for it."),
        };

    // A scene already in the asked-for state needed nothing, so it succeeded and is not passed over.
    // Any other refusal taken before contacting the instance is a skip. Only an answer from the
    // instance, or a request that produced none, is a failure.
    private static JobUnitOutcome UnitOutcomeFor(SceneRefusalKind refusal)
        => refusal switch
        {
            SceneRefusalKind.None
                or SceneRefusalKind.WhisparrAlreadyHoldsThisScene
                or SceneRefusalKind.SceneIsAlreadyExcluded
                or SceneRefusalKind.SceneIsNotExcluded
                or SceneRefusalKind.SceneIsAlreadyInThatState => JobUnitOutcome.Succeeded,
            SceneRefusalKind.DidNotReachWhisparr
                or SceneRefusalKind.InstanceRefused
                or SceneRefusalKind.AnswerTooLargeToRead => JobUnitOutcome.Failed,
            SceneRefusalKind.NoInstanceConnected
                or SceneRefusalKind.CallerMayNotReachThisScene
                or SceneRefusalKind.NoIdentityInThisNamespace
                or SceneRefusalKind.SeveralIdentitiesInThisNamespace
                or SceneRefusalKind.InstanceOffersNoQualityProfile
                or SceneRefusalKind.InstanceOffersNoRootFolder
                or SceneRefusalKind.NoAgreedRootForThisEntity
                or SceneRefusalKind.NoRootFolderInThisLibraryPath
                or SceneRefusalKind.ChosenQualityProfileGone
                or SceneRefusalKind.ChosenRootFolderGone
                or SceneRefusalKind.WhisparrHasNoEntryForScene
                or SceneRefusalKind.WhisparrIsNotMonitoringThisScene
                or SceneRefusalKind.SceneIsExcluded => JobUnitOutcome.Skipped,
            _ => throw new ArgumentOutOfRangeException(
                nameof(refusal), refusal, "This refusal kind has no unit outcome written down for it."),
        };
}
