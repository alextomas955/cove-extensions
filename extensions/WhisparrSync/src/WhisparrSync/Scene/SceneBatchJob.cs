using System.Diagnostics;
using Cove.Core.Auth;
using Cove.Core.Entities;
using Cove.Core.Interfaces;
using WhisparrSync.Connection;
using WhisparrSync.Contracts;
using WhisparrSync.Jobs;
using WhisparrSync.Linking;
using WhisparrSync.Refusals;

using CoreJobProgress = Cove.Core.Interfaces.IJobProgress;

namespace WhisparrSync.Scene;

// Caller is the account that pressed the control, and null where the request carried none.
internal sealed record SceneBatch(SceneBatchVerb Verb, int[] CoveIds)
{
    internal required CovePrincipal? Caller { get; init; }
}

internal static class SceneBatchVerbs
{
    /// <summary>Whether Whisparr can start to download because of it.</summary>
    internal static bool IsSearch(this SceneBatchVerb verb)
        => verb is SceneBatchVerb.Search or SceneBatchVerb.SearchBetterFiles;
}

// StillMonitored is a scene whose exclusion was removed while Whisparr monitors it.
internal readonly record struct SceneBatchActed(RefusalKind Refusal, bool StillMonitored = false)
{
    public static implicit operator SceneBatchActed(RefusalKind refusal) => new(refusal);

    public override string ToString() => StillMonitored ? nameof(StillMonitored) : Refusal.ToString();
}

// AlreadyInThatState is part of the succeeded scenes, which needed nothing. Refused is part of the
// failed ones. Of the other failed ones Whisparr did not say what it did.
internal sealed record SceneBatchRun(SelectionCounts Counts, int AlreadyInThatState = 0, int Refused = 0)
{
    internal bool CancelledBehindASearch { get; init; }

    internal int StillMonitored { get; init; }

    internal string Skipped { get; init; } = "skipped";

    internal bool SkipsAMovie { get; init; }

    internal int Applied => Counts.Succeeded - AlreadyInThatState;

    internal int NotConfirmed => Counts.Failed - Refused;
}

