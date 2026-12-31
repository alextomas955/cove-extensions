using WhisparrSync.Connection;
using WhisparrSync.Contracts;
using WhisparrSync.Identity;
using WhisparrSync.Refusals;
using WhisparrSync.Whisparr;

namespace WhisparrSync.Monitoring;

// AlreadyInThatState is true where nothing was sent, because the entity needed no change.
internal sealed record MonitorResolution(EntityMonitoringView View, bool AlreadyInThatState = false)
{
    public static implicit operator MonitorResolution(EntityMonitoringView view) => new(view);
}

/// <summary>
/// Reads and changes whether Whisparr monitors one studio or performer. A click and a selection
/// both come through here, so the two cannot behave differently.
/// </summary>
internal sealed class EntityMonitoring(
    EntityIdentityPort identities, HeldEntityReader entities, StudioChanges changes)
{
    // Whether older scenes stay listed, read once for a run. Null until Whisparr answered.
    private RefusalKind? _olderScenes;

    internal async Task<EntityMonitoringView> ReadAsync(
        WhisparrEntityKind kind,
        int coveId,
        WhisparrTarget target,
        CancellationToken ct)
    {
        var identity = await target.IdentityOfAsync(identities, kind, coveId, ct)
            .ConfigureAwait(false);

        if (identity.Value is not { } foreignId)
        {
            return EntityMonitoringView.Unidentified(kind, identity.Refusal.Kind, target.Source);
        }

        var read = target.Counted(
            await target.Instance.ReadEntityAsync(kind, foreignId, ct).ConfigureAwait(false));

        // Not held is not a refusal: the entity is simply not monitored yet.
        if (read.NotFound)
        {
            return EntityMonitoringView.State(kind, present: false, monitored: false, scope: null);
        }

        return read.Value is { } held
            ? EntityMonitoringView.State(kind, present: true, held.Monitored, held.ScopeInForce) with
            {
                WhisparrUrl = WhisparrWebPage.Entity(target.PageAddress, kind, foreignId),
                ReadsCatalogue = held.ReadsCatalogue,
                QualityProfileId = held.QualityProfileId,
                SearchName = held.SearchName,
            }
            : EntityMonitoringView.Refused(kind, Refusal.OfRead(read));
    }

    // The answer is always what a read reports, never the scope that was asked for.
    internal Task<MonitorResolution> MonitorAsync(
        MonitoredEntity entity,
        WhisparrTarget target,
        MonitorScope scope,
        Func<CancellationToken, Task<Resolved<AddDefaults>>> readDefaults,
        CancellationToken ct)
        => changes.RunAsync(entity.Kind, token => MonitorAloneAsync(entity, target, scope, readDefaults, token), ct);

    private async Task<MonitorResolution> MonitorAloneAsync(
        MonitoredEntity entity,
        WhisparrTarget target,
        MonitorScope scope,
        Func<CancellationToken, Task<Resolved<AddDefaults>>> readDefaults,
        CancellationToken ct)
    {
        var (kind, coveId) = entity;
        var identity = await target.IdentityOfAsync(identities, kind, coveId, ct)
            .ConfigureAwait(false);

        if (identity.Value is not { } foreignId)
        {
            return EntityMonitoringView.Unidentified(kind, identity.Refusal.Kind, target.Source);
        }

        var read = target.Counted(
            await target.Instance.ReadEntityAsync(kind, foreignId, ct).ConfigureAwait(false));
        if (read.Value is null && !read.NotFound)
        {
            return EntityMonitoringView.Refused(kind, Refusal.OfRead(read));
        }

        AddDefaults? composeWith = null;
        if (read.NotFound)
        {
            var defaults = await readDefaults(ct).ConfigureAwait(false);
            composeWith = defaults.Value;
            if (composeWith is null)
            {
                return EntityMonitoringView.Refused(kind, defaults.Refusal);
            }
        }

        if (scope is MonitorScope.FutureScenes
            && await KeepOlderScenesListedAsync(target, ct).ConfigureAwait(false)
                is var olderScenes and not RefusalKind.None)
        {
            return EntityMonitoringView.Refused(kind, olderScenes);
        }

        if (read.Value is { } held)
        {
            return await MonitorHeldEntityAsync(kind, foreignId, held, scope, target, ct)
                .ConfigureAwait(false);
        }

        var added = target.Counted(
            await target.Instance.AddMonitoredEntityAsync(kind, foreignId, scope, composeWith!, ct)
                .ConfigureAwait(false));

        if (!added.Taken)
        {
            return EntityMonitoringView.Refused(kind, Refusal.OfWrite(added));
        }

        await RequestCatalogueReadAfterAddAsync(kind, added.Value, target, ct).ConfigureAwait(false);
        return await ReadBackMonitoredAsync(kind, foreignId, scope, target, ct).ConfigureAwait(false);
    }

    // Before any start date is set, or Whisparr puts the older scenes on its exclusion list. An
    // answer that did not arrive is asked for again at the next entity, so a run counts it.
    private async Task<RefusalKind> KeepOlderScenesListedAsync(WhisparrTarget target, CancellationToken ct)
    {
        if (_olderScenes is { } known)
        {
            return known;
        }

        var named = target.Counted(
            await target.Instance.NameStartDateTagsAsync(ct).ConfigureAwait(false));
        if (named.Outcome is WhisparrOutcome.NoAnswer)
        {
            return RefusalKind.DidNotReachWhisparr;
        }

        var olderScenes = named.Taken ? RefusalKind.None : RefusalKind.StartDateHasNoTag;
        _olderScenes = olderScenes;
        return olderScenes;
    }

    // The editor sets whisparrMonitorNewItems beside the flag, so an entity that was only tracked
    // then wants what arrives. It leaves an unset field alone, so the profile, root folder and tags
    // stay. Whisparr reads a catalogue by itself only on an add and on its daily refresh, so this
    // asks for one.
    private static async Task<MonitorResolution> MonitorHeldEntityAsync(
        WhisparrEntityKind kind,
        string foreignId,
        EntityOnInstance held,
        MonitorScope scope,
        WhisparrTarget target,
        CancellationToken ct)
    {
        if (held.EntityId is not { } entityId)
        {
            return EntityMonitoringView.Refused(kind, RefusalKind.InstanceRefused);
        }

        var wasMonitored = held.Monitored;
        var hasScope = held.Scope == scope;

        if (wasMonitored && hasScope)
        {
            return new MonitorResolution(
                EntityMonitoringView.State(
                    kind,
                    present: true,
                    monitored: true,
                    held.Scope),
                AlreadyInThatState: true);
        }

        // An unmonitored entity keeps its start date. New releases are the ones from today, so an old
        // date is set again.
        var sent = target.Counted(
            await (hasScope && scope is MonitorScope.AllScenes
                ? target.Instance.SetEntityMonitoredAsync(kind, entityId, monitored: true, ct)
                : target.Instance.MonitorEntityAtAsync(kind, entityId, scope, ct))
                .ConfigureAwait(false));
        if (!sent.Taken)
        {
            return EntityMonitoringView.Refused(kind, Refusal.OfWrite(sent));
        }

        var view = await ReadBackMonitoredAsync(kind, foreignId, scope, target, ct)
            .ConfigureAwait(false);

        if (view.Refusal.Kind is not RefusalKind.None)
        {
            return view;
        }

        if (!wasMonitored)
        {
            // Its answer is not read: Whisparr's daily refresh reads the catalogue anyway.
            target.Counted(
                await target.Instance.RefreshCatalogueAsync(kind, entityId, ct).ConfigureAwait(false));
        }

        return view;
    }

    // Whisparr queues this read itself when it adds an entity, except for a studio while its
    // migration from an older Whisparr is unfinished. A linking run waits only for a read it can
    // see pending, so without one it links against an empty catalogue. Whisparr folds a request for
    // a read already queued or running into that read.
    private static async Task RequestCatalogueReadAfterAddAsync(
        WhisparrEntityKind kind,
        int? addedId,
        WhisparrTarget target,
        CancellationToken ct)
    {
        if (addedId is { } entityId)
        {
            target.Counted(
                await target.Instance.RefreshCatalogueAsync(kind, entityId, ct).ConfigureAwait(false));
        }
    }

    // Only a later read shows that a write took effect: Whisparr answers an add it did not
    // understand with a created status and an echo without the monitored field.
    //
    // A failed read answers InstanceDidNotReportTheChange, because the other kinds say nothing
    // happened and a write was already accepted here. So does an entity read back at another scope.
    // An answer past the read bound keeps its own kind, which claims nothing about the change.
    private static async Task<EntityMonitoringView> ReadBackMonitoredAsync(
        WhisparrEntityKind kind,
        string foreignId,
        MonitorScope scope,
        WhisparrTarget target,
        CancellationToken ct)
    {
        var read = target.Counted(
            await target.Instance.ReadEntityAsync(kind, foreignId, ct).ConfigureAwait(false));

        if (read.Value?.ScopeInForce == scope)
        {
            return EntityMonitoringView.State(kind, present: true, monitored: true, scope);
        }

        return EntityMonitoringView.Refused(
            kind,
            read.Outcome is WhisparrOutcome.TooLarge
                ? RefusalKind.AnswerTooLargeToRead
                : RefusalKind.InstanceDidNotReportTheChange);
    }

    /// <summary>
    /// Has Whisparr list the scenes of the entity and want none of them. One whose scenes Whisparr
    /// already reads keeps its monitoring.
    /// </summary>
    internal Task<Refusal> TrackAsync(
        MonitoredEntity entity,
        WhisparrTarget target,
        Func<CancellationToken, Task<Resolved<AddDefaults>>> readDefaults,
        CancellationToken ct)
        => changes.RunAsync(entity.Kind, token => TrackAloneAsync(entity, target, readDefaults, token), ct);

    private async Task<Refusal> TrackAloneAsync(
        MonitoredEntity entity,
        WhisparrTarget target,
        Func<CancellationToken, Task<Resolved<AddDefaults>>> readDefaults,
        CancellationToken ct)
    {
        var (kind, coveId) = entity;
        var identity = await target.IdentityOfAsync(identities, kind, coveId, ct).ConfigureAwait(false);
        if (identity.Value is not { } foreignId)
        {
            return identity.Refusal;
        }

        var read = target.Counted(
            await target.Instance.ReadEntityAsync(kind, foreignId, ct).ConfigureAwait(false));
        if (read.Value is null && !read.NotFound)
        {
            return Refusal.OfRead(read);
        }

        return read.Value is { } held
            ? await TrackHeldEntityAsync(kind, held, target, ct).ConfigureAwait(false)
            : await AddTrackedAsync().ConfigureAwait(false);

        async Task<Refusal> AddTrackedAsync()
        {
            var defaults = await readDefaults(ct).ConfigureAwait(false);
            if (defaults.Value is not { } composeWith)
            {
                return defaults.Refusal;
            }

            var added = target.Counted(
                await target.Instance.TrackCatalogueAsync(kind, foreignId, composeWith, ct).ConfigureAwait(false));
            if (added.Taken)
            {
                await RequestCatalogueReadAfterAddAsync(kind, added.Value, target, ct).ConfigureAwait(false);
            }

            return Refusal.OfWrite(added);
        }
    }

    // Whisparr reads a held entity's catalogue by itself only on its daily refresh, so it is asked
    // to read it now.
    private static async Task<RefusalKind> TrackHeldEntityAsync(
        WhisparrEntityKind kind,
        EntityOnInstance held,
        WhisparrTarget target,
        CancellationToken ct)
    {
        if (held.ReadsCatalogue == true)
        {
            return RefusalKind.None;
        }

        if (held.EntityId is not { } entityId)
        {
            return RefusalKind.InstanceRefused;
        }

        var tracked = target.Counted(
            await target.Instance.TrackHeldEntityAsync(kind, entityId, ct).ConfigureAwait(false));
        if (tracked.Taken)
        {
            target.Counted(
                await target.Instance.RefreshCatalogueAsync(kind, entityId, ct).ConfigureAwait(false));
        }

        return Refusal.OfWrite(tracked);
    }

    internal async Task<MonitorResolution> UnmonitorAsync(
        WhisparrEntityKind kind,
        int coveId,
        WhisparrTarget target,
        CancellationToken ct)
    {
        var alreadyUnmonitored = false;
        var view = await changes
            .RunAsync(kind, token => ChangeHeldAsync(kind, coveId, target, Unmonitoring, token), ct)
            .ConfigureAwait(false);
        return new MonitorResolution(view, alreadyUnmonitored);

        async Task<EntityMonitoringView> Unmonitoring(HeldEntity held, CancellationToken changeCt)
        {
            if (!held.State.Monitored)
            {
                alreadyUnmonitored = true;
                return EntityMonitoringView.State(kind, present: true, monitored: false, scope: null);
            }

            var flipped = target.Counted(
                await target.Instance.SetEntityMonitoredAsync(kind, held.EntityId, monitored: false, changeCt)
                    .ConfigureAwait(false));
            return flipped.Taken
                ? EntityMonitoringView.State(kind, present: true, monitored: false, scope: null)
                : EntityMonitoringView.Refused(kind, Refusal.OfWrite(flipped));
        }
    }

    // An entity Whisparr holds no entry for is already not monitored, so that answers the state and
    // not a refusal.
    internal async Task<EntityMonitoringView> ChangeHeldAsync(
        WhisparrEntityKind kind,
        int coveId,
        WhisparrTarget target,
        Func<HeldEntity, CancellationToken, Task<EntityMonitoringView>> change,
        CancellationToken ct)
    {
        var reading = await entities.ReadAsync(kind, coveId, target, ct)
            .ConfigureAwait(false);

        return reading switch
        {
            { Value: { } entity } => await change(entity, ct).ConfigureAwait(false),
            { Refusal.Kind: RefusalKind.InstanceHoldsNoSuchEntity }
                => EntityMonitoringView.State(kind, present: false, monitored: false, scope: null),
            _ => NotHeldBecause(kind, reading.Refusal, target),
        };
    }

    // A refusal from the entity's own links names the source they were read in.
    internal static EntityMonitoringView NotHeldBecause(
        WhisparrEntityKind kind, Refusal refusal, WhisparrTarget target)
        => refusal.Kind is RefusalKind.NoIdentityInThisNamespace
            or RefusalKind.SeveralIdentitiesInThisNamespace
                ? EntityMonitoringView.Unidentified(kind, refusal.Kind, target.Source)
                : EntityMonitoringView.Refused(kind, refusal);
}
