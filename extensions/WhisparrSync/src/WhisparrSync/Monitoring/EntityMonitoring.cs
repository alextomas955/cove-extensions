using WhisparrSync.Connection;
using WhisparrSync.Contracts;
using WhisparrSync.Identity;
using WhisparrSync.Refusals;
using WhisparrSync.Whisparr;

namespace WhisparrSync.Monitoring;

// ListedScenesUnmarked is true where the whole back catalogue was asked for of an entity Whisparr
// already held. Whisparr applies the entity's flag only to scenes it adds from then on, so the
// scenes it already lists stay unmonitored until each is marked. An entity already monitored at
// that scope answers true as well: the run that marks its scenes may have stopped early, and asking
// again repeats it.
//
// AlreadyInThatState is true where nothing was sent, because the entity needed no change.
internal sealed record MonitorResolution(
    EntityMonitoringView View, bool ListedScenesUnmarked, bool AlreadyInThatState = false)
{
    public static implicit operator MonitorResolution(EntityMonitoringView view) => new(view, false);
}

/// <summary>
/// Reads and changes whether Whisparr monitors one studio or performer. A click and a selection
/// both come through here, so the two cannot behave differently. <see cref="PerformerNewReleases"/>
/// monitors a performer for new releases.
/// </summary>
internal sealed class EntityMonitoring(
    EntityIdentityPort identities, HeldEntityReader entities, NewReleasesPerformerPort newReleases)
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

        var read = await entities.ReadOnInstanceAsync(kind, foreignId, target, ct).ConfigureAwait(false);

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
            }
            : EntityMonitoringView.Refused(kind, Refusal.OfRead(read));
    }

    // The answer is always what a read reports, never the scope that was asked for.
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

        var read = await entities.ReadOnInstanceAsync(kind, foreignId, target, ct).ConfigureAwait(false);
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

        if (kind is WhisparrEntityKind.Performer)
        {
            // A Whisparr that was set up again can give the new entry the id of the old one.
            await newReleases.ForgetAsync(foreignId, ct).ConfigureAwait(false);
        }

        await RequestCatalogueReadAfterAddAsync(kind, added.Value, target, ct).ConfigureAwait(false);
        return await ReadBackMonitoredAsync(kind, foreignId, scope, target, ct).ConfigureAwait(false);
    }

    // The editor sets whisparrMonitorNewItems beside the flag, so an entity that was only tracked
    // then wants what arrives. It leaves an unset field alone, so the profile, root folder and tags
    // stay. Whisparr reads a catalogue by itself only on an add and on its daily refresh, so this
    // asks for one.
    private async Task<MonitorResolution> MonitorHeldEntityAsync(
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
        var changesScope = held.Scope != scope;

        if (wasMonitored && !changesScope)
        {
            return new MonitorResolution(
                EntityMonitoringView.State(
                    kind,
                    present: true,
                    monitored: true,
                    held.Scope),
                scope is MonitorScope.AllScenes,
                AlreadyInThatState: true);
        }

        var sent = target.Counted(
            await ((kind, wasMonitored, changesScope) switch
            {
                (WhisparrEntityKind.Studio, true, _)
                    => target.Instance.SetStudioScopeAsync(entityId, scope, ct),
                (WhisparrEntityKind.Studio, _, true)
                    => target.Instance.MonitorStudioAtAsync(entityId, scope, ct),
                _ => target.Instance.SetEntityMonitoredAsync(kind, entityId, monitored: true, ct),
            }).ConfigureAwait(false));
        if (!sent.Taken)
        {
            return EntityMonitoringView.Refused(kind, Refusal.OfWrite(sent));
        }

        if (kind is WhisparrEntityKind.Performer)
        {
            await newReleases.ForgetAsync(foreignId, ct).ConfigureAwait(false);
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

        return new MonitorResolution(view, scope is MonitorScope.AllScenes);
    }

    // Whisparr queues this read itself when it adds an entity, except for a studio while its
    // migration from an older Whisparr is unfinished. A linking run waits only for a read it can
    // see pending, so without one it links against an empty catalogue. Whisparr folds a request for
    // a read already queued or running into that read.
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

    // Only a later read shows that a write took effect: Whisparr answers an add it did not
    // understand with a created status and an echo without the monitored field.
    //
    // A failed read answers InstanceDidNotReportTheChange, because the other kinds say nothing
    // happened and a write was already accepted here. So does an entity read back at another scope.
    // An answer past the read bound keeps its own kind, which claims nothing about the change.
    internal async Task<EntityMonitoringView> ReadBackMonitoredAsync(
        WhisparrEntityKind kind,
        string foreignId,
        MonitorScope scope,
        WhisparrTarget target,
        CancellationToken ct)
    {
        var read = await entities.ReadOnInstanceAsync(kind, foreignId, target, ct).ConfigureAwait(false);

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
    /// <param name="writeHeld">
    /// Sends the write to an entity Whisparr already has, which turns its monitoring off.
    /// </param>
    internal async Task<Refusal> TrackAsync(
        MonitoredEntity entity,
        WhisparrTarget target,
        Func<CancellationToken, Task<Resolved<AddDefaults>>> readDefaults,
        Func<Func<CancellationToken, Task<RefusalKind>>, CancellationToken, Task<RefusalKind>> writeHeld,
        CancellationToken ct)
    {
        var (kind, coveId) = entity;
        var identity = await target.IdentityOfAsync(identities, kind, coveId, ct).ConfigureAwait(false);
        if (identity.Value is not { } foreignId)
        {
            return identity.Refusal;
        }

        var read = await entities.ReadOnInstanceAsync(kind, foreignId, target, ct).ConfigureAwait(false);
        if (read.Value is null && !read.NotFound)
        {
            return Refusal.OfRead(read);
        }

        if (kind is WhisparrEntityKind.Performer && read.Value is not { Monitored: true })
        {
            // A Whisparr that was set up again can give the new entry the id of the old one.
            await newReleases.ForgetAsync(foreignId, ct).ConfigureAwait(false);
        }

        return read.Value is { } held
            ? await TrackHeldEntityAsync(kind, held, target, writeHeld, ct).ConfigureAwait(false)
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
        Func<Func<CancellationToken, Task<RefusalKind>>, CancellationToken, Task<RefusalKind>> writeHeld,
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

        var refusal = await writeHeld(
            async writeCt => Refusal.OfWrite(target.Counted(
                await target.Instance.TrackHeldEntityAsync(kind, entityId, writeCt).ConfigureAwait(false))),
            ct).ConfigureAwait(false);
        if (refusal is RefusalKind.None)
        {
            target.Counted(
                await target.Instance.RefreshCatalogueAsync(kind, entityId, ct).ConfigureAwait(false));
        }

        return refusal;
    }

    // Whisparr has to list the older scenes of a performer it does not monitor before it is set to
    // want new ones, which takes too long for a request. So every performer goes through the job.
    internal static bool ListsOlderScenesFirst(WhisparrEntityKind kind, MonitorScope scope)
        => kind is WhisparrEntityKind.Performer && scope is MonitorScope.FutureScenes;

    internal async Task<MonitorResolution> UnmonitorAsync(
        WhisparrEntityKind kind,
        int coveId,
        WhisparrTarget target,
        CancellationToken ct)
    {
        var alreadyUnmonitored = false;
        var view = await ChangeHeldAsync(kind, coveId, target, Unmonitoring, ct).ConfigureAwait(false);
        return new MonitorResolution(view, ListedScenesUnmarked: false, alreadyUnmonitored);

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
            if (!flipped.Taken)
            {
                return EntityMonitoringView.Refused(kind, Refusal.OfWrite(flipped));
            }

            if (kind is WhisparrEntityKind.Performer)
            {
                await newReleases.ForgetAsync(held.ForeignId, changeCt).ConfigureAwait(false);
            }

            return EntityMonitoringView.State(kind, present: true, monitored: false, scope: null);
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
