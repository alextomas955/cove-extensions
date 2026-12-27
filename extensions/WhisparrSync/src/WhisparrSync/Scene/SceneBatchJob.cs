using System.Diagnostics;
using Cove.Core.Auth;
using Cove.Core.Entities;
using Cove.Core.Interfaces;
using WhisparrSync.Connection;
using WhisparrSync.Contracts;
using WhisparrSync.Jobs;
using WhisparrSync.Refusals;

using CoreJobProgress = Cove.Core.Interfaces.IJobProgress;

namespace WhisparrSync.Scene;

// Caller is the account that pressed the control, and null where the request carried none.
internal sealed record SceneBatch(SceneBatchVerb Verb, int[] CoveIds)
{
    internal required CovePrincipal? Caller { get; init; }
}

// What acting on one scene answered. SearchUnconfirmed is a search Whisparr took that the read after
// it did not confirm, which is neither a refusal nor a search known to be running.
internal readonly record struct SceneBatchActed(RefusalKind Refusal, bool SearchUnconfirmed = false)
{
    public static implicit operator SceneBatchActed(RefusalKind refusal) => new(refusal);

    internal static SceneBatchActed From(SceneBatchVerb verb, SceneActionResult answered)
        => new(
            answered.Refusal.Kind,
            verb is SceneBatchVerb.Search
                && answered is { Refusal.Kind: RefusalKind.None, SearchIsWithWhisparr: false });

    public override string ToString()
        => SearchUnconfirmed ? "SearchNotConfirmed" : Refusal.ToString();
}

// Counts only: a member listing the identifiers would grow with the selection.
// AlreadyInThatState is part of the succeeded scenes, which needed nothing. Refused and
// SearchesNotConfirmed are part of the failed ones. Of the other failed ones Whisparr did not say what
// it did.
internal sealed record SceneBatchRun(
    SelectionCounts Counts, int AlreadyInThatState = 0, int Refused = 0, int SearchesNotConfirmed = 0)
{
    internal bool CancelledBehindASearch { get; init; }

    internal int Applied => Counts.Succeeded - AlreadyInThatState;

    internal int NotConfirmed => Counts.Failed - Refused - SearchesNotConfirmed;

    internal bool EverySceneFailed => Counts.EveryOneFailed && SearchesNotConfirmed == 0;
}

