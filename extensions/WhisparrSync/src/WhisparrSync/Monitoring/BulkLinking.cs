using WhisparrSync.Adding;
using WhisparrSync.Connection;
using WhisparrSync.Contracts;
using WhisparrSync.Identity;
using WhisparrSync.Jobs;
using WhisparrSync.Linking;
using WhisparrSync.Missing;
using CoreJobProgress = Cove.Core.Interfaces.IJobProgress;
using JobUnitOutcome = Cove.Core.Interfaces.JobUnitOutcome;

namespace WhisparrSync.Monitoring;

// The linking part of a run over studios or performers. It starts once the first part is done for
// every one of them: linking an entity waits for Whisparr's catalogue read of it, and would hold
// back every later one.
//
// The refusals are keyed by library root, because a list per entity would grow with the selection.
internal sealed class BulkLinking(
    SetupRecheck setup, LinkAiming aiming, EntityLinking linking, SceneMarker marker)
{
    private readonly LinkTally _tally = new();

    private readonly List<int> _entities = [];

    private readonly List<int> _unmarked = [];

    private bool _aimed;

    // Null where no Whisparr was reached.
    internal LinkRun? Summary => _aimed ? _tally.Total : null;

    internal string? NotLinkedBecause { get; private set; }

    // Why the listed scenes were not all marked, where the files are linked already.
    internal string? MarkingRefusal { get; private set; }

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

    internal bool LeftWorkUndone
        => NotLinkedBecause is not null
            || MarkingRefusal is not null
            || StoppedAnswering
            || _tally.Total.LeftFilesUnlinked
            || ListsNotRead
            || Marking is { Scenes.Failed: > 0 };

    // Some entity was asked for all its scenes, and Whisparr can list some of them unmonitored.
    internal bool MarksListed => _unmarked.Count > 0;

    internal RunEnding Ending => _tally.Total.Ending;

    internal bool StoppedAnswering
        => Ending is RunEnding.StoppedAnswering
            || Marking?.Ending is RunEnding.StoppedAnswering;

    // Null where no entity had a listed scene to mark.
    internal MissingBulkRun? Marking { get; private set; }

    // Held apart because Marking sums the runs, and a run that read no list adds nothing to it.
    internal bool ListsNotRead { get; private set; }

    internal void Take(int coveId, bool marksListed)
    {
        _entities.Add(coveId);
        if (marksListed)
        {
            _unmarked.Add(coveId);
        }
    }

    internal async Task LinkAsync(
        WhisparrEntityKind kind,
        WhisparrTarget? resolved,
        CoreJobProgress progress,
        CancellationToken ct,
        SceneSyncProgress? synced = null)
    {
        if (resolved is null || _entities.Count == 0)
        {
            return;
        }

        synced?.Report();

        try
        {
            NotLinkedBecause = await setup.LinkingRefusalAsync(resolved, ct).ConfigureAwait(false);
            if (NotLinkedBecause is not null)
            {
                return;
            }

            var aimed = aiming.For(resolved, LinkAiming.NothingLinkedSentence(MarksListed));
            _aimed = true;

            for (var done = 0; done < _entities.Count && !StoppedAnswering; done++)
            {
                ct.ThrowIfCancellationRequested();

                // A sync added every scene before, so one that two entities share gets its file once. A
                // monitor adds none itself. Whisparr can lack such a scene until it has read the later entity.
                int[] earlier = synced is null ? [] : [.. _entities.Take(done)];
                _tally.Add(await linking
                    .RunAsync(aimed, new MonitoredEntity(kind, _entities[done]), progress, ct, synced, earlier)
                    .ConfigureAwait(false));
            }
        }
        catch (OperationCanceledException) when (ct.IsCancellationRequested && !_aimed)
        {
            NotLinkedBecause = SummaryCounts.JobWasCancelled;
            _tally.Add(new LinkRun { Ending = RunEnding.Cancelled });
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

    // One reason is stated beside the sum, so two different ones leave none.
    private static Refusal ReasonFor(MissingBulkRun before, MissingBulkRun run)
        => (before.Scenes[SceneRegistration.NotAdded], run.Scenes[SceneRegistration.NotAdded]) switch
        {
            (0, _) => run.Refusal,
            (_, 0) => before.Refusal,
            _ => before.Refusal == run.Refusal ? run.Refusal : default,
        };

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
            if (run.FoundNoneToMark)
            {
                continue;
            }

            ListsNotRead |= run.Outcome
                is MissingBulkRunOutcome.ScenesNotRead or MissingBulkRunOutcome.NotStarted;
            Marking = Marking is { } before
                ? new MissingBulkRun(MissingBulkRunOutcome.ScenesOffered, ReasonFor(before, run))
                {
                    Ending = run.Ending,
                    Scenes = before.Scenes.Plus(run.Scenes),
                }
                : run;

            if (run.Ending is not RunEnding.Reached)
            {
                return;
            }
        }
    }
}