internal sealed class SceneBatchJob(
    SetupRecheck setup,
    SelectionRun selection,
    WhisparrTargets targets,
    SceneReader scenes,
    SceneActions actions,
    SceneBatchLinking linking)
{
    public const string JobId = "scene-batch";

    private readonly NotAddedReasons _notAdded = new();

    private readonly SkippedReasons _skipped = new();

    // Resolved on the first scene, and kept for the rest.
    private WhisparrTarget? _target;

    // Read on the first scene, and kept for the rest.
    private SceneSelectionReading? _reading;

    private int _alreadyInThatState;

    private int _refused;

    private int _stillMonitored;

    private bool _cancelledBehindASearch;

    private int _added;

    private SceneSyncProgress? _synced;

    internal async Task RunAsync(SceneBatch batch, CoreJobProgress progress, CancellationToken ct)
    {
        var checkedAddress = batch.Verb.IsSearch()
            ? await setup.RequireForSearchAsync(batch.Caller, progress, ct).ConfigureAwait(false)
            : await setup.RequireAsync(progress, ct).ConfigureAwait(false);

        var counts = await selection.RunAsync(
                new Selection<SceneBatchActed>
                {
                    Ids = batch.CoveIds,
                    EntityKind = EntityKinds.Video,
                    ReadPermission = Permissions.VideosRead,
                    Caller = batch.Caller,
                    Starting = (allowed, _) =>
                    {
                        if (batch.Verb is SceneBatchVerb.Sync)
                        {
                            _synced = new SceneSyncProgress(progress, allowed.Length);
                            _synced.Report();
                        }

                        return Task.CompletedTask;
                    },
                    Act = (coveId, sceneCt) => ActOnOneAsync(batch, checkedAddress, coveId, sceneCt),
                    Unreached = RefusalKind.CallerMayNotReachThisEntity,
                    Settle = Settle,
                    UnitsAfter = batch.Verb is SceneBatchVerb.Sync ? 1 : 0,
                },
                progress,
                ct)
            .ConfigureAwait(false);
        if (batch.Verb is SceneBatchVerb.Sync)
        {
            await LinkAndReportAsync(counts, progress, ct).ConfigureAwait(false);
            return;
        }

        var run = new SceneBatchRun(counts, _alreadyInThatState, _refused)
        {
            CancelledBehindASearch = _cancelledBehindASearch,
            StillMonitored = _stillMonitored,
            Skipped = _skipped.Words(_target?.Source),
            SkipsAMovie = _skipped.NamesAMovie,
        };

        new RunReport(_notAdded.After(SummaryOf(run, batch.Verb)), counts.Ending)
        {
            NothingWorked = counts.EveryOneFailed,
        }.End(progress, ct);
    }

    private async Task LinkAndReportAsync(SelectionCounts counts, CoreJobProgress progress, CancellationToken ct)
    {
        if (counts.Ending is RunEnding.Reached)
        {
            await linking.LinkAsync(_target, _synced, progress, ct).ConfigureAwait(false);
        }

        var summary = new SyncSummary(
            counts.Ending is RunEnding.Reached ? linking.Linked.Ending : counts.Ending, _added, linking.Linked)
        {
            Skipped = (counts.Skipped, _skipped.Words(_target?.Source)),
            Refused = _refused,
            NotConfirmed = counts.Failed - _refused,
            NotAddedBecause = _notAdded.All,
            NotLinkedBecause = linking.NotLinkedBecause,
        };
        if (counts.Ending is RunEnding.Reached)
        {
            RunReport.ReportLinking(progress, summary.Outcome);
        }

        new RunReport(summary.ToString(), summary.Ending)
        {
            NothingWorked = counts.EveryOneFailed,
        }.End(progress, ct);
    }

    private JobUnitOutcome Settle(SceneBatchActed acted)
    {
        var outcome = RefusedUnit.OutcomeOf(acted.Refusal);
        _alreadyInThatState +=
            outcome is JobUnitOutcome.Succeeded && acted.Refusal is not RefusalKind.None ? 1 : 0;
        _refused += acted.Refusal is RefusalKind.InstanceRefused ? 1 : 0;
        _stillMonitored += acted.StillMonitored ? 1 : 0;
        if (outcome is JobUnitOutcome.Skipped)
        {
            _skipped.Note(acted.Refusal);
        }

        return outcome;
    }

    private async Task<SceneBatchActed?> ActOnOneAsync(
        SceneBatch batch, string? checkedAddress, int coveId, CancellationToken ct)
    {
        _synced?.Report();
        _target ??= await targets.ResolveForRunAsync(checkedAddress, ct).ConfigureAwait(false);
        if (_target is not { } target)
        {
            return RefusalKind.NotConfigured;
        }

        target.Unanswered.ThrowIfStopped();

        var reading = _reading ?? await ReadOnceAsync(batch, target, ct).ConfigureAwait(false);
        if ((batch.Verb, reading) is (SceneBatchVerb.RemoveExclusion, { Held: null })
            or (SceneBatchVerb.SearchBetterFiles, { Profiles: null }))
        {
            // Not kept, so the next scene asks again until Whisparr counts as stopped.
            return RefusalKind.DidNotReachWhisparr;
        }

        _reading = reading;

        try
        {
            var acted = await actions.ActAsync(batch.Verb, coveId, target, reading, ct).ConfigureAwait(false);
            _notAdded.Note(acted.Refusal);
            if (batch.Verb is SceneBatchVerb.Sync)
            {
                return NoteAdd(coveId, acted.Refusal.Kind);
            }

            return new SceneBatchActed(acted.Refusal.Kind, acted.StillMonitored);
        }
        catch (SearchCancelledException)
        {
            _cancelledBehindASearch = true;
            throw;
        }
    }

    // A scene that Whisparr has already goes on to the files like an added one.
    private SceneBatchActed NoteAdd(int coveId, RefusalKind refusal)
    {
        if (refusal is not (RefusalKind.None or RefusalKind.WhisparrAlreadyHoldsThisScene))
        {
            _synced?.Without(1);
            return refusal;
        }

        _added += refusal is RefusalKind.None ? 1 : 0;
        linking.Take(coveId);
        _synced?.Added(fileFollows: true);
        return RefusalKind.None;
    }

    private async Task<SceneSelectionReading> ReadOnceAsync(
        SceneBatch batch, WhisparrTarget target, CancellationToken ct)
        => batch.Verb switch
        {
            SceneBatchVerb.Sync or SceneBatchVerb.Monitor or SceneBatchVerb.Search
                => new(Exclusions: await scenes.ReadSelectionExclusionsAsync(batch.CoveIds, target, ct)
                    .ConfigureAwait(false)),
            SceneBatchVerb.SearchBetterFiles => await ReadForBetterFilesAsync(batch, target, ct).ConfigureAwait(false),
            SceneBatchVerb.RemoveExclusion
                => new(Held: await scenes.ReadSelectionHeldAsync(batch.CoveIds, target, ct).ConfigureAwait(false)),
            SceneBatchVerb.Unmonitor or SceneBatchVerb.Exclude => new(),
            _ => throw new UnreachableException(),
        };

    // The exclusion list can be long, so it is read only where the run can go on.
    private async Task<SceneSelectionReading> ReadForBetterFilesAsync(
        SceneBatch batch, WhisparrTarget target, CancellationToken ct)
        => target.CountedWhereRead(await target.Instance.ReadQualityProfilesAsync(ct).ConfigureAwait(false)).Value
            is { } profiles
                ? new(
                    Exclusions: await scenes.ReadSelectionExclusionsAsync(batch.CoveIds, target, ct)
                        .ConfigureAwait(false),
                    Profiles: profiles)
                : new();

    internal static string SummaryOf(SceneBatchRun run, SceneBatchVerb verb)
        => SummaryCounts.WithWhereTheReasonIs(CountsLineOf(run, verb), run.Refused, run.Counts.Ending)
            + SummaryCounts.StillMonitored(run.StillMonitored);

    private static string CountsLineOf(SceneBatchRun run, SceneBatchVerb verb)
    {
        var ending = run.CancelledBehindASearch ? RunEnding.Reached : run.Counts.Ending;
        var skipped = (run.Counts.Skipped, run.Skipped);
        var refused = (run.Refused, SummaryCounts.RefusedByWhisparr);

        // A plain search meets no already state, so its line never states that figure.
        var (past, inThatState) = verb switch
        {
            SceneBatchVerb.Monitor => ("monitored", "already monitored"),
            SceneBatchVerb.Unmonitor => ("unmonitored", "already unmonitored"),
            SceneBatchVerb.Search => ("searched", "already searched"),
            SceneBatchVerb.SearchBetterFiles => ("searched", "already at the wanted quality"),
            SceneBatchVerb.Exclude => ("excluded", "already excluded"),
            SceneBatchVerb.RemoveExclusion => (
                "removed from the exclusion list", SummaryCounts.NotExcluded(run.AlreadyInThatState)),
            SceneBatchVerb.Sync => throw new ArgumentException("SyncSummary words this verb.", nameof(verb)),
            _ => throw new ArgumentOutOfRangeException(
                nameof(verb), verb, "This verb has no summary words written down for it."),
        };
        var already = (run.AlreadyInThatState, inThatState);

        if (verb.IsSearch() && run.Applied > 0)
        {
            var taken = SummaryCounts.SearchStarted(
                CountedNoun.Scene.Counted(run.Applied),
                ending,
                already,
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

        // A movie is not one of the scenes, so the figure that follows does not call it one.
        if (run is { SkipsAMovie: true, Counts.Succeeded: 0, NotConfirmed: 0 })
        {
            return SummaryCounts.WithOthers($"Nothing was {past}.", ending, skipped, refused);
        }

        return SummaryCounts.Outcome(
                past,
                CountedNoun.Scene,
                run.Applied,
                ending,
                already,
                skipped,
                refused,
                (run.NotConfirmed, SummaryCounts.NotConfirmed));
    }
}
