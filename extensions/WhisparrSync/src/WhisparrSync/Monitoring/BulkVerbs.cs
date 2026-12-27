using System.Diagnostics;
using WhisparrSync.Adding;
using WhisparrSync.Api;
using WhisparrSync.Connection;
using WhisparrSync.Contracts;
using WhisparrSync.Identity;
using WhisparrSync.Jobs;
using WhisparrSync.Refusals;

using JobUnitOutcome = Cove.Core.Interfaces.JobUnitOutcome;

namespace WhisparrSync.Monitoring;

/// <summary>Carries out one verb on each studio or performer of one selection.</summary>
/// <remarks>It keeps what the line of the run says, so each run has its own.</remarks>
internal sealed class BulkVerbs(
    WhisparrTargets targets,
    HeldEntityReader entities,
    EntityMonitoring monitoring,
    AddDefaultsResolver adds,
    BulkLinking linking)
{
    // The instance's own ids of the selected entities it holds, for the one search command.
    private readonly List<int> _named = [];

    // Resolved on the first entity, and kept for the rest.
    internal WhisparrTarget? Target { get; private set; }

    internal NotAddedReasons NotAdded { get; } = new();

    internal bool CancelledBehindASearch { get; private set; }

    // Entities that needed no change, which their units report as succeeded.
    internal int AlreadyInThatState { get; private set; }

    internal int RefusedByWhisparr { get; private set; }

    // The search command on the instance takes an id array, so the whole selection is one call.
    // Every other verb is one call per entity.
    internal Selection<MonitorRefusalKind> SelectionOf(MonitorBulkBatch batch, string? checkedAddress)
        => new()
        {
            Ids = batch.EntityIds,
            EntityKind = EntityReach.CoveKindOf(batch.Kind),
            ReadPermission = EntityReach.ReadPermissionOf(batch.Kind),
            Caller = batch.Caller,
            Act = async (coveId, entityCt) =>
            {
                Target ??= await targets.ResolveForRunAsync(checkedAddress, entityCt).ConfigureAwait(false);
                if (Target is not { } resolved)
                {
                    return MonitorRefusalKind.NotConfigured;
                }

                resolved.Unanswered.ThrowIfStopped();
                return batch.Verb == MonitorBulkVerb.SearchAllMonitored
                    ? await NameOneAsync(batch.Kind, coveId, resolved, entityCt).ConfigureAwait(false)
                    : await ActOnOneAsync(batch, coveId, resolved, entityCt).ConfigureAwait(false);
            },
            Together = runCt => Target is { } resolved
                ? SearchNamedAsync(batch.Kind, resolved, runCt)
                : throw new UnreachableException(),
            Unreached = MonitorRefusalKind.CallerMayNotReachThisEntity,
            Settle = Settle,
            UnitsAfter = batch.Verb is MonitorBulkVerb.Monitor ? 1 : 0,
        };

    private JobUnitOutcome Settle(MonitorRefusalKind refusal)
    {
        RefusedByWhisparr += refusal is MonitorRefusalKind.InstanceRefused ? 1 : 0;
        return UnitOutcomeFor(refusal);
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

    // An entity the instance does not hold is reported and not sent: the command fails outright on
    // the first id the instance does not hold, so it would cost every other entity its search.
    private async Task<MonitorRefusalKind?> NameOneAsync(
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

    // The instance answers the command, not the ids inside it, so its one answer is every named
    // entity's outcome.
    private async Task<MonitorRefusalKind> SearchNamedAsync(
        WhisparrEntityKind kind, WhisparrTarget resolved, CancellationToken runCt)
    {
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

    private async Task<MonitorRefusalKind> ActOnOneAsync(
        MonitorBulkBatch batch, int coveId, WhisparrTarget resolved, CancellationToken entityCt)
    {
        var (view, listedScenesUnmarked, alreadyInThatState) =
            await SendAsync(batch, coveId, resolved, entityCt).ConfigureAwait(false);

        // The single-entity route answers this as the entity's state. In a selection it is an
        // entity the run could not act on.
        if (view is { Refusal: MonitorRefusalKind.None, Present: false })
        {
            return MonitorRefusalKind.InstanceHoldsNoSuchEntity;
        }

        if (alreadyInThatState)
        {
            AlreadyInThatState++;
        }

        NotAdded.Note(view.GoneQualityProfile, view.LibraryPath);

        if (batch.Verb == MonitorBulkVerb.Monitor
            && view is { Refusal: MonitorRefusalKind.None, Monitored: true })
        {
            linking.Monitored(coveId, listedScenesUnmarked);
        }

        return view.Refusal;
    }

    // The same path the single-entity route takes, so a selection cannot behave differently from
    // a click. A refusal is answered per entity there rather than failing the batch.
    private async Task<MonitorResolution> SendAsync(
        MonitorBulkBatch batch, int coveId, WhisparrTarget resolved, CancellationToken entityCt)
    {
        var entity = new MonitoredEntity(batch.Kind, coveId);

        return batch.Verb switch
        {
            MonitorBulkVerb.Monitor => await monitoring.MonitorAsync(
                entity,
                resolved,
                batch.Scope ?? MonitorScope.FutureScenes,
                addCt => adds.ForEntityInRunAsync(resolved, entity, addCt),
                entityCt).ConfigureAwait(false),
            MonitorBulkVerb.Unmonitor => await monitoring.UnmonitorAsync(
                batch.Kind, coveId, resolved, entityCt).ConfigureAwait(false),
            MonitorBulkVerb.SearchAllMonitored
                => throw new InvalidOperationException("One command searches the whole selection."),
            _ => throw new UnreachableException(),
        };
    }
}
