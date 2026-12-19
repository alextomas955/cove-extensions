using System.Globalization;
using Cove.Core.Interfaces;
using Microsoft.Extensions.DependencyInjection;
using WhisparrSync.Contracts;

namespace WhisparrSync.Scene;

internal enum SceneBatchRunOutcome
{
    Completed,

    NothingToDo,

    // A stop part way. What was applied before it stands.
    Cancelled,
}

// Counts only: a member listing the identifiers would grow with the selection.
internal sealed record SceneBatchRun(
    SceneBatchRunOutcome Outcome, int Applied, int AlreadyInThatState, int Refused);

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
        var refused = 0;

        var completed = await SelectionRun.RunAsync(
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
                        default:
                            refused++;
                            break;
                    }

                    return UnitOutcomeFor(refusal);
                },
                progress,
                ct)
            .ConfigureAwait(false);

        return new SceneBatchRun(
            completed ? SceneBatchRunOutcome.Completed : SceneBatchRunOutcome.Cancelled,
            applied,
            alreadyInThatState,
            refused);
    }

    // Counts, never a list: a sentence naming every scene would grow with the selection. The
    // per-scene answers are the run's own units.
    internal static string SummaryOf(SceneBatchRun run)
    {
        ArgumentNullException.ThrowIfNull(run);

        if (run.Outcome == SceneBatchRunOutcome.NothingToDo)
        {
            return "Nothing was selected, so nothing was done.";
        }

        var ending = run.Outcome == SceneBatchRunOutcome.Cancelled ? ", then stopped" : string.Empty;

        return string.Create(
            CultureInfo.InvariantCulture,
            $"{run.Applied} changed, {run.AlreadyInThatState} already done, "
                + $"{run.Refused} not changed{ending}.");
    }

    internal static SceneBatchRun Untaken { get; } =
        new(SceneBatchRunOutcome.NothingToDo, 0, 0, 0);

    private enum SceneBatchTally
    {
        Applied,
        AlreadyInThatState,
        Refused,
    }

    // Every member is named, so a refusal kind added without an arm throws rather than arriving
    // under whichever count a fallthrough chose.
    // Three outcomes are neither applied nor refused: an add the instance already holds, an exclude
    // the list already names, and a remove exclusion the list does not name. An instance holding no
    // entry, one it is not monitoring, or one it excludes, is refused: the verb was not applied.
    private static SceneBatchTally TallyFor(SceneRefusalKind refusal)
        => refusal switch
        {
            SceneRefusalKind.None => SceneBatchTally.Applied,
            SceneRefusalKind.WhisparrAlreadyHoldsThisScene
                or SceneRefusalKind.SceneIsAlreadyExcluded
                or SceneRefusalKind.SceneIsNotExcluded => SceneBatchTally.AlreadyInThatState,
            SceneRefusalKind.NoInstanceConnected
                or SceneRefusalKind.CallerMayNotReachThisScene
                or SceneRefusalKind.NoIdentityInThisNamespace
                or SceneRefusalKind.SeveralIdentitiesInThisNamespace
                or SceneRefusalKind.DidNotReachWhisparr
                or SceneRefusalKind.InstanceRefused
                or SceneRefusalKind.InstanceOffersNoQualityProfile
                or SceneRefusalKind.InstanceOffersNoRootFolder
                or SceneRefusalKind.NoAgreedRootForThisEntity
                or SceneRefusalKind.WhisparrHasNoEntryForScene
                or SceneRefusalKind.WhisparrIsNotMonitoringThisScene
                or SceneRefusalKind.SceneIsExcluded => SceneBatchTally.Refused,
            _ => throw new ArgumentOutOfRangeException(
                nameof(refusal), refusal, "This refusal kind has no count written down for it."),
        };

    // A refusal taken before contacting the instance is a skip. Only an answer from the instance, or
    // a request that produced none, is a failure.
    private static JobUnitOutcome UnitOutcomeFor(SceneRefusalKind refusal)
        => refusal switch
        {
            SceneRefusalKind.None => JobUnitOutcome.Succeeded,
            SceneRefusalKind.DidNotReachWhisparr
                or SceneRefusalKind.InstanceRefused => JobUnitOutcome.Failed,
            SceneRefusalKind.NoInstanceConnected
                or SceneRefusalKind.CallerMayNotReachThisScene
                or SceneRefusalKind.NoIdentityInThisNamespace
                or SceneRefusalKind.SeveralIdentitiesInThisNamespace
                or SceneRefusalKind.InstanceOffersNoQualityProfile
                or SceneRefusalKind.InstanceOffersNoRootFolder
                or SceneRefusalKind.NoAgreedRootForThisEntity
                or SceneRefusalKind.WhisparrAlreadyHoldsThisScene
                or SceneRefusalKind.WhisparrHasNoEntryForScene
                or SceneRefusalKind.WhisparrIsNotMonitoringThisScene
                or SceneRefusalKind.SceneIsExcluded
                or SceneRefusalKind.SceneIsAlreadyExcluded
                or SceneRefusalKind.SceneIsNotExcluded => JobUnitOutcome.Skipped,
            _ => throw new ArgumentOutOfRangeException(
                nameof(refusal), refusal, "This refusal kind has no unit outcome written down for it."),
        };
}
