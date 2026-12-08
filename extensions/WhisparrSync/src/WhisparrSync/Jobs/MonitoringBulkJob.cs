using System.Diagnostics.CodeAnalysis;
using System.Globalization;
using Cove.Core.Interfaces;
using Cove.Extensions.Shared;
using Microsoft.Extensions.DependencyInjection;
using WhisparrSync.Contracts;
using WhisparrSync.Monitoring;

namespace WhisparrSync.Jobs;

/// <summary>What one enqueued batch was asked to do.</summary>
/// <remarks>A null scope means the verb takes none or the request named none.</remarks>
public sealed record MonitorBulkBatch(
    WhisparrEntityKind Kind, MonitorBulkVerb Verb, MonitorScope? Scope, int[] EntityIds);

/// <summary>The bulk monitoring job's id and the batch loop every selection runs through.</summary>
public static class MonitoringBulkJob
{
    public const string JobId = "monitoring-bulk";

    /// <summary>The subset of a deduplicated selection the account that asked may read.</summary>
    /// <remarks>
    /// The per-entity work runs as System, because Cove's per-principal filters answer an anonymous
    /// reader with zero rows and no error, which on this path reports every entity as carrying no
    /// identity. So the caller's own reach is decided here, before the elevation buys anything, and
    /// against the principal the request carried rather than the ambient one.
    /// </remarks>
    internal delegate Task<IReadOnlyList<int>> AllowedSelection(
        IServiceProvider services, IReadOnlyList<int> coveIds, CancellationToken ct);

    // Deduplicated before any per-id work: a selection can carry one entity twice, and acting twice
    // issues two adds.
    // A stop classifies as cancelled, not failed. The host stops a job by cancelling its token, so a
    // failure here would report a shutdown as a fault.
    internal static async Task<MonitorBulkRun> RunAsync(
        IReadOnlyList<int> entityIds,
        IServiceScopeFactory scopes,
        AllowedSelection reach,
        Func<IServiceProvider, int, CancellationToken, Task<MonitorRefusalKind>> act,
        IJobProgress progress,
        CancellationToken ct)
    {
        ArgumentNullException.ThrowIfNull(entityIds);
        ArgumentNullException.ThrowIfNull(scopes);
        ArgumentNullException.ThrowIfNull(reach);
        ArgumentNullException.ThrowIfNull(act);
        ArgumentNullException.ThrowIfNull(progress);

        List<int> selected = [.. entityIds.Distinct()];
        if (selected.Count == 0)
        {
            return MonitorBulkRun.NothingSelected;
        }

        var outcomes = new List<MonitorBulkOutcome>(selected.Count);

        var completed = await RunSelectionAsync(
                selected,
                scopes,
                reach,
                act,
                MonitorRefusalKind.CallerMayNotReachThisEntity,
                (coveId, refusal) =>
                {
                    outcomes.Add(new MonitorBulkOutcome(coveId, refusal));
                    return UnitOutcomeFor(refusal);
                },
                progress,
                ct)
            .ConfigureAwait(false);

        return completed ? MonitorBulkRun.Completed(outcomes) : MonitorBulkRun.Cancelled(outcomes);
    }

    // The per-id loop a deduplicated selection runs through, under System. An id outside the
    // caller's reach is answered with unreached and never acted on. Settle takes each answer and
    // says how its unit closes. Each refusal enum declares None first, as its zero, and None is the
    // one answer that carries no message onto its unit. Answers false where a stop ended the run
    // part way.
    [SuppressMessage("Major Code Smell", "S107:Methods should not have too many parameters",
        Justification = "Each parameter is a part the two selection runs differ in or hand through.")]
    internal static Task<bool> RunSelectionAsync<TRefusal>(
        IReadOnlyList<int> selected,
        IServiceScopeFactory scopes,
        AllowedSelection reach,
        Func<IServiceProvider, int, CancellationToken, Task<TRefusal>> act,
        TRefusal unreached,
        Func<int, TRefusal, JobUnitOutcome> settle,
        IJobProgress progress,
        CancellationToken ct)
        where TRefusal : struct, Enum
        => RunAsSystem.RunInSystemScopeAsync(scopes, async services =>
        {
            try
            {
                var allowed = await AllowedAsync(reach, services, selected, ct).ConfigureAwait(false);

                foreach (var coveId in selected)
                {
                    ct.ThrowIfCancellationRequested();

                    using var unit = progress.StartUnit(UnitOf(coveId));
                    var refusal = allowed.Contains(coveId)
                        ? await act(services, coveId, ct).ConfigureAwait(false)
                        : unreached;
                    unit.Complete(
                        settle(coveId, refusal),
                        refusal.Equals(default(TRefusal)) ? null : refusal.ToString());
                }
            }
            catch (OperationCanceledException) when (ct.IsCancellationRequested)
            {
                return false;
            }

            return true;
        });

