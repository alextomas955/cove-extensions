using WhisparrSync.Connection;
using WhisparrSync.Contracts;
using WhisparrSync.Identity;
using WhisparrSync.Refusals;
using WhisparrSync.Whisparr;

namespace WhisparrSync.Monitoring;

// ListedScenesUnmarked is true where the whole back catalogue was asked for of an entity the
// instance already held. The instance applies the entity's flag only to scenes it adds from then
// on, so the scenes it already lists stay unmonitored until each is marked. An entity already
// monitored at that scope answers true as well: the run that marks its scenes may have stopped
// early, and asking again is how a person repeats it.
// AlreadyInThatState is true where the entity needed no change, so nothing was sent for it.
internal sealed record MonitorResolution(
    EntityMonitoringView View, bool ListedScenesUnmarked, bool AlreadyInThatState = false)
{
    public static implicit operator MonitorResolution(EntityMonitoringView view) => new(view, false);
}

/// <summary>Reads and changes whether Whisparr monitors one studio or performer.</summary>
/// <remarks>A click and a selection both come through here, so the two cannot behave differently.</remarks>
internal sealed class EntityMonitoring(EntityIdentityPort identities, HeldEntityReader entities)
{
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

        // Not held is not a refusal: the instance holds no entry, so the entity is simply not monitored
        // yet.
        if (read.NotFound)
        {
            return EntityMonitoringView.State(kind, present: false, monitored: false, scope: null);
        }

