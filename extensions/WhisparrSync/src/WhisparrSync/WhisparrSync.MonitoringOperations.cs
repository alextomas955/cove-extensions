using WhisparrSync.Contracts;
using WhisparrSync.Monitoring;
using WhisparrSync.Refusals;
using WhisparrSync.Whisparr;

namespace WhisparrSync;

public sealed partial class WhisparrSync
{
    private static async Task<EntityMonitoringView> ReadResolvedAsync(
        WhisparrEntityKind kind,
        int coveId,
        MonitoringTarget target,
        EntityIdentityPort identities,
        CancellationToken ct)
    {
        if (target.SourceRead.Outcome is WhisparrOutcome.NoAnswer)
        {
            return EntityMonitoringView.Refused(kind, MonitorRefusalKind.DidNotReachWhisparr);
        }

        var identity = await IdentityOfAsync(identities, kind, coveId, target, ct)
            .ConfigureAwait(false);

        if (identity.ForeignId is not { } foreignId)
        {
            return EntityMonitoringView.Unidentified(kind, identity.Refusal, target.Source);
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

    // ListedScenesUnmarked is true where the whole back catalogue was asked for of an entity the
    // instance already held. The instance applies the entity's flag only to scenes it adds from then
    // on, so the scenes it already lists stay unmonitored until each is marked. An entity already
    // monitored at that scope answers true as well: the run that marks its scenes may have stopped
    // early, and asking again is how a person repeats it.
    // AlreadyInThatState is true where the entity needed no change, so nothing was sent for it.
    private sealed record MonitorResolution(
        EntityMonitoringView View, bool ListedScenesUnmarked, bool AlreadyInThatState = false)
    {
        public static implicit operator MonitorResolution(EntityMonitoringView view) => new(view, false);
    }

    // The scope reaches the instance through the add, or for a studio it already holds through the
    // scope write, and is never answered from here: every branch answers what a read reports.
    private static async Task<MonitorResolution> MonitorResolvedAsync(
        MonitoredEntity entity,
        MonitoringTarget target,
        EntityIdentityPort identities,
        MonitorScope scope,
        Func<AddDefaults, IReadOnlyList<OfferedRootFolder>, CancellationToken, Task<AddDefaultsResolution>> composeAdd,
        CancellationToken ct)
    {
        var (kind, coveId) = entity;
        var identity = await IdentityOfAsync(identities, kind, coveId, target, ct)
            .ConfigureAwait(false);

        if (identity.ForeignId is not { } foreignId)
        {
            return EntityMonitoringView.Unidentified(kind, identity.Refusal, target.Source);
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

        var defaults = await ReadAddDefaultsAsync(target, composeAdd, ct).ConfigureAwait(false);
        if (defaults.Defaults is not { } composeWith)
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

    // The instance queues this read itself when it adds an entity, except for a studio while its
    // migration from an older Whisparr is unfinished. A linking run waits only for a read it can see
    // pending, so without one it links against an empty catalogue. The instance folds a request for
    // a read already queued or running into that read. Its answer is not read: the instance's daily
    // refresh reads the catalogue anyway.
    private static async Task RequestCatalogueReadAfterAddAsync(
        WhisparrEntityKind kind,
        int? addedId,
        MonitoringTarget target,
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
        MonitoringTarget target,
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
    private static bool ExpressesAScope(WhisparrEntityKind kind)
        => kind == WhisparrEntityKind.Studio;

    private sealed record HeldEntity(int EntityId, EntityOnInstance State);

    // Held is null on a refusal, and Refusal then says why. Unidentified marks a refusal from
    // resolving the entity's own links rather than one from the instance.
    private sealed record HeldEntityReading(
        HeldEntity? Held, MonitorRefusalKind Refusal, bool Unidentified = false);

    // Identity is resolved first, so a refusal costs no outbound request. The instance-side row id is
    // read from the entity's own record rather than substituted: it exists only for an entity the
    // instance holds.
    private static async Task<HeldEntityReading> ReadHeldEntityAsync(
        WhisparrEntityKind kind,
        int coveId,
        MonitoringTarget target,
        EntityIdentityPort identities,
        CancellationToken ct)
    {
        var identity = await IdentityOfAsync(identities, kind, coveId, target, ct)
            .ConfigureAwait(false);

        if (identity.ForeignId is not { } named)
        {
            return new HeldEntityReading(null, identity.Refusal, Unidentified: true);
        }

        var read = target.Counted(
            await target.Instance.ReadEntityAsync(kind, named, ct).ConfigureAwait(false));
        if (read.NotFound)
        {
            return new HeldEntityReading(null, MonitorRefusalKind.InstanceHoldsNoSuchEntity);
        }

        if (read.Value is not { } state)
        {
            return new HeldEntityReading(null, Refusal.OfRead(read));
        }

        return state.EntityId is { } entityId
            ? new HeldEntityReading(new HeldEntity(entityId, state), MonitorRefusalKind.None)
            : new HeldEntityReading(null, MonitorRefusalKind.InstanceRefused);
    }

    // An entity the instance holds no entry for is already not monitored, so that answers the state
    // rather than a refusal.
    private static async Task<EntityMonitoringView> ChangingHeldEntityAsync(
        WhisparrEntityKind kind,
        int coveId,
        MonitoringTarget target,
        EntityIdentityPort identities,
        Func<int, bool, CancellationToken, Task<EntityMonitoringView>> change,
        CancellationToken ct)
    {
        var reading = await ReadHeldEntityAsync(kind, coveId, target, identities, ct)
            .ConfigureAwait(false);

        return reading switch
        {
            { Held: { } held } => await change(
                    held.EntityId, held.State.Monitored, ct)
                .ConfigureAwait(false),
            { Unidentified: true }
                => EntityMonitoringView.Unidentified(kind, reading.Refusal, target.Source),
            { Refusal: MonitorRefusalKind.InstanceHoldsNoSuchEntity }
                => EntityMonitoringView.State(kind, present: false, monitored: false, scope: null),
            _ => EntityMonitoringView.Refused(kind, reading.Refusal),
        };
    }

    // The flag goes through the editor resource with whisparrMonitorNewItems set beside it, so an
    // entity added without monitoring becomes one that wants what arrives. The editor leaves an unset
    // field alone, so the entity keeps its own profile, root folder and tags. A flip asks the instance to read the entity's catalogue, because the
    // instance reads it unprompted only on an add and on its daily refresh.
    private static async Task<MonitorResolution> MonitorHeldEntityAsync(
        WhisparrEntityKind kind,
        string foreignId,
        EntityOnInstance held,
        MonitorScope scope,
        MonitoringTarget target,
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
}
