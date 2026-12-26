using Microsoft.Extensions.Logging;
using WhisparrSync.Contracts;
using WhisparrSync.Monitoring;
using WhisparrSync.Whisparr;

namespace WhisparrSync;

public sealed partial class WhisparrSync
{
    private static async Task<EntityMonitoringView> ReadResolvedAsync(
        WhisparrEntityKind kind,
        int coveId,
        MonitoringTarget target,
        IEntityIdentityPort identities,
        ILogger log,
        CancellationToken ct)
    {
        if (!target.SourceAnswered)
        {
            return EntityMonitoringView.Refused(kind, MonitorRefusalKind.DidNotReachWhisparr);
        }

        var identity = await IdentityOfAsync(identities, kind, coveId, target, ct)
            .ConfigureAwait(false);

        if (identity.ForeignId is not { } foreignId)
        {
            return EntityMonitoringView.Unidentified(kind, identity.Refusal, target.Source);
        }

        var read = await ContainedAsync(
            () => target.Instance.ReadEntityAsync(kind, foreignId, ct), target, log, ct)
            .ConfigureAwait(false);

        if (read is null)
        {
            return EntityMonitoringView.Refused(kind, MonitorRefusalKind.DidNotReachWhisparr);
        }

        var answer = MonitoringProjector.Classify(read);
        return answer.Reading switch
        {
            // Not held is not a refusal: the instance holds no entry, so the entity is simply not
            // monitored yet.
            MonitoringProjector.EntityReading.NotHeld
                => EntityMonitoringView.State(kind, present: false, monitored: false, scope: null),
            MonitoringProjector.EntityReading.Held => Held(read.Body),
            _ => EntityMonitoringView.Refused(kind, RefusalIn(answer)),
        };

        EntityMonitoringView Held(string body)
        {
            var monitored = MonitoringProjector.MonitoredIn(body);
            return EntityMonitoringView.State(
                kind, present: true, monitored, MonitoringProjector.ScopeIn(kind, monitored, body))
                with
            {
                WhisparrUrl = WhisparrWebPage.Entity(target.PageAddress, kind, foreignId),
                ReadsCatalogue = MonitoringProjector.ReadsCatalogueIn(body),
            };
        }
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
        IEntityIdentityPort identities,
        ILogger log,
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

        var read = await ContainedAsync(
            () => target.Instance.ReadEntityAsync(kind, foreignId, ct), target, log, ct)
            .ConfigureAwait(false);
        if (read is null)
        {
            return EntityMonitoringView.Refused(kind, MonitorRefusalKind.DidNotReachWhisparr);
        }

        var answer = MonitoringProjector.Classify(read);
        switch (answer.Reading)
        {
            case MonitoringProjector.EntityReading.Held:
                return await MonitorHeldEntityAsync(
                        kind, foreignId, read.Body, scope, target, log, ct)
                    .ConfigureAwait(false);
            case MonitoringProjector.EntityReading.NotHeld:
                break;
            default:
                return EntityMonitoringView.Refused(kind, RefusalIn(answer));
        }

        var defaults = await ReadAddDefaultsAsync(target, log, composeAdd, ct).ConfigureAwait(false);
        if (defaults.Defaults is not { } composeWith)
        {
            return EntityMonitoringView.Refused(kind, defaults.Refusal);
        }

        var added = await ContainedAsync(
            () => target.Instance.AddMonitoredEntityAsync(kind, foreignId, scope, composeWith, ct),
            target,
            log,
            ct).ConfigureAwait(false);

        if (added is null)
        {
            return EntityMonitoringView.Refused(kind, MonitorRefusalKind.DidNotReachWhisparr);
        }

        var refused = added.Outcome();
        if (refused != MonitorRefusalKind.None)
        {
            return EntityMonitoringView.Refused(kind, refused);
        }

        await RequestCatalogueReadAfterAddAsync(kind, added.Body, target, log, ct)
            .ConfigureAwait(false);
        return await ReadBackMonitoredAsync(kind, foreignId, scope, target, log, ct)
            .ConfigureAwait(false);
    }

