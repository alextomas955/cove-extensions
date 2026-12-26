using System.Diagnostics;
using Microsoft.Extensions.DependencyInjection;
using WhisparrSync.Adding;
using WhisparrSync.Api;
using WhisparrSync.Contracts;
using WhisparrSync.Jobs;
using WhisparrSync.Refusals;
using WhisparrSync.Whisparr;
using CoreJobProgress = Cove.Core.Interfaces.IJobProgress;
using JobUnitOutcome = Cove.Core.Interfaces.JobUnitOutcome;

namespace WhisparrSync.Monitoring;

// One selection under one verb. Held as a type rather than as closures over the run, so the
// target read once for the batch and the linking accumulated across it have an owner.
internal sealed class BulkVerbs(
    MonitorBulkBatch batch,
    IServiceProvider services,
    string? checkedAddress,
    CoreJobProgress progress)
{
    // The instance's own ids of the selected entities it holds, for the one search command.
    private readonly List<int> _named = [];

    // Resolved on the first entity, and kept for the rest.
    internal WhisparrTarget? Target { get; private set; }

    internal BulkLinking Linking { get; } = new(batch.Kind, services, progress);

    internal NotAddedReasons NotAdded { get; } = new();

    internal bool CancelledBehindASearch { get; private set; }

    // Entities that needed no change, which their units report as succeeded.
    internal int AlreadyInThatState { get; private set; }

    internal int RefusedByWhisparr { get; private set; }

    // The search command on the instance takes an id array, so the whole selection is one call.
    // Every other verb is one call per entity.
    internal Selection<MonitorRefusalKind> Selection
        => new()
        {
            Ids = batch.EntityIds,
            EntityKind = EntityReach.CoveKindOf(batch.Kind),
            ReadPermission = EntityReach.ReadPermissionOf(batch.Kind),
            Caller = batch.Caller,
            Act = batch.Verb == MonitorBulkVerb.SearchAllMonitored ? NameOneAsync : ActOnOneAsync,
            Together = SearchNamedAsync,
            Unreached = MonitorRefusalKind.CallerMayNotReachThisEntity,
            Settle = Settle,
        };

    private JobUnitOutcome Settle(MonitorRefusalKind refusal)
    {
        RefusedByWhisparr += refusal is MonitorRefusalKind.InstanceRefused ? 1 : 0;
        return MonitoringBulkJob.UnitOutcomeFor(refusal);
    }

    private async Task<WhisparrTarget?> TargetAsync(CancellationToken ct)
        => Target ??= await services.GetRequiredService<WhisparrTargets>()
            .ResolveForRunAsync(checkedAddress, ct)
            .ConfigureAwait(false);

    // An entity the instance does not hold is reported and not sent: the command fails outright on
    // the first id the instance does not hold, so it would cost every other entity its search.
    private async Task<MonitorRefusalKind?> NameOneAsync(int coveId, CancellationToken entityCt)
    {
        if (await TargetAsync(entityCt).ConfigureAwait(false) is not { } resolved)
        {
            return MonitorRefusalKind.NotConfigured;
        }

        resolved.Unanswered.ThrowIfStopped();

        var reading = await services.GetRequiredService<HeldEntityReader>()
            .ReadAsync(batch.Kind, coveId, resolved, entityCt).ConfigureAwait(false);
        if (reading.Value is not { } held)
        {
            return reading.Refusal.Kind;
        }

        _named.Add(held.EntityId);
        return null;
    }

    // The instance answers the command, not the ids inside it, so its one answer is every named
    // entity's outcome.
    private async Task<MonitorRefusalKind> SearchNamedAsync(CancellationToken runCt)
    {
        if (await TargetAsync(runCt).ConfigureAwait(false) is not { } resolved)
        {
            return MonitorRefusalKind.NotConfigured;
        }

        runCt.ThrowIfCancellationRequested();
        try
        {
            return Refusal.OfWrite(resolved.Counted(
                await resolved.Instance.SearchMonitoredAsync(batch.Kind, _named, runCt)
                    .ConfigureAwait(false)));
        }
        catch (OperationCanceledException) when (runCt.IsCancellationRequested)
        {
            CancelledBehindASearch = true;
            throw;
        }
    }

    private async Task<MonitorRefusalKind?> ActOnOneAsync(int coveId, CancellationToken entityCt)
    {
        if (await TargetAsync(entityCt).ConfigureAwait(false) is not { } resolved)
        {
            return MonitorRefusalKind.NotConfigured;
        }

        resolved.Unanswered.ThrowIfStopped();

        var (view, listedScenesUnmarked, alreadyInThatState) =
            await ActOnResolvedAsync(coveId, resolved, entityCt).ConfigureAwait(false);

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
            Linking.Monitored(coveId, listedScenesUnmarked);
        }

        return view.Refusal;
    }

    // The same path the single-entity route takes, so a selection cannot behave differently from
    // a click. A refusal is answered per entity there rather than failing the batch.
    private async Task<MonitorResolution> ActOnResolvedAsync(
        int coveId, WhisparrTarget resolved, CancellationToken entityCt)
    {
        var monitoring = services.GetRequiredService<EntityMonitoring>();
        var entity = new MonitoredEntity(batch.Kind, coveId);

        return batch.Verb switch
        {
            MonitorBulkVerb.Monitor => await monitoring.MonitorAsync(
                entity,
                resolved,
                batch.Scope ?? MonitorScope.FutureScenes,
                addCt => services.GetRequiredService<AddDefaultsResolver>()
                    .ForEntityInRunAsync(resolved, entity, addCt),
                entityCt).ConfigureAwait(false),
            MonitorBulkVerb.Unmonitor => await monitoring.UnmonitorAsync(
                batch.Kind, coveId, resolved, entityCt).ConfigureAwait(false),
            MonitorBulkVerb.SearchAllMonitored
                => throw new InvalidOperationException("One command searches the whole selection."),
            _ => throw new UnreachableException(),
        };
    }
}
