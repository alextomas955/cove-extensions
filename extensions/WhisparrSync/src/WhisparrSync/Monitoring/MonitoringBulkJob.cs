using System.Diagnostics;
using Cove.Core.Interfaces;
using Cove.Extensions.Shared;
using Cove.Plugins;
using WhisparrSync.Contracts;
using WhisparrSync.Refusals;
using WhisparrSync.Whisparr;
using IJobProgress = Cove.Core.Interfaces.IJobProgress;

namespace WhisparrSync.Monitoring;

/// <summary>What one enqueued batch was asked to do.</summary>
/// <remarks>A null scope means the verb takes none or the request named none.</remarks>
public sealed record MonitorBulkBatch(
    WhisparrEntityKind Kind, MonitorBulkVerb Verb, MonitorScope? Scope, int[] EntityIds);

/// <summary>The bulk monitoring job's id and the batch loop every selection runs through.</summary>
public static class MonitoringBulkJob
{
    public const string JobId = "monitoring-bulk";

    // Deduplicated before any per-id work: a selection can carry one entity twice, and acting twice
    // issues two adds.
    // A stop classifies as cancelled, not failed. The host stops a job by cancelling its token, so a
    // failure here would report a shutdown as a fault.
    internal static async Task<MonitorBulkRun> RunAsync(
        IReadOnlyList<int> entityIds,
        IExtensionServiceScopeFactory scopes,
        SelectionRun.AllowedSelection reach,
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

        bool completed;
        try
        {
            completed = await SelectionRun.RunAsync(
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
        }
        catch (WhisparrStoppedAnsweringException)
        {
            return MonitorBulkRun.StoppedAnswering(outcomes);
        }

        return completed ? MonitorBulkRun.Completed(outcomes) : MonitorBulkRun.Cancelled(outcomes);
    }

    // For a verb whose instance-side command names an id array rather than one entity.
    // An entity that does not resolve is reported and not sent: the command fails outright on the
    // first id the instance does not hold, so one unheld entity would cost every other entity its
    // search.
    // Scope, System elevation, caller reach and the cancellation rule are RunAsync's.
    internal static async Task<MonitorBulkRun> RunOneCallAsync(
        IReadOnlyList<int> entityIds,
        IExtensionServiceScopeFactory scopes,
        SelectionRun.AllowedSelection reach,
        Func<IServiceProvider, int, CancellationToken, Task<Resolved<HeldEntity>>> aim,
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
                var allowed = await SelectionRun.AllowedAsync(reach, services, selected, ct).ConfigureAwait(false);

                foreach (var coveId in selected)
                {
                    ct.ThrowIfCancellationRequested();

                    var unit = progress.StartUnit(SelectionRun.UnitOf(coveId));
                    if (!allowed.Contains(coveId))
                    {
                        outcomes.Add(new MonitorBulkOutcome(
                            coveId, MonitorRefusalKind.CallerMayNotReachThisEntity));
                        Close(unit, MonitorRefusalKind.CallerMayNotReachThisEntity);
                        continue;
                    }

                    var aimed = await aim(services, coveId, ct).ConfigureAwait(false);
                    if (aimed.Value is { EntityId: var entityId })
                    {
                        named.Add(entityId);
                        open.Add((coveId, unit));
                        continue;
                    }

                    outcomes.Add(new MonitorBulkOutcome(coveId, aimed.Refusal.Kind));
                    Close(unit, aimed.Refusal.Kind);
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
            catch (WhisparrStoppedAnsweringException)
            {
                return MonitorBulkRun.StoppedAnswering(Supplied(selected, outcomes));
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
    // while linking was passed over is not a refused monitor. Linking runs after every monitor, so
    // a stop while linking is stated on the linking line rather than on the monitor counts.
    // An entity already in the state asked for is not one the run changed, so it is counted apart.
    internal static string SummaryOf(
        MonitorBulkRun run,
        WhisparrEntityKind kind,
        MonitorBulkVerb verb,
        int alreadyInThatState,
        ReflectOwnedRun? linking = null)
    {
        ArgumentNullException.ThrowIfNull(run);

        if (run.Outcome == MonitorBulkOutcomeKind.NothingSelected)
        {
            return "Nothing was selected.";
        }

        var changed = run.Outcomes.Count(
            outcome => UnitOutcomeFor(outcome.Refusal) == JobUnitOutcome.Succeeded) - alreadyInThatState;
        var skipped = run.Outcomes.Count(
            outcome => UnitOutcomeFor(outcome.Refusal) == JobUnitOutcome.Skipped);
        var failed = run.Outcomes.Count(
            outcome => UnitOutcomeFor(outcome.Refusal) == JobUnitOutcome.Failed);

        var noun = kind == WhisparrEntityKind.Studio
            ? new CountedNoun("studio", "studios")
            : new CountedNoun("performer", "performers");
        var done = verb switch
        {
            MonitorBulkVerb.Monitor => "monitored",
            MonitorBulkVerb.Unmonitor => "unmonitored",
            MonitorBulkVerb.SearchAllMonitored => "searched",
            _ => throw new ArgumentOutOfRangeException(
                nameof(verb), verb, "This verb has no past tense written down for it."),
        };

        var ending = run.Outcome switch
        {
            MonitorBulkOutcomeKind.Cancelled => RunEnding.Cancelled,
            MonitorBulkOutcomeKind.StoppedAnswering => RunEnding.StoppedAnswering,
            MonitorBulkOutcomeKind.Completed or MonitorBulkOutcomeKind.NothingSelected => RunEnding.Reached,
            _ => throw new UnreachableException(),
        };

        var line = verb == MonitorBulkVerb.SearchAllMonitored && changed > 0
            ? SummaryCounts.SearchStarted(
                "the monitored scenes of " + noun.Counted(changed),
                ending,
                (skipped, "skipped"),
                (failed, "failed"))
            : SummaryCounts.Outcome(
                done,
                noun,
                changed,
                ending,
                (alreadyInThatState, "already " + done),
                (skipped, "skipped"),
                (failed, "failed"));

        return line
            + (linking is { } linked
                ? " " + ReflectOwnedJob.SummaryOf(linked)
                : string.Empty);
    }

    internal static bool EveryEntityFailed(MonitorBulkRun run)
        => run.Outcome == MonitorBulkOutcomeKind.Completed
            && run.Outcomes.All(outcome => UnitOutcomeFor(outcome.Refusal) == JobUnitOutcome.Failed);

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
                or MonitorRefusalKind.DidNotReachWhisparr
                or MonitorRefusalKind.AnswerTooLargeToRead
                or MonitorRefusalKind.MetadataSourceNotRead
                or MonitorRefusalKind.InstanceDidNotReportTheChange => JobUnitOutcome.Failed,
            MonitorRefusalKind.NotConfigured
                or MonitorRefusalKind.CallerMayNotReachThisEntity
                or MonitorRefusalKind.NoIdentityInThisNamespace
                or MonitorRefusalKind.SeveralIdentitiesInThisNamespace
                or MonitorRefusalKind.NoQualityProfile
                or MonitorRefusalKind.NoRootFolder
                or MonitorRefusalKind.NoAgreedRootForThisEntity
                or MonitorRefusalKind.NoRootFolderInThisLibraryPath
                or MonitorRefusalKind.ChosenQualityProfileGone
                or MonitorRefusalKind.InstanceHoldsNoSuchEntity => JobUnitOutcome.Skipped,
            _ => throw new ArgumentOutOfRangeException(
                nameof(refusal), refusal, "This refusal kind has no unit outcome written down for it."),
        };

}