    // The instance queues this read itself when it adds an entity, except for a studio while its
    // migration from an older Whisparr is unfinished. A linking run waits only for a read it can see
    // pending, so without one it links against an empty catalogue. The instance folds a request for
    // a read already queued or running into that read. Its answer is not read: the instance's daily
    // refresh reads the catalogue anyway.
    private static async Task RequestCatalogueReadAfterAddAsync(
        WhisparrEntityKind kind,
        string addAnswer,
        MonitoringTarget target,
        ILogger log,
        CancellationToken ct)
    {
        if (MonitoringProjector.EntityIdIn(addAnswer) is { } entityId)
        {
            await ContainedAsync(
                () => target.Instance.RefreshCatalogueAsync(kind, entityId, ct), target, log, ct)
                .ConfigureAwait(false);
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
        ILogger log,
        CancellationToken ct)
    {
        var read = await ContainedAsync(
            () => target.Instance.ReadEntityAsync(kind, foreignId, ct), target, log, ct)
            .ConfigureAwait(false);

        if (read is null)
        {
            return EntityMonitoringView.Refused(
                kind, MonitorRefusalKind.InstanceDidNotReportTheChange);
        }

        var answer = MonitoringProjector.Classify(read);
        var inForce = MonitoringProjector.ScopeIn(kind, monitored: true, read.Body);
        if (answer.Reading == MonitoringProjector.EntityReading.Held
            && MonitoringProjector.MonitoredIn(read.Body)
            && (inForce is null || inForce == scope))
        {
            return EntityMonitoringView.State(kind, present: true, monitored: true, inForce);
        }

        var refusal = answer.Refusal is MonitorRefusalKind.None or MonitorRefusalKind.InstanceRefused
            ? MonitorRefusalKind.InstanceDidNotReportTheChange
            : answer.Refusal;

        return EntityMonitoringView.Refused(kind, refusal);
    }

    // The field a narrower scope is carried in exists on the studio resource only.
    private static bool ExpressesAScope(WhisparrEntityKind kind)
        => kind == WhisparrEntityKind.Studio;

    private sealed record HeldEntity(int EntityId, string Body);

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
        IEntityIdentityPort identities,
        ILogger log,
        CancellationToken ct)
    {
        var identity = await IdentityOfAsync(identities, kind, coveId, target, ct)
            .ConfigureAwait(false);

        if (identity.ForeignId is not { } named)
        {
            return new HeldEntityReading(null, identity.Refusal, Unidentified: true);
        }

        var read = await ContainedAsync(
            () => target.Instance.ReadEntityAsync(kind, named, ct), target, log, ct)
            .ConfigureAwait(false);
        if (read is null)
        {
            return new HeldEntityReading(null, MonitorRefusalKind.DidNotReachWhisparr);
        }

        var answer = MonitoringProjector.Classify(read);
        return answer.Reading == MonitoringProjector.EntityReading.Held
            && MonitoringProjector.EntityIdIn(read.Body) is { } entityId
                ? new HeldEntityReading(
                    new HeldEntity(entityId, read.Body), MonitorRefusalKind.None)
                : new HeldEntityReading(null, RefusalIn(answer));
    }

    // An entity the instance holds no entry for is already not monitored, so that answers the state
    // rather than a refusal.
    private static async Task<EntityMonitoringView> ChangingHeldEntityAsync(
        WhisparrEntityKind kind,
        int coveId,
        MonitoringTarget target,
        IEntityIdentityPort identities,
        ILogger log,
        Func<int, bool, CancellationToken, Task<EntityMonitoringView>> change,
        CancellationToken ct)
    {
        var reading = await ReadHeldEntityAsync(kind, coveId, target, identities, log, ct)
            .ConfigureAwait(false);

        return reading switch
        {
            { Held: { } held } => await change(
                    held.EntityId, MonitoringProjector.MonitoredIn(held.Body), ct)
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
        string body,
        MonitorScope scope,
        MonitoringTarget target,
        ILogger log,
        CancellationToken ct)
    {
        if (MonitoringProjector.EntityIdIn(body) is not { } entityId)
        {
            return EntityMonitoringView.Refused(kind, MonitorRefusalKind.InstanceRefused);
        }

        var wasMonitored = MonitoringProjector.MonitoredIn(body);

        var changesScope = ExpressesAScope(kind)
            && MonitoringProjector.ScopeIn(kind, monitored: true, body) != scope;

        if (wasMonitored && !changesScope)
        {
            // Nothing is sent, so the read in hand is the state.
            return new MonitorResolution(
                EntityMonitoringView.State(
                    kind,
                    present: true,
                    monitored: true,
                    MonitoringProjector.ScopeIn(kind, monitored: true, body)),
                CoversTheBackCatalogue(kind, scope),
                AlreadyInThatState: true);
        }

        var sent = await ContainedAsync(
                () => (wasMonitored, changesScope) switch
                {
                    (true, _) => target.Instance.SetStudioScopeAsync(entityId, scope, ct),
                    (_, true) => target.Instance.MonitorStudioAtAsync(entityId, scope, ct),
                    _ => target.Instance.SetEntityMonitoredAsync(kind, entityId, monitored: true, ct),
                },
                target,
                log,
                ct)
            .ConfigureAwait(false);
        var refused = sent?.Outcome() ?? MonitorRefusalKind.DidNotReachWhisparr;
        if (refused is not MonitorRefusalKind.None)
        {
            return EntityMonitoringView.Refused(kind, refused);
        }

        // Classified from a read for the same reason the add branch is, stated at ReadBackMonitoredAsync.
        var view = await ReadBackMonitoredAsync(kind, foreignId, scope, target, log, ct)
            .ConfigureAwait(false);

        if (view.Refusal is not MonitorRefusalKind.None)
        {
            return view;
        }

        if (!wasMonitored)
        {
            // Its answer is not read: the monitor is what was asked, and the instance's daily
            // refresh reads the catalogue anyway.
            await ContainedAsync(
                () => target.Instance.RefreshCatalogueAsync(kind, entityId, ct), target, log, ct)
                .ConfigureAwait(false);
        }

        return new MonitorResolution(view, CoversTheBackCatalogue(kind, scope));
    }

    // A refusal the answering seam read for itself outranks the status, for the reason
    // MonitoringProjector.Classify states.
    private static MonitorRefusalKind RefusalIn(MonitoringProjector.EntityAnswer answer)
        => (answer.Refusal, answer.Reading) switch
        {
            (not MonitorRefusalKind.None, _) => answer.Refusal,
            (_, MonitoringProjector.EntityReading.NotHeld)
                => MonitorRefusalKind.InstanceHoldsNoSuchEntity,
            (_, MonitoringProjector.EntityReading.Held or MonitoringProjector.EntityReading.Refused)
                => MonitorRefusalKind.InstanceRefused,
            _ => throw new ArgumentOutOfRangeException(
                nameof(answer), answer.Reading, "This reading has no refusal written down for it."),
        };
}
