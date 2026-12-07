using Microsoft.Extensions.Logging;
using WhisparrSync.Contracts;
using WhisparrSync.Jobs;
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
        Func<string, CancellationToken, Task<WhisparrResponse>> readEntity,
        CancellationToken ct)
    {
        var identity = await IdentityOfAsync(identities, kind, coveId, target, ct)
            .ConfigureAwait(false);

        if (identity.ForeignId is not { } foreignId)
        {
            return EntityMonitoringView.Unidentified(kind, identity.Refusal, target.Source);
        }

        var read = await ContainedAsync(
            () => readEntity(foreignId, ct), target, log, ct).ConfigureAwait(false);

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

    // The scope reaches the instance through actingFor and is never answered from here: every
    // branch answers a read, for the reason ScopeHeld states.
    private static async Task<EntityMonitoringView> MonitorResolvedAsync(
        MonitoredEntity entity,
        MonitoringTarget target,
        IEntityIdentityPort identities,
        ILogger log,
        Func<string, KindActing> actingFor,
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

        var acting = actingFor(foreignId);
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

        var profiles = await ContainedAsync(
            () => target.Instance.ReadQualityProfilesAsync(ct),
            target,
            log,
            ct).ConfigureAwait(false);
        var roots = profiles is null
            ? null
            : await ContainedAsync(
                () => target.Instance.ReadRootFoldersAsync(ct),
                target,
                log,
                ct).ConfigureAwait(false);
        if (profiles is null || roots is null)
        {
            return EntityMonitoringView.Refused(kind, MonitorRefusalKind.InstanceRefused);
        }

        var defaults = AddDefaultsProjector.From(profiles.Body, roots.Body);
        if (defaults.Defaults is not { } runWide)
        {
            return EntityMonitoringView.Refused(kind, defaults.Refusal);
        }

        var composed = await composeAdd(runWide, ct).ConfigureAwait(false);
        if (composed.Defaults is not { } composeWith)
        {
            return EntityMonitoringView.Refused(kind, composed.Refusal);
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

    // Identity is resolved first, so a refusal costs no outbound request.
    // The instance-side row id is read from the entity's own record rather than substituted: it
    // exists only for an entity the instance holds.
    private static async Task<EntityMonitoringView> ChangingHeldEntityAsync(
        WhisparrEntityKind kind,
        int coveId,
        MonitoringTarget target,
        IEntityIdentityPort identities,
        ILogger log,
        Func<HeldActing, int, bool, CancellationToken, Task<EntityMonitoringView>> change,
        CancellationToken ct)
    {
        var identity = await IdentityOfAsync(identities, kind, coveId, target, ct)
            .ConfigureAwait(false);

        if (identity.ForeignId is not { } named)
        {
            return EntityMonitoringView.Unidentified(kind, identity.Refusal, target.Source);
        }

        var held = HeldActingFor(kind, target)(named);
        var read = await ContainedAsync(() => held.ReadEntity(ct), target, log, ct)
            .ConfigureAwait(false);
        if (read is null)
        {
            return EntityMonitoringView.Refused(kind, MonitorRefusalKind.InstanceRefused);
        }

        var answer = MonitoringProjector.Classify(read);
        switch (answer.Reading)
        {
            case MonitoringProjector.EntityReading.Held:
                break;
            case MonitoringProjector.EntityReading.NotHeld:
                return EntityMonitoringView.State(kind, present: false, monitored: false, scope: null);
            default:
                return EntityMonitoringView.Refused(kind, RefusalIn(answer));
        }

        return MonitoringProjector.EntityIdIn(read.Body) is { } entityId
            ? await change(held, entityId, MonitoringProjector.MonitoredIn(read.Body), ct)
                .ConfigureAwait(false)
            : EntityMonitoringView.Refused(kind, MonitorRefusalKind.InstanceRefused);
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

    private static async Task<MonitoringBulkJob.MonitorBulkAim> AimSearchAsync(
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
            return new MonitoringBulkJob.MonitorBulkAim(null, identity.Refusal);
        }

        var read = await ContainedAsync(
                () => HeldActingFor(kind, target)(named).ReadEntity(ct), target, log, ct)
            .ConfigureAwait(false);
        if (read is null)
        {
            return new MonitoringBulkJob.MonitorBulkAim(null, MonitorRefusalKind.InstanceRefused);
        }

        var answer = MonitoringProjector.Classify(read);
        return answer.Reading != MonitoringProjector.EntityReading.Held
            || MonitoringProjector.EntityIdIn(read.Body) is not { } entityId
                ? new MonitoringBulkJob.MonitorBulkAim(null, RefusalIn(answer))
                : new MonitoringBulkJob.MonitorBulkAim(entityId, MonitorRefusalKind.None);
    }
}
