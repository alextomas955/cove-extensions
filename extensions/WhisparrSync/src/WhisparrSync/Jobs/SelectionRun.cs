using System.Diagnostics;
using System.Globalization;
using Cove.Core.Auth;
using Cove.Core.Interfaces;
using Cove.Extensions.Shared;
using WhisparrSync.Connection;

using IJobProgress = Cove.Core.Interfaces.IJobProgress;

namespace WhisparrSync.Jobs;

/// <summary>
/// Which entities one run over a selection acts on, and how. The default of <typeparamref
/// name="TAnswer"/> is work that was done, and the one answer that puts no message on its unit.
/// </summary>
internal sealed record Selection<TAnswer>
    where TAnswer : struct
{
    internal required IReadOnlyList<int> Ids { get; init; }

    internal required string EntityKind { get; init; }

    internal required string ReadPermission { get; init; }

    // The account that pressed the control, and null where the request carried none.
    internal required CovePrincipal? Caller { get; init; }

    // Called once before the first unit, with the entities the caller may read.
    internal Func<int[], CancellationToken, Task> Starting { get; init; }
        = (_, _) => Task.CompletedTask;

    // Null leaves the unit of the entity open for the one answer of Together.
    internal required Func<int, CancellationToken, Task<TAnswer?>> Act { get; init; }

    // One request for every entity left open. It is not sent where none is.
    internal Func<CancellationToken, Task<TAnswer>>? Together { get; init; }

    // The answer for an entity the caller may not read.
    internal required TAnswer Unreached { get; init; }

    internal required Func<TAnswer, JobUnitOutcome> Settle { get; init; }

    // The units that the job reports itself after the entities. Cove takes one count, before the
    // first unit.
    internal int UnitsAfter { get; init; }
}

internal readonly record struct SelectionCounts(RunEnding Ending, int Succeeded, int Skipped, int Failed)
{
    internal bool EveryOneFailed => Ending is RunEnding.Reached && Succeeded + Skipped == 0;
}

/// <summary>The loop that a selection of studios, performers or scenes runs through.</summary>
/// <remarks>
/// The work on each entity runs as System, so what the caller may read is decided here first,
/// against the principal the request carried and not the one the job runs as.
/// </remarks>
internal sealed class SelectionRun(IAuthorizationService authorization)
{
    // A selection can carry one entity twice, and acting twice would send two requests. A stop is
    // an ending and not a failure: Cove stops a job by cancelling its token.
    internal async Task<SelectionCounts> RunAsync<TAnswer>(
        Selection<TAnswer> selection, IJobProgress progress, CancellationToken ct)
        where TAnswer : struct
    {
        int[] selected = [.. selection.Ids.Distinct()];
        var open = new List<IJobUnit>();
        var counts = default(SelectionCounts);

        try
        {
            var allowed = (await EntityAuthorization.AllowedOnlyAsync(
                    authorization,
                    selection.Caller,
                    selection.EntityKind,
                    selection.ReadPermission,
                    selected,
                    ct).ConfigureAwait(false))
                .ToHashSet();
            await selection.Starting([.. allowed], ct).ConfigureAwait(false);

            progress.DeclareUnitCount(selected.Length + selection.UnitsAfter);
            foreach (var coveId in selected)
            {
                ct.ThrowIfCancellationRequested();

                var unit = progress.StartUnit(coveId.ToString(CultureInfo.InvariantCulture));
                open.Add(unit);
                var answer = allowed.Contains(coveId)
                    ? await selection.Act(coveId, ct).ConfigureAwait(false)
                    : selection.Unreached;
                if (answer is { } answered)
                {
                    Close(unit, answered);
                    open.Remove(unit);
                }
            }

            if ((open.Count, selection.Together) is (not 0, { } together))
            {
                var answered = await together(ct).ConfigureAwait(false);
                foreach (var unit in open)
                {
                    Close(unit, answered);
                }

                open.Clear();
            }
        }
        catch (OperationCanceledException) when (ct.IsCancellationRequested)
        {
            return counts with { Ending = RunEnding.Cancelled };
        }
        catch (WhisparrStoppedAnsweringException)
        {
            return counts with { Ending = RunEnding.StoppedAnswering };
        }
        finally
        {
            foreach (var unit in open)
            {
                unit.Dispose();
            }
        }

        return counts;

        void Close(IJobUnit unit, TAnswer answered)
        {
            var outcome = selection.Settle(answered);
            counts = outcome switch
            {
                JobUnitOutcome.Succeeded => counts with { Succeeded = counts.Succeeded + 1 },
                JobUnitOutcome.Skipped => counts with { Skipped = counts.Skipped + 1 },
                JobUnitOutcome.Failed => counts with { Failed = counts.Failed + 1 },
                _ => throw new UnreachableException(),
            };
            unit.Complete(outcome, answered.Equals(default(TAnswer)) ? null : answered.ToString());
            unit.Dispose();
        }
    }
}
