using System.Globalization;
using Cove.Core.Interfaces;
using Cove.Extensions.Shared;
using Microsoft.Extensions.DependencyInjection;
using WhisparrSync.Contracts;
using WhisparrSync.Monitoring;
using WhisparrSync.Whisparr;

namespace WhisparrSync.Missing;

/// <summary>Which scenes one enqueued selection is about, and what to do with them.</summary>
public sealed record MissingBulkBatch(
    WhisparrEntityKind Kind,
    int CoveId,
    IReadOnlyList<string> ProviderSceneIds,
    MissingBulkVerb Verb);

internal enum MissingBulkRunOutcome
{
    Completed,

    NothingToMark,

    // Every scene the run offered failed, so nothing was marked and the run is not a completion.
    EverySceneFailed,

    // The run was refused before its first scene, so it offered none.
    NotStarted,

    // A stop part way. What was marked before it stays marked.
    Cancelled,

    // The whole-catalogue run could not derive its set whole, so it offered nothing.
    ScenesNotRead,

    // Whisparr stopped answering part way, so the scenes after it were not offered.
    StoppedAnswering,
}

// How one run marks its scenes. Mark is null where the run cannot start, and Refusal says why. Beside
// a Mark, Refusal says why a scene the instance holds no row for cannot be added.
internal sealed record SceneMarking(
    Func<string, CancellationToken, Task<SceneRegistration>>? Mark,
    MonitorRefusalKind Refusal = MonitorRefusalKind.None)
{
    internal static SceneMarking NotStarted(MonitorRefusalKind refusal) => new(null, refusal);
}

// Counts only: a member listing the identifiers would grow with the selection. NotHeld counts the
// scenes with no row that were sent nothing, and Refusal is why the run could not add them.
internal sealed record MissingBulkRun(
    MissingBulkRunOutcome Outcome,
    int Marked = 0,
    int AlreadyHeld = 0,
    int Refused = 0,
    int Excluded = 0,
    int Unanswered = 0,
    int NotHeld = 0,
    MonitorRefusalKind Refusal = MonitorRefusalKind.None)
{
    // A scene with no row is a failure only where the run was to add it.
    internal int NotAdded => Refusal is MonitorRefusalKind.None ? 0 : NotHeld;

    internal int Failed => Refused + Unanswered + NotAdded;

    internal static MissingBulkRun NotStarted(MonitorRefusalKind refusal)
        => new(MissingBulkRunOutcome.NotStarted, Refusal: refusal);
}

// The counts one marking run keeps and the rule that reads its outcome off them, shared by the
// selection run and the whole-catalogue run because both report through one result type.
internal sealed class MissingBulkTally(MonitorRefusalKind addRefusal)
{
    private readonly RegistrationTally _counts = new();
    private int _offered;

    internal async Task<JobUnitOutcome> OfferAsync(
        string providerSceneId,
        Func<string, CancellationToken, Task<SceneRegistration>> mark,
        CancellationToken ct)
    {
        _offered++;

        var registration = await mark(providerSceneId, ct).ConfigureAwait(false);
        _counts.Record(registration);

        // A scene with no row is a failure only where the run was to add it.
        return registration is SceneRegistration.NotHeld && addRefusal is not MonitorRefusalKind.None
            ? JobUnitOutcome.Failed
            : SyncLibraryPlanner.OutcomeFor(registration);
    }

    internal MissingBulkRun StoppedAs(MissingBulkRunOutcome outcome)
        => new(
            outcome,
            _counts.Registered,
            _counts.AlreadyHeld,
            _counts.Refused,
            _counts.Excluded,
            _counts.Unanswered,
            _counts.NotHeld,
            addRefusal);

    internal MissingBulkRun Finished()
    {
        var run = StoppedAs(MissingBulkRunOutcome.Completed);
        return run.Failed == _offered
            ? run with { Outcome = MissingBulkRunOutcome.EverySceneFailed }
            : run;
    }
}

/// <summary>The bulk marking job's id and the scene loop one selection's run goes through.</summary>
public static class MissingBulkJob
{
    public const string JobId = "missing-bulk";

    // Runs as System: the job carries no principal, and Cove's per-principal filters answer an
    // anonymous reader with zero rows and no error.
    // A stop classifies as cancelled, not failed: what was already marked is in the instance's
    // catalogue and there is nothing to undo.
    internal static Task<MissingBulkRun> RunAsync(
        MissingBulkBatch batch,
        IServiceScopeFactory scopes,
        Func<IServiceProvider, CancellationToken, Task<SceneMarking>> aiming,
        IJobProgress progress,
        CancellationToken ct)
    {
        ArgumentNullException.ThrowIfNull(batch);
        ArgumentNullException.ThrowIfNull(scopes);
        ArgumentNullException.ThrowIfNull(aiming);

        return RunAsSystem.RunInSystemScopeAsync(scopes, async services =>
        {
            var marking = await aiming(services, ct).ConfigureAwait(false);
            return await MarkAsync(batch.ProviderSceneIds, marking, progress, ct).ConfigureAwait(false);
        });
    }

