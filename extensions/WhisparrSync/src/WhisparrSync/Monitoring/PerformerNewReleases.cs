using WhisparrSync.Connection;
using WhisparrSync.Contracts;
using WhisparrSync.Identity;
using WhisparrSync.Providers;
using WhisparrSync.Refusals;
using WhisparrSync.Whisparr;

using IJobProgress = Cove.Core.Interfaces.IJobProgress;

namespace WhisparrSync.Monitoring;

/// <summary>
/// Monitors a performer for new releases only. Whisparr first lists the older scenes unmonitored,
/// and only then wants what it adds.
/// </summary>
/// <remarks>
/// A date gate would do it in one write, and put every older scene on Whisparr's exclusion list.
/// It takes as long as Whisparr's read of the performer, so only a job calls it.
/// </remarks>
internal sealed class PerformerNewReleases(
    EntityIdentityPort identities,
    HeldEntityReader entities,
    EntityMonitoring monitoring,
    NewReleasesPerformerPort chosen,
    ProviderCatalogueSource catalogues,
    CatalogueReadWait catalogueRead)
{
    private const WhisparrEntityKind Kind = WhisparrEntityKind.Performer;

    // Whisparr can be slow to answer while it reads a long scene list.
    private const int UnreadCommandListsInARow = 3;

    internal async Task<MonitorResolution> MonitorAsync(
        int coveId,
        WhisparrTarget target,
        Func<CancellationToken, Task<Resolved<AddDefaults>>> readDefaults,
        IJobProgress progress,
        CancellationToken ct)
    {
        var identity = await target.IdentityOfAsync(identities, Kind, coveId, ct).ConfigureAwait(false);
        if (identity.Value is not { } foreignId || target.Source is not { } source)
        {
            return EntityMonitoringView.Unidentified(Kind, identity.Refusal.Kind, target.Source);
        }

        var read = await entities.ReadOnInstanceAsync(Kind, foreignId, target, ct).ConfigureAwait(false);
        if (read.Value is { ScopeInForce: MonitorScope.FutureScenes })
        {
            return new MonitorResolution(
                EntityMonitoringView.State(Kind, present: true, monitored: true, MonitorScope.FutureScenes),
                ListedScenesUnmarked: false,
                AlreadyInThatState: true);
        }

        if (read.Value is null && !read.NotFound)
        {
            return EntityMonitoringView.Refused(Kind, Refusal.OfRead(read));
        }

        var older = new OlderScenes(
            target, catalogues(source), new ProviderCatalogueRequest(Kind, foreignId));

        // Asked before anything is sent, so a source Cove cannot read leaves Whisparr as it is.
        if (!await older.SourceAnswersAsync(ct).ConfigureAwait(false))
        {
            return EntityMonitoringView.Refused(Kind, RefusalKind.SourceScenesNotRead);
        }

        // Monitored for all scenes and each one listed, so only what Cove remembers changes.
        if (read.Value is { Monitored: true, EntityId: { } monitoredId })
        {
            var proven = await ReadAndProveAsync(monitoredId, older, target, progress, ct).ConfigureAwait(false);
            if (proven.Value is not null)
            {
                await chosen.RecordAsync(target.Binding, foreignId, monitoredId, ct).ConfigureAwait(false);
                return EntityMonitoringView.State(
                    Kind, present: true, monitored: true, MonitorScope.FutureScenes);
            }

            if (proven.Refusal.Kind is not RefusalKind.ScenesNotAllListed)
            {
                return EntityMonitoringView.Refused(Kind, proven.Refusal);
            }
        }

        var listed = read.Value is { } held
            ? await ListHeldAsync(held, older, target, progress, ct).ConfigureAwait(false)
            : await AddAndListAsync(foreignId, older, target, readDefaults, progress, ct).ConfigureAwait(false);
        if (listed.Value is not { } entityId)
        {
            return EntityMonitoringView.Refused(Kind, listed.Refusal);
        }

        // Recorded first. A performer that Whisparr then does not monitor reads as unmonitored
        // whatever is recorded.
        await chosen.RecordAsync(target.Binding, foreignId, entityId, ct).ConfigureAwait(false);

        var sent = target.Counted(
            await target.Instance.SetEntityMonitoredAsync(Kind, entityId, monitored: true, ct)
                .ConfigureAwait(false));
        return sent.Taken
            ? await monitoring.ReadBackMonitoredAsync(Kind, foreignId, MonitorScope.FutureScenes, target, ct)
                .ConfigureAwait(false)
            : EntityMonitoringView.Refused(Kind, Refusal.OfWrite(sent));
    }

    // This and ListHeldAsync answer Whisparr's own id of the performer, once every older scene is
    // listed.
    private async Task<Resolved<int?>> AddAndListAsync(
        string foreignId,
        OlderScenes older,
        WhisparrTarget target,
        Func<CancellationToken, Task<Resolved<AddDefaults>>> readDefaults,
        IJobProgress progress,
        CancellationToken ct)
    {
        var defaults = await readDefaults(ct).ConfigureAwait(false);
        if (defaults.Value is not { } composeWith)
        {
            return defaults.Refusal;
        }

        var added = target.Counted(
            await target.Instance.TrackCatalogueAsync(Kind, foreignId, composeWith, ct).ConfigureAwait(false));
        if (!added.Taken)
        {
            return Refusal.OfWrite(added);
        }

        if (added.Value is not { } entityId)
        {
            return RefusalKind.InstanceDidNotReportTheChange;
        }

        await EntityMonitoring.RequestCatalogueReadAfterAddAsync(Kind, entityId, target, ct).ConfigureAwait(false);
        return await ReadAndProveAsync(entityId, older, target, progress, ct).ConfigureAwait(false);
    }

    private async Task<Resolved<int?>> ListHeldAsync(
        EntityOnInstance held,
        OlderScenes older,
        WhisparrTarget target,
        IJobProgress progress,
        CancellationToken ct)
    {
        if (held.EntityId is not { } entityId)
        {
            return RefusalKind.InstanceRefused;
        }

        // Added without monitoring earlier. A monitored one was already tried. Either way the wait
        // came before this write: a read under way saves its older copy of the performer over a
        // flag written meanwhile.
        if (held is { ReadsCatalogue: true, Monitored: false })
        {
            var proven = await ReadAndProveAsync(entityId, older, target, progress, ct).ConfigureAwait(false);
            if (proven.Refusal.Kind is not RefusalKind.ScenesNotAllListed)
            {
                return proven;
            }
        }

        var tracked = target.Counted(
            await target.Instance.TrackHeldEntityAsync(Kind, entityId, ct).ConfigureAwait(false));
        if (!tracked.Taken)
        {
            return Refusal.OfWrite(tracked);
        }

        target.Counted(
            await target.Instance.RefreshCatalogueAsync(Kind, entityId, ct).ConfigureAwait(false));
        return await ReadAndProveAsync(entityId, older, target, progress, ct).ConfigureAwait(false);
    }

    private async Task<Resolved<int?>> ReadAndProveAsync(
        int entityId, OlderScenes older, WhisparrTarget target, IJobProgress progress, CancellationToken ct)
    {
        if (!await catalogueRead.EndedAsync(Kind, entityId, target, UnreadCommandListsInARow, progress, ct)
                .ConfigureAwait(false))
        {
            return RefusalKind.DidNotReachWhisparr;
        }

        if (await older.NotListedBecauseAsync(ct).ConfigureAwait(false) is var reason and not RefusalKind.None)
        {
            return reason;
        }

        return entityId;
    }

    // Whether Whisparr lists what the source has. The status of a read says nothing about it:
    // Whisparr ends one as successful where its source did not answer.
    private sealed class OlderScenes(
        WhisparrTarget target, IProviderCatalogue catalogue, ProviderCatalogueRequest performer)
    {
        internal async Task<bool> SourceAnswersAsync(CancellationToken ct)
            => await catalogue.ReadScenePageAsync(performer, 1, ct).ConfigureAwait(false) is not null;

        // One page at a time, so what is held does not grow with the performer.
        internal async Task<RefusalKind> NotListedBecauseAsync(CancellationToken ct)
        {
            var page = 0;
            ProviderScenePage? scenes;
            do
            {
                scenes = await catalogue.ReadScenePageAsync(performer, ++page, ct).ConfigureAwait(false);
                if (scenes is null)
                {
                    return RefusalKind.SourceScenesNotRead;
                }

                var held = target.Counted(
                    await target.Instance.ReadHeldSceneCardsAsync(scenes.SceneIds, ct).ConfigureAwait(false));
                if (held.Value is not { } cards)
                {
                    return NotRead(held);
                }

                string[] absent = [.. scenes.SceneIds.Where(id => !cards.ContainsKey(id))];
                var excluded = target.Counted(
                    await target.Instance.ReduceExclusionsAsync(absent, ct).ConfigureAwait(false));
                if (excluded.Value is not { } onTheList)
                {
                    return NotRead(excluded);
                }

                if (!absent.All(onTheList.Contains))
                {
                    return RefusalKind.ScenesNotAllListed;
                }
            }
            while (scenes.More);

            return RefusalKind.None;
        }

        private static RefusalKind NotRead(WhisparrAnswer answer)
            => Refusal.OfRead(answer) is var refusal and not RefusalKind.None
                ? refusal
                : RefusalKind.InstanceRefused;
    }
}