/// <summary>Runs one action on a selection of scenes.</summary>
internal sealed class SceneBatchJob(
    SetupRecheck setup,
    SelectionRun selection,
    WhisparrTargets targets,
    SceneReader scenes,
    SceneActions actions)
{
    public const string JobId = "scene-batch";

    private readonly NotAddedReasons _notAdded = new();

    // Resolved on the first scene, and kept for the rest.
    private WhisparrTarget? _target;

    // Read on the first scene, and kept for the rest.
    private SceneSelectionReading? _reading;

    private int _alreadyInThatState;

    private int _refused;

    private int _searchesNotConfirmed;

    private bool _cancelledBehindASearch;

    internal async Task RunAsync(SceneBatch batch, CoreJobProgress progress, CancellationToken ct)
    {
        var checkedAddress = await setup.RequireAsync(progress, ct).ConfigureAwait(false);

        var counts = await selection.RunAsync(
                new Selection<SceneBatchActed>
                {
                    Ids = batch.CoveIds,
                    EntityKind = EntityKinds.Video,
                    ReadPermission = Permissions.VideosRead,
                    Caller = batch.Caller,
                    Act = (coveId, sceneCt) => ActOnOneAsync(batch, checkedAddress, coveId, sceneCt),
                    Unreached = RefusalKind.CallerMayNotReachThisEntity,
                    Settle = Settle,
                },
                progress,
                ct)
            .ConfigureAwait(false);
        var run = new SceneBatchRun(counts, _alreadyInThatState, _refused, _searchesNotConfirmed)
        {
            CancelledBehindASearch = _cancelledBehindASearch,
        };

        new RunReport(_notAdded.After(SummaryOf(run, batch.Verb)), counts.Ending)
        {
            NothingWorked = run.EverySceneFailed,
        }.End(progress, ct);
    }

    private JobUnitOutcome Settle(SceneBatchActed acted)
    {
        if (acted.SearchUnconfirmed)
        {
            _searchesNotConfirmed++;
            return JobUnitOutcome.Failed;
        }

        var outcome = RefusedUnit.OutcomeOf(acted.Refusal);
        _alreadyInThatState +=
            outcome is JobUnitOutcome.Succeeded && acted.Refusal is not RefusalKind.None ? 1 : 0;
        _refused += acted.Refusal is RefusalKind.InstanceRefused ? 1 : 0;
        return outcome;
    }

    // A refusal is answered per scene and the run carries on.
    private async Task<SceneBatchActed?> ActOnOneAsync(
        SceneBatch batch, string? checkedAddress, int coveId, CancellationToken ct)
    {
        _target ??= await targets.ResolveForRunAsync(checkedAddress, ct).ConfigureAwait(false);
        if (_target is not { } target)
        {
            return RefusalKind.NotConfigured;
        }

        target.Unanswered.ThrowIfStopped();

        var reading = _reading ?? await ReadOnceAsync(batch, target, ct).ConfigureAwait(false);
        if (batch.Verb is SceneBatchVerb.Exclude && reading.Held is null)
        {
            // Not kept, so the next scene asks again until Whisparr counts as stopped.
            return RefusalKind.DidNotReachWhisparr;
        }

        _reading = reading;

        try
        {
            var acted = await actions.ActAsync(batch.Verb, coveId, target, reading, ct).ConfigureAwait(false);
            _notAdded.Note(acted.Refusal);
            return SceneBatchActed.From(batch.Verb, acted);
        }
        catch (SearchCancelledException)
        {
            _cancelledBehindASearch = true;
            throw;
        }
    }

    private async Task<SceneSelectionReading> ReadOnceAsync(
        SceneBatch batch, WhisparrTarget target, CancellationToken ct)
        => batch.Verb switch
        {
            SceneBatchVerb.Add or SceneBatchVerb.Monitor or SceneBatchVerb.Search
                => new(Exclusions: await scenes.ReadSelectionExclusionsAsync(batch.CoveIds, target, ct)
                    .ConfigureAwait(false)),
            SceneBatchVerb.Exclude
                => new(Held: await scenes.ReadSelectionHeldAsync(batch.CoveIds, target, ct).ConfigureAwait(false)),
            SceneBatchVerb.Unmonitor or SceneBatchVerb.RemoveExclusion => new(),
            _ => throw new UnreachableException(),
        };

    // Counts, never a list: a sentence naming every scene would grow with the selection. The
    // per-scene answers are the run's own units.
    internal static string SummaryOf(SceneBatchRun run, SceneBatchVerb verb)
    {
        var ending = run.CancelledBehindASearch ? RunEnding.Reached : run.Counts.Ending;
        var skipped = (run.Counts.Skipped, "skipped");
        var refused = (run.Refused, SummaryCounts.RefusedByWhisparr);

        if (run.SearchesNotConfirmed > 0 || (verb == SceneBatchVerb.Search && run.Applied > 0))
        {
            var taken = run.Applied > 0
                ? SummaryCounts.SearchStarted(
                    CountedNoun.Scene.Counted(run.Applied),
                    ending,
                    skipped,
                    refused,
                    (run.NotConfirmed + run.SearchesNotConfirmed, SummaryCounts.NotConfirmed))
                : SummaryCounts.WithOthers(
                    SummaryCounts.SearchNotConfirmed,
                    ending,
                    skipped,
                    refused,
                    (run.NotConfirmed, SummaryCounts.NotConfirmed));
            return run.CancelledBehindASearch
                ? taken + " " + SummaryCounts.CancelledBehindOneMoreSearch
                : taken;
        }

        if (run.CancelledBehindASearch)
        {
            return SummaryCounts.CancelledBehindASearch;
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
            refused,
            (run.NotConfirmed, SummaryCounts.NotConfirmed));
    }
}
