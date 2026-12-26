using WhisparrSync.Addressing;
using WhisparrSync.Connection;
using WhisparrSync.Contracts;
using WhisparrSync.Jobs;
using WhisparrSync.Linking;
using WhisparrSync.Missing;
using WhisparrSync.Refusals;
using WhisparrSync.Whisparr;
using CoreJobProgress = Cove.Core.Interfaces.IJobProgress;
using JobUnitOutcome = Cove.Core.Interfaces.JobUnitOutcome;

namespace WhisparrSync.Monitoring;

// The linking half of a bulk run, run in the same job rather than enqueued per entity, so one
// gesture stays one run. It starts once every entity in the selection is monitored: each entity
// waits for the instance's catalogue read of it, as a click does, and linking an entity before
// monitoring the next would hold every later entity off the instance until that read ended.
//
// The refusals are keyed by library root, not per entity: a per-entity list would grow with the
// selection, and every entity under one root reaches the same reason. The monitored ids are
// bounded by the selection.
internal sealed class BulkLinking(
    SetupRecheck setup, LinkAiming aiming, EntityLinking linking, SceneMarker marker)
{
    private readonly LinkTally _tally = new();

    private readonly List<int> _monitored = [];

    private readonly List<int> _unmarked = [];

    private bool _aimed;

    internal IReadOnlyList<FolderAddressRefusal> AddressRefusals
        => _tally.Total.AddressRefusals;

    // Null where no instance was reached to aim at, which the summary states as an absence
    // rather than as a run that linked nothing.
    internal LinkRun? Summary => _aimed ? _tally.Total : null;

    // Why the linking step ended before its first file: the setup is incomplete, or the job was
    // cancelled.
    internal string? NotLinkedBecause { get; private set; }

    // Why the listed scenes were not all marked, where the files are linked already.
    internal string? MarkingRefusal { get; private set; }

    // The step is skipped where no entity was monitored, and where it was cancelled part way.
    internal JobUnitOutcome Outcome
    {
        get
        {
            if (LeftWorkUndone)
            {
                return JobUnitOutcome.Failed;
            }

            return _aimed && _tally.Total.Ending is RunEnding.Reached
                ? JobUnitOutcome.Succeeded
                : JobUnitOutcome.Skipped;
        }
    }

    // The setup stopped the step, Whisparr stopped answering, a file could not be linked, or a listed
    // scene stayed unmarked.
    private bool LeftWorkUndone
        => NotLinkedBecause is not null
            || MarkingRefusal is not null
            || StoppedAnswering
            || _tally.Total.LeftFilesUnlinked
            || ListsNotRead
            || Marking is { Failed: > 0 };

    // Some entity was monitored with the scenes the instance already listed left unmonitored.
    internal bool MarksListed => _unmarked.Count > 0;

    internal bool StoppedAnswering
        => _tally.Total.Ending is RunEnding.StoppedAnswering
            || Marking?.Ending is RunEnding.StoppedAnswering;

    // Null where no entity had a listed scene to mark.
    internal MissingBulkRun? Marking { get; private set; }

    // Held apart because Marking sums the runs, and a run that read no list adds nothing to it.
    internal bool ListsNotRead { get; private set; }

    internal void Monitored(int coveId, bool listedScenesUnmarked)
    {
        _monitored.Add(coveId);
        if (listedScenesUnmarked)
        {
            _unmarked.Add(coveId);
        }
    }

    internal async Task LinkMonitoredAsync(
        WhisparrEntityKind kind, WhisparrTarget? resolved, CoreJobProgress progress, CancellationToken ct)
    {
        if (resolved is null || _monitored.Count == 0)
        {
            return;
        }

        try
        {
            NotLinkedBecause = await SetupRefusalAsync(resolved, ct).ConfigureAwait(false);
            if (NotLinkedBecause is not null)
            {
                return;
            }

            var aimed = aiming.For(resolved, LinkAiming.NothingLinkedSentence(MarksListed));
            _aimed = true;

            foreach (var coveId in _monitored.TakeWhile(_ => !StoppedAnswering))
            {
                ct.ThrowIfCancellationRequested();
                _tally.Add(await linking
                    .RunAsync(aimed, new MonitoredEntity(kind, coveId), progress, ct)
                    .ConfigureAwait(false));
            }
        }
        catch (OperationCanceledException) when (ct.IsCancellationRequested && !_aimed)
        {
            NotLinkedBecause = SummaryCounts.JobWasCancelled;
        }
        catch (OperationCanceledException) when (ct.IsCancellationRequested)
        {
            _tally.Add(new LinkRun { Ending = RunEnding.Cancelled });
        }

        if (NotLinkedBecause is null && _tally.Total.Ending is RunEnding.Reached)
        {
            try
            {
                await MarkUnmarkedAsync(kind, resolved.Binding.BaseAddress.ToString(), ct)
                    .ConfigureAwait(false);
            }
            catch (ConnectionChangedException changed)
            {
                MarkingRefusal = changed.Message;
            }
        }
    }

    // The instance's settings are read again here, once for the batch: monitoring every entity can
    // take long enough for one of them to change.
    private async Task<string?> SetupRefusalAsync(WhisparrTarget resolved, CancellationToken ct)
    {
        var (refused, checkedAddress) = await setup.ReadAsync(ct).ConfigureAwait(false);
        if (refused is not null)
        {
            return refused;
        }

        return WhisparrBinding.IsSameAddress(checkedAddress, resolved.Binding.BaseAddress.ToString())
            ? null
            : ConnectionChangedException.Reason;
    }

    // One reason is stated beside the sum, so two different ones leave none.
    private static Refusal ReasonFor(MissingBulkRun before, MissingBulkRun run)
        => (before.NotAdded, run.NotAdded) switch
        {
            (0, _) => run.Refusal,
            (_, 0) => before.Refusal,
            _ => before.Refusal == run.Refusal ? run.Refusal : default,
        };

    // After every entity is linked, for the reason linking waits for every monitor.
    private async Task MarkUnmarkedAsync(
        WhisparrEntityKind kind, string checkedAddress, CancellationToken ct)
    {
        foreach (var coveId in _unmarked)
        {
            var run = await marker.RunAsync(
                    new MissingBulkBatch(kind, coveId, MissingBulkVerb.Monitor),
                    checkedAddress,
                    progress: null,
                    ct)
                .ConfigureAwait(false);
            if (run.Outcome == MissingBulkRunOutcome.NothingToMark)
            {
                continue;
            }

            ListsNotRead |= run.Outcome
                is MissingBulkRunOutcome.ScenesNotRead or MissingBulkRunOutcome.NotStarted;
            var outcome = run.Ending is RunEnding.Reached
                ? MissingBulkRunOutcome.Completed
                : run.Outcome;
            Marking = Marking is { } before
                ? new MissingBulkRun(
                    outcome,
                    before.Marked + run.Marked,
                    before.AlreadyHeld + run.AlreadyHeld,
                    before.Refused + run.Refused,
                    Unanswered: before.Unanswered + run.Unanswered,
                    NotHeld: before.NotHeld + run.NotHeld,
                    NotAdded: before.NotAdded + run.NotAdded,
                    Refusal: ReasonFor(before, run))
                : run;

            if (run.Ending is not RunEnding.Reached)
            {
                return;
            }
        }
    }
}
