using System.Diagnostics;
using WhisparrSync.Adding;
using WhisparrSync.Api;
using WhisparrSync.Connection;
using WhisparrSync.Contracts;
using WhisparrSync.Identity;
using WhisparrSync.Jobs;
using WhisparrSync.Refusals;

using CoreJobProgress = Cove.Core.Interfaces.IJobProgress;
using JobUnitOutcome = Cove.Core.Interfaces.JobUnitOutcome;

namespace WhisparrSync.Monitoring;

/// <summary>
/// Carries out one verb on each studio or performer of one selection. It keeps what the line of the
/// run says, so each run has its own.
/// </summary>
internal sealed class BulkVerbs(
    WhisparrTargets targets,
    HeldEntityReader entities,
    EntityMonitoring monitoring,
    AddDefaultsResolver adds,
    SceneAdding adding,
    BulkLinking linking)
{
    // Whisparr's own ids of the selected entities it holds, for the one search command.
    private readonly List<int> _named = [];

    // Resolved on the first entity, and kept for the rest.
    internal WhisparrTarget? Target { get; private set; }

    internal NotAddedReasons NotAdded { get; } = new();

    internal SkippedReasons Skipped { get; } = new();

    internal bool CancelledBehindASearch { get; private set; }

    // Entities that needed no change, which their units report as succeeded.
    internal int AlreadyInThatState { get; private set; }

    internal int RefusedByWhisparr { get; private set; }

    // Not set to new releases, because their older scenes would have been excluded.
    internal int StartDatesWithNoTag { get; private set; }

    // The search command takes an id array, so the whole selection is one call.
    internal Selection<RefusalKind> SelectionOf(
        MonitorBulkBatch batch, string? checkedAddress, CoreJobProgress progress)
    {
        return new()
        {
            Ids = batch.EntityIds,
            EntityKind = EntityReach.CoveKindOf(batch.Kind),
            ReadPermission = EntityReach.ReadPermissionOf(batch.Kind),
            Caller = batch.Caller,
            Starting = (allowed, runCt) => batch.Verb is MonitorBulkVerb.SyncScenes
                ? CountScenesAsync(allowed, runCt)
                : Task.CompletedTask,
            Act = async (coveId, entityCt) =>
            {
                if (await TargetAsync(entityCt).ConfigureAwait(false) is not { } resolved)
                {
                    return RefusalKind.NotConfigured;
                }

                resolved.Unanswered.ThrowIfStopped();
                return batch.Verb switch
                {
                    MonitorBulkVerb.SearchAllMonitored
                        => await NameOneAsync(batch.Kind, coveId, resolved, entityCt).ConfigureAwait(false),
                    MonitorBulkVerb.SyncScenes
                        => await SyncOneAsync(batch.Kind, coveId, resolved, entityCt).ConfigureAwait(false),
                    MonitorBulkVerb.Monitor or MonitorBulkVerb.Unmonitor
                        => await ActOnOneAsync(batch, coveId, resolved, entityCt).ConfigureAwait(false),
                    _ => throw new UnreachableException(),
                };
            },
            Together = runCt => Target is { } resolved
                ? SearchNamedAsync(batch.Kind, resolved, runCt)
                : throw new UnreachableException(),
            Unreached = RefusalKind.CallerMayNotReachThisEntity,
            Settle = Settle,
            UnitsAfter = batch.Verb.LinksAfter() ? 1 : 0,
        };

        async Task<WhisparrTarget?> TargetAsync(CancellationToken runCt)
            => Target ??= await targets.ResolveForRunAsync(checkedAddress, runCt).ConfigureAwait(false);

        async Task CountScenesAsync(int[] allowed, CancellationToken runCt)
        {
            if (await TargetAsync(runCt).ConfigureAwait(false) is { } resolved)
            {
                await adding.CountAsync(batch.Kind, allowed, resolved, progress, runCt).ConfigureAwait(false);
            }
        }
    }

    private JobUnitOutcome Settle(RefusalKind refusal)
    {
        RefusedByWhisparr += refusal is RefusalKind.InstanceRefused ? 1 : 0;
        StartDatesWithNoTag += refusal is RefusalKind.StartDateHasNoTag ? 1 : 0;
        var outcome = RefusedUnit.OutcomeOf(refusal);
        if (outcome is JobUnitOutcome.Skipped)
        {
            Skipped.Note(refusal);
        }

        return outcome;
    }

    // An entity Whisparr does not hold is not sent: the command fails on the first id Whisparr does
    // not hold, and every other entity would lose its search.
    private async Task<RefusalKind?> NameOneAsync(
        WhisparrEntityKind kind, int coveId, WhisparrTarget resolved, CancellationToken entityCt)
    {
        var reading = await entities.ReadAsync(kind, coveId, resolved, entityCt).ConfigureAwait(false);
        if (reading.Value is not { } held)
        {
            return reading.Refusal.Kind;
        }

        _named.Add(held.EntityId);
        return null;
    }

    // Whisparr answers the command, not the ids inside it, so its one answer is every named
    // entity's outcome.
    private async Task<RefusalKind> SearchNamedAsync(
        WhisparrEntityKind kind, WhisparrTarget resolved, CancellationToken runCt)
    {
        if (await resolved.AreDownloadsPausedAsync(runCt).ConfigureAwait(false))
        {
            return RefusalKind.DownloadsPaused;
        }

        runCt.ThrowIfCancellationRequested();
        try
        {
            return Refusal.OfWrite(resolved.Counted(
                await resolved.Instance.SearchMonitoredAsync(kind, _named, runCt)
                    .ConfigureAwait(false)));
        }
        catch (OperationCanceledException) when (runCt.IsCancellationRequested)
        {
            CancelledBehindASearch = true;
            throw;
        }
    }

    // The files follow once every entity had its turn.
    private async Task<RefusalKind> SyncOneAsync(
        WhisparrEntityKind kind, int coveId, WhisparrTarget resolved, CancellationToken entityCt)
    {
        var refusal = await adding.AddAsync(new MonitoredEntity(kind, coveId), resolved, entityCt)
            .ConfigureAwait(false);
        if (refusal.Kind is RefusalKind.None)
        {
            linking.Take(coveId, marksListed: false);
        }

        return refusal.Kind;
    }

    private async Task<RefusalKind> ActOnOneAsync(
        MonitorBulkBatch batch,
        int coveId,
        WhisparrTarget resolved,
        CancellationToken entityCt)
    {
        var (view, alreadyInThatState) =
            await SendAsync(batch, coveId, resolved, entityCt).ConfigureAwait(false);

        // The route for one entity answers this as the entity's state. In a selection it is an
        // entity the run could not act on.
        if (view is { Refusal.Kind: RefusalKind.None, Present: false })
        {
            return RefusalKind.InstanceHoldsNoSuchEntity;
        }

        if (alreadyInThatState)
        {
            AlreadyInThatState++;
        }

        NotAdded.Note(view.Refusal);

        if (batch.Verb == MonitorBulkVerb.Monitor
            && view is { Refusal.Kind: RefusalKind.None, Monitored: true })
        {
            linking.Take(coveId, batch.ScopeOrDefault is MonitorScope.AllScenes);
        }

        return view.Refusal.Kind;
    }

    // A refusal is answered per entity and does not fail the batch.
    private async Task<MonitorResolution> SendAsync(
        MonitorBulkBatch batch,
        int coveId,
        WhisparrTarget resolved,
        CancellationToken entityCt)
    {
        var entity = new MonitoredEntity(batch.Kind, coveId);

        return batch.Verb switch
        {
            MonitorBulkVerb.Monitor => await monitoring.MonitorAsync(
                entity,
                resolved,
                batch.ScopeOrDefault,
                addCt => adds.ForEntityInRunAsync(resolved, entity, addCt),
                entityCt).ConfigureAwait(false),
            MonitorBulkVerb.Unmonitor => await monitoring.UnmonitorAsync(
                batch.Kind, coveId, resolved, entityCt).ConfigureAwait(false),
            MonitorBulkVerb.SearchAllMonitored or MonitorBulkVerb.SyncScenes
                => throw new ArgumentException("This verb sends no monitoring.", nameof(batch)),
            _ => throw new UnreachableException(),
        };
    }
}