    // Counts, never a list of scenes: the sentence must not grow with the selection.
    /// <summary>The one line the run reports, naming the verb it carried out.</summary>
    internal static string SummaryOf(MissingBulkRun run, MissingBulkVerb verb)
    {
        ArgumentNullException.ThrowIfNull(run);

        var did = verb == MissingBulkVerb.Monitor ? "monitored" : "unmonitored";

        if (run.Outcome == MissingBulkRunOutcome.NothingToMark)
        {
            return $"Nothing was {did}. Cove found no scene to send to Whisparr.";
        }

        var ending = run.Outcome switch
        {
            MissingBulkRunOutcome.Cancelled => ", then stopped",
            MissingBulkRunOutcome.StoppedAnswering => ", then Whisparr stopped answering",
            _ => string.Empty,
        };

        if (run.Outcome == MissingBulkRunOutcome.ScenesNotRead)
        {
            return $"Nothing was {did}. Cove could not read the list of missing scenes.";
        }

        var everySceneFailed = run.Outcome == MissingBulkRunOutcome.EverySceneFailed;
        if (run.Outcome == MissingBulkRunOutcome.NotStarted
            || (everySceneFailed && run.NotAdded == run.Failed))
        {
            return $"Nothing was {did}. {RunRefusal.SentenceFor(run.Refusal)}";
        }

        if (everySceneFailed && run.Refused == run.Failed)
        {
            return string.Create(
                CultureInfo.InvariantCulture,
                $"Nothing was {did}. Whisparr refused all {run.Refused} {SummaryCounts.Scenes(run.Refused)}.");
        }

        var notHeld = run.NotHeld - run.NotAdded;
        if (run.Outcome == MissingBulkRunOutcome.Completed
            && notHeld > 0
            && run is { Marked: 0, AlreadyHeld: 0, Excluded: 0, Failed: 0 })
        {
            return $"Nothing was {did}. Whisparr does not have the selected scenes.";
        }

        return SummaryCounts.Figures(
                (run.Marked, $"{SummaryCounts.Scenes(run.Marked)} {did}"),
                (run.AlreadyHeld, $"already {did}"),
                (run.Excluded, "excluded in Whisparr"),
                (notHeld, "not in Whisparr"),
                (run.Refused + run.NotAdded, "failed"),
                (run.Unanswered, SummaryCounts.NoAnswer))
            + ending + "."
            + (run.NotAdded > 0 ? " " + RunRefusal.SentenceFor(run.Refusal) : string.Empty);
    }

    // Repeats are dropped before any request: a page's selection can carry one identifier twice,
    // and offering it twice issues two adds.
    //
    // progress is null where the marking is one step of a run that reports units of its own. The host
    // takes one declared count, before the first unit.
    internal static async Task<MissingBulkRun> MarkAsync(
        IReadOnlyList<string> providerSceneIds,
        SceneMarking marking,
        IJobProgress? progress,
        CancellationToken ct)
    {
        if (marking.Mark is not { } mark)
        {
            return MissingBulkRun.NotStarted(marking.Refusal);
        }

        List<string> scenes = [.. providerSceneIds.Distinct(StringComparer.Ordinal)];
        if (scenes.Count == 0)
        {
            return Untaken;
        }

        var tally = new MissingBulkTally(marking.Refusal);

        try
        {
            progress?.DeclareUnitCount(scenes.Count);
            foreach (var providerSceneId in scenes)
            {
                ct.ThrowIfCancellationRequested();
                using var unit = progress?.StartUnit(providerSceneId);
                var outcome = await tally.OfferAsync(providerSceneId, mark, ct).ConfigureAwait(false);
                unit?.Complete(outcome);
            }
        }
        catch (OperationCanceledException) when (ct.IsCancellationRequested)
        {
            return tally.StoppedAs(MissingBulkRunOutcome.Cancelled);
        }
        catch (WhisparrStoppedAnsweringException)
        {
            return tally.StoppedAs(MissingBulkRunOutcome.StoppedAnswering);
        }

        return tally.Finished();
    }

    internal static MissingBulkRun Untaken { get; } =
        new(MissingBulkRunOutcome.NothingToMark);
}