        return read.Value is { } held
            ? EntityMonitoringView.State(kind, present: true, held.Monitored, held.ScopeInForce) with
            {
                WhisparrUrl = WhisparrWebPage.Entity(target.PageAddress, kind, foreignId),
                ReadsCatalogue = held.ReadsCatalogue,
            }
            : EntityMonitoringView.Refused(kind, Refusal.OfRead(read));
    }

    // The scope reaches the instance through the add, or for a studio it already holds through the
    // scope write, and is never answered from here: every branch answers what a read reports.
    internal async Task<MonitorResolution> MonitorAsync(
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
        if (read.Value is { } held)
        {
            return await MonitorHeldEntityAsync(kind, foreignId, held, scope, target, ct)
                .ConfigureAwait(false);
        }

        if (!read.NotFound)
        {
            return EntityMonitoringView.Refused(kind, Refusal.OfRead(read));
        }

        var defaults = await readDefaults(ct).ConfigureAwait(false);
        if (defaults.Value is not { } composeWith)
        {
            return EntityMonitoringView.Refused(kind, defaults.Refusal);
        }

        var added = target.Counted(
            await target.Instance.AddMonitoredEntityAsync(kind, foreignId, scope, composeWith, ct)
                .ConfigureAwait(false));

        if (!added.Taken)
        {
            return EntityMonitoringView.Refused(kind, Refusal.OfWrite(added));
        }

        await RequestCatalogueReadAfterAddAsync(kind, added.Value, target, ct).ConfigureAwait(false);
        return await ReadBackMonitoredAsync(kind, foreignId, scope, target, ct).ConfigureAwait(false);
    }

    // The flag goes through the editor resource with whisparrMonitorNewItems set beside it, so an
    // entity added without monitoring becomes one that wants what arrives. The editor leaves an unset
    // field alone, so the entity keeps its own profile, root folder and tags. A flip asks the instance
    // to read the entity's catalogue, because the instance reads it unprompted only on an add and on
    // its daily refresh.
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
            return EntityMonitoringView.Refused(kind, MonitorRefusalKind.InstanceRefused);
        }

        var wasMonitored = held.Monitored;
        var changesScope = ExpressesAScope(kind) && held.Scope != scope;

        if (wasMonitored && !changesScope)
        {
            // Nothing is sent, so the read in hand is the state.
            return new MonitorResolution(
                EntityMonitoringView.State(
                    kind,
                    present: true,
                    monitored: true,
                    held.Scope),
                CoversTheBackCatalogue(kind, scope),
                AlreadyInThatState: true);
        }

        var sent = target.Counted(
            await ((wasMonitored, changesScope) switch
            {
                (true, _) => target.Instance.SetStudioScopeAsync(entityId, scope, ct),
                (_, true) => target.Instance.MonitorStudioAtAsync(entityId, scope, ct),
                _ => target.Instance.SetEntityMonitoredAsync(kind, entityId, monitored: true, ct),
            }).ConfigureAwait(false));
        if (!sent.Taken)
        {
            return EntityMonitoringView.Refused(kind, Refusal.OfWrite(sent));
        }

        // Classified from a read for the same reason the add branch is, stated at ReadBackMonitoredAsync.
        var view = await ReadBackMonitoredAsync(kind, foreignId, scope, target, ct)
            .ConfigureAwait(false);

        if (view.Refusal is not MonitorRefusalKind.None)
        {
            return view;
        }

        if (!wasMonitored)
        {
            // Its answer is not read: the monitor is what was asked, and the instance's daily
            // refresh reads the catalogue anyway.
            target.Counted(
                await target.Instance.RefreshCatalogueAsync(kind, entityId, ct).ConfigureAwait(false));
        }

        return new MonitorResolution(view, CoversTheBackCatalogue(kind, scope));
    }

    // The instance queues this read itself when it adds an entity, except for a studio while its
    // migration from an older Whisparr is unfinished. A linking run waits only for a read it can see
    // pending, so without one it links against an empty catalogue. The instance folds a request for
    // a read already queued or running into that read. Its answer is not read: the instance's daily
    // refresh reads the catalogue anyway.
    internal static async Task RequestCatalogueReadAfterAddAsync(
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

    // A performer expresses no scope, so monitoring one always covers its back catalogue.
    private static bool CoversTheBackCatalogue(WhisparrEntityKind kind, MonitorScope scope)
        => !ExpressesAScope(kind) || scope == MonitorScope.AllScenes;

    // The evidence a write took effect is a later read, not the write's own status: the instance
    // answers an add it did not understand with a created status and an echo whose monitored field
    // is dropped. A read that failed or cannot be classified is a refusal too, since what the
    // instance holds is then unknown.
    // The refusal answered is InstanceDidNotReportTheChange rather than the one a read's own
    // classification names, because a write was already accepted here and the other kinds say
    // nothing happened. A studio read back at another scope than the one asked is that refusal too.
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

        if (read.Value is { Monitored: true } held && (held.Scope is null || held.Scope == scope))
        {
            return EntityMonitoringView.State(kind, present: true, monitored: true, held.Scope);
        }

        return EntityMonitoringView.Refused(
            kind,
            read.Outcome is WhisparrOutcome.TooLarge
                ? MonitorRefusalKind.AnswerTooLargeToRead
                : MonitorRefusalKind.InstanceDidNotReportTheChange);
    }

    // The field a narrower scope is carried in exists on the studio resource only.
    internal static bool ExpressesAScope(WhisparrEntityKind kind)
        => kind == WhisparrEntityKind.Studio;

    // Separate from the route so the bulk path reaches the same statement of the verb. Two
    // statements of one gesture is how a selection comes to behave differently from a click.
    internal async Task<MonitorResolution> UnmonitorAsync(
        WhisparrEntityKind kind,
        int coveId,
        WhisparrTarget target,
        CancellationToken ct)
    {
        var alreadyUnmonitored = false;
        var view = await ChangeHeldAsync(kind, coveId, target, Unmonitoring, ct).ConfigureAwait(false);
        return new MonitorResolution(view, ListedScenesUnmarked: false, alreadyUnmonitored);

        async Task<EntityMonitoringView> Unmonitoring(
            int entityId, bool monitored, CancellationToken changeCt)
        {
            // Present in both arms: this runs only where the read above classified the entity as
            // held.
            if (!monitored)
            {
                alreadyUnmonitored = true;
                return EntityMonitoringView.State(kind, present: true, monitored: false, scope: null);
            }

            var flipped = target.Counted(
                await target.Instance.SetEntityMonitoredAsync(kind, entityId, monitored: false, changeCt)
                    .ConfigureAwait(false));

            return flipped.Taken
                ? EntityMonitoringView.State(kind, present: true, monitored: false, scope: null)
                : EntityMonitoringView.Refused(kind, Refusal.OfWrite(flipped));
        }
    }

    // An entity the instance holds no entry for is already not monitored, so that answers the state
    // rather than a refusal.
    internal async Task<EntityMonitoringView> ChangeHeldAsync(
        WhisparrEntityKind kind,
        int coveId,
        WhisparrTarget target,
        Func<int, bool, CancellationToken, Task<EntityMonitoringView>> change,
        CancellationToken ct)
    {
        var reading = await entities.ReadAsync(kind, coveId, target, ct)
            .ConfigureAwait(false);

        return reading switch
        {
            { Value: { } entity } => await change(
                    entity.EntityId, entity.State.Monitored, ct)
                .ConfigureAwait(false),
            { Refusal.Kind: MonitorRefusalKind.InstanceHoldsNoSuchEntity }
                => EntityMonitoringView.State(kind, present: false, monitored: false, scope: null),
            _ => NotHeldBecause(kind, reading.Refusal, target),
        };
    }

    // A refusal from the entity's own links names the source they were read in.
    internal static EntityMonitoringView NotHeldBecause(
        WhisparrEntityKind kind, Refusal refusal, WhisparrTarget target)
        => refusal.Kind is MonitorRefusalKind.NoIdentityInThisNamespace
            or MonitorRefusalKind.SeveralIdentitiesInThisNamespace
                ? EntityMonitoringView.Unidentified(kind, refusal.Kind, target.Source)
                : EntityMonitoringView.Refused(kind, refusal);
}