    // A null EntityId means the entity cannot be named on the instance at all.
    internal sealed record MonitorBulkAim(int? EntityId, MonitorRefusalKind Refusal);

    // For a verb whose instance-side command names an id array rather than one entity.
    // An entity that does not resolve is reported and not sent: the command fails outright on the
    // first id the instance does not hold, so one unheld entity would cost every other entity its
    // search.
    // Scope, System elevation, caller reach and the cancellation rule are RunAsync's.
    internal static async Task<MonitorBulkRun> RunOneCallAsync(
        IReadOnlyList<int> entityIds,
        IServiceScopeFactory scopes,
        AllowedSelection reach,
        Func<IServiceProvider, int, CancellationToken, Task<MonitorBulkAim>> aim,
        Func<IServiceProvider, IReadOnlyList<int>, CancellationToken, Task<MonitorRefusalKind>> act,
        IJobProgress progress,
        CancellationToken ct)
    {
        ArgumentNullException.ThrowIfNull(entityIds);
        ArgumentNullException.ThrowIfNull(scopes);
        ArgumentNullException.ThrowIfNull(reach);
        ArgumentNullException.ThrowIfNull(aim);
        ArgumentNullException.ThrowIfNull(act);
        ArgumentNullException.ThrowIfNull(progress);

        List<int> selected = [.. entityIds.Distinct()];
        if (selected.Count == 0)
        {
            return MonitorBulkRun.NothingSelected;
        }

        return await RunAsSystem.RunInSystemScopeAsync(scopes, async services =>
        {
            var outcomes = new List<MonitorBulkOutcome>(selected.Count);
            var named = new List<int>(selected.Count);
            var open = new List<(int CoveId, IJobUnit Unit)>(selected.Count);

            try
            {
                var allowed = await AllowedAsync(reach, services, selected, ct).ConfigureAwait(false);

                foreach (var coveId in selected)
                {
                    ct.ThrowIfCancellationRequested();

                    var unit = progress.StartUnit(UnitOf(coveId));
                    if (!allowed.Contains(coveId))
                    {
                        outcomes.Add(new MonitorBulkOutcome(
                            coveId, MonitorRefusalKind.CallerMayNotReachThisEntity));
                        Close(unit, MonitorRefusalKind.CallerMayNotReachThisEntity);
                        continue;
                    }

                    var aimed = await aim(services, coveId, ct).ConfigureAwait(false);
                    if (aimed.EntityId is { } entityId)
                    {
                        named.Add(entityId);
                        open.Add((coveId, unit));
                        continue;
                    }

                    outcomes.Add(new MonitorBulkOutcome(coveId, aimed.Refusal));
                    Close(unit, aimed.Refusal);
                }

                var refusal = named.Count == 0
                    ? MonitorRefusalKind.None
                    : await act(services, named, ct).ConfigureAwait(false);

                foreach (var (coveId, unit) in open)
                {
                    outcomes.Add(new MonitorBulkOutcome(coveId, refusal));
                    Close(unit, refusal);
                }

                open.Clear();
                return MonitorBulkRun.Completed(Supplied(selected, outcomes));
            }
            catch (OperationCanceledException) when (ct.IsCancellationRequested)
            {
                return MonitorBulkRun.Cancelled(Supplied(selected, outcomes));
            }
            finally
            {
                foreach (var (_, unit) in open)
                {
                    unit.Dispose();
                }
            }
        }).ConfigureAwait(false);
    }

