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
        var identity = await IdentityOfAsync(identities, kind, coveId, target, ct)
            .ConfigureAwait(false);

        if (identity.ForeignId is not { } foreignId)
        {
            return EntityMonitoringView.Unidentified(kind, identity.Refusal, target.Source);
        }

        var read = await ContainedAsync(
            () => HeldActingFor(kind, target)(foreignId).ReadEntity(ct), target, log, ct)
            .ConfigureAwait(false);

        if (read is null)
        {
            return EntityMonitoringView.Refused(kind, MonitorRefusalKind.InstanceRefused);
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
            var presence = MonitoringProjector.PresenceOf(
                MonitoringProjector.EntityReading.Held, body);
            var monitored = presence.Monitored ?? false;
            return EntityMonitoringView.State(
                kind, present: true, monitored, MonitoringProjector.ScopeIn(kind, monitored, body));
        }
    }

    // The scope reaches the instance through the add and is never answered from here: every branch
    // answers what a read reports.
    private static async Task<EntityMonitoringView> MonitorResolvedAsync(
        MonitoredEntity entity,
        MonitoringTarget target,
        IEntityIdentityPort identities,
        ILogger log,
        MonitorScope scope,
        Func<AddDefaults, CancellationToken, Task<EntityAddDefaultsResolution>> composeAdd,
        CancellationToken ct)
    {
        var (kind, coveId) = entity;
        var identity = await IdentityOfAsync(identities, kind, coveId, target, ct)
            .ConfigureAwait(false);

        if (identity.ForeignId is not { } foreignId)
        {
            return EntityMonitoringView.Unidentified(kind, identity.Refusal, target.Source);
        }

        var acting = ActingOn(kind, target, scope, foreignId);
        var read = await ContainedAsync(() => acting.Held.ReadEntity(ct), target, log, ct)
            .ConfigureAwait(false);
        if (read is null)
        {
            return EntityMonitoringView.Refused(kind, MonitorRefusalKind.InstanceRefused);
        }

        var answer = MonitoringProjector.Classify(read);
        switch (answer.Reading)
        {
            case MonitoringProjector.EntityReading.Held:
                return await MonitorHeldEntityAsync(kind, read.Body, target, acting, log, ct)
                    .ConfigureAwait(false);
            case MonitoringProjector.EntityReading.NotHeld:
                break;
            default:
                return EntityMonitoringView.Refused(kind, RefusalIn(answer));
        }

        var defaults = await ReadAddDefaultsAsync(target, log, composeAdd, ct).ConfigureAwait(false);
        if (defaults?.Defaults is not { } composeWith)
        {
            return EntityMonitoringView.Refused(
                kind, defaults?.Refusal ?? MonitorRefusalKind.InstanceRefused);
        }

        var added = await ContainedAsync(
            () => acting.AddMonitored(composeWith, ct), target, log, ct).ConfigureAwait(false);

        if (added is null)
        {
            return EntityMonitoringView.Refused(kind, MonitorRefusalKind.InstanceRefused);
        }

        var refused = MonitoringProjector.Accepted(added);
        return refused != MonitorRefusalKind.None
            ? EntityMonitoringView.Refused(kind, refused)
            : await ReadBackMonitoredAsync(kind, target, acting, log, ct)
                .ConfigureAwait(false);
    }

    // The evidence a write took effect is a later read, not the write's own status: the instance
    // answers an add it did not understand with a created status and an echo whose monitored field
    // is dropped. A read that cannot be classified is a refusal too, since what the instance holds
    // is then unknown.
    // The refusal answered is InstanceDidNotReportTheChange rather than the one a read's own
    // classification names, because a write was already accepted here and the other kinds say
    // nothing happened.
    private static async Task<EntityMonitoringView> ReadBackMonitoredAsync(
        WhisparrEntityKind kind,
        MonitoringTarget target,
        KindActing acting,
        ILogger log,
        CancellationToken ct)
    {
        var read = await ContainedAsync(() => acting.Held.ReadEntity(ct), target, log, ct)
            .ConfigureAwait(false);

        if (read is null)
        {
            return EntityMonitoringView.Refused(kind, MonitorRefusalKind.InstanceRefused);
        }

        var answer = MonitoringProjector.Classify(read);
        if (answer.Reading == MonitoringProjector.EntityReading.Held
            && MonitoringProjector.MonitoredIn(read.Body))
        {
            return EntityMonitoringView.State(
                kind,
                present: true,
                monitored: true,
                MonitoringProjector.ScopeIn(kind, monitored: true, read.Body));
        }

        var refusal = answer.Refusal is MonitorRefusalKind.None
            ? MonitorRefusalKind.InstanceDidNotReportTheChange
            : answer.Refusal;

        return EntityMonitoringView.Refused(kind, refusal);
    }

    // The field a narrower scope is carried in exists on the studio resource only.
    private static bool ExpressesAScope(WhisparrEntityKind kind)
        => kind switch
        {
            WhisparrEntityKind.Studio => true,
            WhisparrEntityKind.Performer => false,
            _ => throw new ArgumentOutOfRangeException(
                nameof(kind), kind, "This is not an entity kind this product expresses."),
        };

    private sealed record HeldEntity(HeldActing Acting, int EntityId, string Body);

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

        var acting = HeldActingFor(kind, target)(named);
        var read = await ContainedAsync(() => acting.ReadEntity(ct), target, log, ct)
            .ConfigureAwait(false);
        if (read is null)
        {
            return new HeldEntityReading(null, MonitorRefusalKind.InstanceRefused);
        }

        var answer = MonitoringProjector.Classify(read);
        return answer.Reading == MonitoringProjector.EntityReading.Held
            && MonitoringProjector.EntityIdIn(read.Body) is { } entityId
                ? new HeldEntityReading(
                    new HeldEntity(acting, entityId, read.Body), MonitorRefusalKind.None)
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
        Func<HeldActing, int, bool, CancellationToken, Task<EntityMonitoringView>> change,
        CancellationToken ct)
    {
        var reading = await ReadHeldEntityAsync(kind, coveId, target, identities, log, ct)
            .ConfigureAwait(false);

        return reading switch
        {
            { Held: { } held } => await change(
                    held.Acting, held.EntityId, MonitoringProjector.MonitoredIn(held.Body), ct)
                .ConfigureAwait(false),
            { Unidentified: true }
                => EntityMonitoringView.Unidentified(kind, reading.Refusal, target.Source),
            { Refusal: MonitorRefusalKind.InstanceHoldsNoSuchEntity }
                => EntityMonitoringView.State(kind, present: false, monitored: false, scope: null),
            _ => EntityMonitoringView.Refused(kind, reading.Refusal),
        };
    }

    // Only the monitored flag is sent. Every other field of the editor resource is left unset,
    // because an unset field is not applied and the held entity keeps its own profile, root folder,
    // tags and date gate.
    private static async Task<EntityMonitoringView> MonitorHeldEntityAsync(
        WhisparrEntityKind kind,
        string body,
        MonitoringTarget target,
        KindActing acting,
        ILogger log,
        CancellationToken ct)
    {
        if (MonitoringProjector.MonitoredIn(body))
        {
            // Nothing is sent, so the read in hand is the state.
            return EntityMonitoringView.State(
                kind,
                present: true,
                monitored: true,
                MonitoringProjector.ScopeIn(kind, monitored: true, body));
        }

        if (MonitoringProjector.EntityIdIn(body) is not { } entityId)
        {
            return EntityMonitoringView.Refused(kind, MonitorRefusalKind.InstanceRefused);
        }

        var flipped = await ContainedAsync(
            () => acting.Held.SetMonitored(entityId, true, ct), target, log, ct).ConfigureAwait(false);

        // Classified from a read for the same reason the add branch is, stated at ReadBackMonitoredAsync.
        if (flipped is null)
        {
            return EntityMonitoringView.Refused(kind, MonitorRefusalKind.InstanceRefused);
        }

        var refused = MonitoringProjector.Accepted(flipped);
        return refused != MonitorRefusalKind.None
            ? EntityMonitoringView.Refused(kind, refused)
            : await ReadBackMonitoredAsync(kind, target, acting, log, ct)
                .ConfigureAwait(false);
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