    private static async Task<HashSet<int>> AllowedAsync(
        AllowedSelection reach,
        IServiceProvider services,
        IReadOnlyList<int> selected,
        CancellationToken ct)
        => [.. await reach(services, selected, ct).ConfigureAwait(false)];

    private static void Close(IJobUnit unit, MonitorRefusalKind refusal)
    {
        unit.Complete(
            UnitOutcomeFor(refusal), refusal == MonitorRefusalKind.None ? null : refusal.ToString());
        unit.Dispose();
    }

    // Outcomes are recorded as they settle, so a refused entity settles before an acted one whatever
    // order they were selected in. The supplied order is restored so a reader can match the list
    // against the selection they made.
    private static List<MonitorBulkOutcome> Supplied(
        IReadOnlyList<int> selected, IReadOnlyList<MonitorBulkOutcome> outcomes)
    {
        var byCoveId = outcomes.ToDictionary(outcome => outcome.CoveId);
        return [.. selected
            .Where(byCoveId.ContainsKey)
            .Select(coveId => byCoveId[coveId])];
    }

    // Counts, never a list: a sentence naming every entity would grow with the selection. The
    // per-entity answers are the run's own units.
    // The linking work is reported apart from the monitor outcomes, because a monitor that took
    // while linking was passed over is not a refused monitor.
    internal static string SummaryOf(MonitorBulkRun run, ReflectOwnedRun? linking = null)
    {
        ArgumentNullException.ThrowIfNull(run);

        if (run.Outcome == MonitorBulkOutcomeKind.NothingSelected)
        {
            return "Nothing was selected, so nothing was done.";
        }

        var applied = run.Outcomes.Count(outcome => outcome.Refusal == MonitorRefusalKind.None);
        var refused = run.Outcomes.Count - applied;
        var ending = run.Outcome == MonitorBulkOutcomeKind.Cancelled ? ", then stopped" : string.Empty;

        return string.Create(
                CultureInfo.InvariantCulture, $"{applied} applied, {refused} refused{ending}.")
            + (linking is { } linked
                ? " " + ReflectOwnedJob.LineFor(linked, cancelled: false)
                : string.Empty);
    }

    // Every member is named, so a refusal kind added without an arm throws rather than arriving
    // under whichever outcome a fallthrough chose.
    // A refusal taken before contacting the instance is a skip; only an answer from the instance is
    // a failure. An instance holding no such entity is the one instance answer that is still a skip,
    // because nothing was sent that failed. A change the instance did not report is a failure: the
    // request was accepted, so the entity is not known to be monitored.
    private static JobUnitOutcome UnitOutcomeFor(MonitorRefusalKind refusal)
        => refusal switch
        {
            MonitorRefusalKind.None => JobUnitOutcome.Succeeded,
            MonitorRefusalKind.InstanceRefused
                or MonitorRefusalKind.AnswerTooLargeToRead
                or MonitorRefusalKind.InstanceDidNotReportTheChange => JobUnitOutcome.Failed,
            MonitorRefusalKind.NotConfigured
                or MonitorRefusalKind.CallerMayNotReachThisEntity
                or MonitorRefusalKind.NoIdentityInThisNamespace
                or MonitorRefusalKind.SeveralIdentitiesInThisNamespace
                or MonitorRefusalKind.NoQualityProfile
                or MonitorRefusalKind.NoRootFolder
                or MonitorRefusalKind.NoAgreedRootForThisEntity
                or MonitorRefusalKind.InstanceHoldsNoSuchEntity => JobUnitOutcome.Skipped,
            _ => throw new ArgumentOutOfRangeException(
                nameof(refusal), refusal, "This refusal kind has no unit outcome written down for it."),
        };

    private static string UnitOf(int coveId) => coveId.ToString(CultureInfo.InvariantCulture);
}
