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
/// It takes as long as Whisparr's read of the performer, so only a job calls it. A performer that
/// was monitored for all scenes wants nothing during that read, so a run that then stops sets it
/// back.
/// </remarks>
internal sealed class PerformerNewReleases(
    EntityIdentityPort identities,
    HeldEntityReader entities,
    EntityMonitoring monitoring,
    NewReleasesPerformerPort chosen,
    NewReleasesPresses presses,
    ProviderCatalogueSource catalogues,
    CatalogueReadWait catalogueRead)
{
    private const WhisparrEntityKind Kind = WhisparrEntityKind.Performer;

    // Whisparr can be slow to answer while it reads a long scene list.
    private const int UnreadCommandListsInARow = 3;

    // Each its own, because the token of the run can be cancelled already. Not the injected clock,
    // because they bound what a person waits for.
    private static readonly TimeSpan WaitToSetBack = TimeSpan.FromSeconds(15);
    private static readonly TimeSpan SettingBack = TimeSpan.FromSeconds(10);

    // Monitored for all scenes until this run took that off.
    private (string ForeignId, int EntityId)? _takenOff;

    /// <summary>
    /// Whether a performer that was monitored for all scenes still is, after a run that did not set
    /// it to new releases. Null for any other performer, and where the user chose again since.
    /// </summary>
    internal bool? AllScenesKept { get; private set; }

    /// <summary>
    /// The metadata source knows no scene of the performer, so nothing shows that the ID is the
    /// right one.
    /// </summary>
    internal bool SourceListsNoScenes { get; private set; }

    internal async Task<MonitorResolution> MonitorAsync(
        int coveId,
        NewReleasesPress press,
        WhisparrTarget target,
        Func<CancellationToken, Task<Resolved<AddDefaults>>> readDefaults,
        IJobProgress progress,
        CancellationToken ct)
    {
        (_takenOff, AllScenesKept, SourceListsNoScenes) = (null, null, false);
        if (!press.Wants(coveId))
        {
            return EntityMonitoringView.Refused(Kind, RefusalKind.MonitoringChangedSince);
        }

        try
        {
            var resolution = await SetAsync(coveId, press, target, readDefaults, progress, ct).ConfigureAwait(false);
            if (resolution.View.Refusal.Kind is RefusalKind.None)
            {
                return resolution;
            }

            await SetBackAsync(coveId, press, target, progress).ConfigureAwait(false);
            return press.Wants(coveId)
                ? resolution
                : EntityMonitoringView.Refused(Kind, RefusalKind.MonitoringChangedSince);
        }
        catch
        {
            await SetBackAsync(coveId, press, target, progress).ConfigureAwait(false);
            throw;
        }
    }

    private async Task SetBackAsync(
        int coveId, NewReleasesPress press, WhisparrTarget target, IJobProgress progress)
    {
        if (_takenOff is var (foreignId, entityId) && press.Wants(coveId))
        {
            var ended = await InTimeAsync(WaitToSetBack, ct => catalogueRead.EndedAsync(
                Kind, entityId, target, UnreadCommandListsInARow, progress, ct)).ConfigureAwait(false);

            // Sent all the same where the read goes on. It is lost only if the read saves its older
            // copy of the performer after it.
            var sent = await InTimeAsync(SettingBack, async ct =>
                await presses.WriteAsync(press, coveId, WriteAsync, ct).ConfigureAwait(false) is RefusalKind.None)
                .ConfigureAwait(false);
            AllScenesKept = ended && sent;
        }

        if (!press.Wants(coveId))
        {
            AllScenesKept = null;
        }

        async Task<RefusalKind> WriteAsync(CancellationToken ct)
        {
            await chosen.ForgetAsync(foreignId, ct).ConfigureAwait(false);
            return Refusal.OfWrite(await target.Instance
                .SetEntityMonitoredAsync(Kind, entityId, monitored: true, ct).ConfigureAwait(false));
        }

        static async Task<bool> InTimeAsync(TimeSpan limit, Func<CancellationToken, Task<bool>> work)
        {
            using var stop = new CancellationTokenSource(limit);
            try
            {
                return await work(stop.Token).ConfigureAwait(false);
            }
            catch (OperationCanceledException) when (stop.IsCancellationRequested)
            {
                return false;
            }
        }
    }

    private async Task<MonitorResolution> SetAsync(
        int coveId,
        NewReleasesPress press,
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

        AllScenesKept = read.Value is { Monitored: true } ? true : null;
        var older = new OlderScenes(
            target, catalogues(source), new ProviderCatalogueRequest(Kind, foreignId));

        // Asked before anything is sent, so a source Cove cannot read leaves Whisparr as it is.
        if (await older.ReadPageAsync(1, ct).ConfigureAwait(false) is not { } first)
        {
            return EntityMonitoringView.Refused(Kind, RefusalKind.SourceScenesNotRead);
        }

        SourceListsNoScenes = first is { SceneIds.Count: 0, More: false };

        // Monitored for all scenes and each one listed, so only what Cove remembers changes.
        if (read.Value is { Monitored: true, EntityId: { } monitoredId })
        {
            var proven = await ReadAndProveAsync(monitoredId, older, target, progress, ct).ConfigureAwait(false);
            if (proven.Value is not null)
            {
                return await RecordAsync(coveId, press, foreignId, monitoredId, ct).ConfigureAwait(false);
            }

            if (proven.Refusal.Kind is not RefusalKind.ScenesNotAllListed)
            {
                return EntityMonitoringView.Refused(Kind, proven.Refusal);
            }
        }

        var listed = read.Value is { } held
            ? await ListHeldAsync(coveId, press, held, older, target, progress, ct).ConfigureAwait(false)
            : await AddAndListAsync(coveId, press, older, target, readDefaults, progress, ct).ConfigureAwait(false);
        return listed.Value is { } entityId
            ? await SetListedAsync(coveId, press, foreignId, entityId, target, ct).ConfigureAwait(false)
            : EntityMonitoringView.Refused(Kind, listed.Refusal);
    }

    private async Task<EntityMonitoringView> RecordAsync(
        int coveId, NewReleasesPress press, string foreignId, int entityId, CancellationToken ct)
    {
        var recorded = await presses.WriteAsync(
            press,
            coveId,
            async writeCt =>
            {
                await chosen.RecordAsync(foreignId, entityId, writeCt).ConfigureAwait(false);
                return RefusalKind.None;
            },
            ct).ConfigureAwait(false);
        return recorded is RefusalKind.None
            ? EntityMonitoringView.State(Kind, present: true, monitored: true, MonitorScope.FutureScenes)
            : EntityMonitoringView.Refused(Kind, recorded);
    }

    private async Task<EntityMonitoringView> SetListedAsync(
        int coveId,
        NewReleasesPress press,
        string foreignId,
        int entityId,
        WhisparrTarget target,
        CancellationToken ct)
    {
        var set = await presses.WriteAsync(
            press,
            coveId,
            async writeCt =>
            {
                // Recorded first. A performer that Whisparr then does not monitor reads as
                // unmonitored whatever is recorded.
                await chosen.RecordAsync(foreignId, entityId, writeCt).ConfigureAwait(false);
                return Refusal.OfWrite(target.Counted(
                    await target.Instance.SetEntityMonitoredAsync(Kind, entityId, monitored: true, writeCt)
                        .ConfigureAwait(false)));
            },
            ct).ConfigureAwait(false);
        if (set is not RefusalKind.None)
        {
            return EntityMonitoringView.Refused(Kind, set);
        }

        (_takenOff, AllScenesKept) = (null, null);
        return await monitoring.ReadBackMonitoredAsync(Kind, foreignId, MonitorScope.FutureScenes, target, ct)
            .ConfigureAwait(false);
    }

    // This and ListHeldAsync answer Whisparr's own id of the performer, once every older scene is
    // listed.
    private async Task<Resolved<int?>> AddAndListAsync(
        int coveId,
        NewReleasesPress press,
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

        int? addedId = null;
        var added = await presses.WriteAsync(
            press,
            coveId,
            async writeCt =>
            {
                var answered = target.Counted(await target.Instance
                    .TrackCatalogueAsync(Kind, older.ForeignId, composeWith, writeCt).ConfigureAwait(false));
                addedId = answered.Value;
                return Refusal.OfWrite(answered);
            },
            ct).ConfigureAwait(false);
        if (added is not RefusalKind.None)
        {
            return added;
        }

        if (addedId is not { } entityId)
        {
            return RefusalKind.InstanceDidNotReportTheChange;
        }

        await EntityMonitoring.RequestCatalogueReadAfterAddAsync(Kind, entityId, target, ct).ConfigureAwait(false);
        return await ReadAndProveAsync(entityId, older, target, progress, ct).ConfigureAwait(false);
    }

    private async Task<Resolved<int?>> ListHeldAsync(
        int coveId,
        NewReleasesPress press,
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

        var tracked = await presses.WriteAsync(
            press,
            coveId,
            async writeCt =>
            {
                _takenOff = held.Monitored ? (older.ForeignId, entityId) : null;
                return Refusal.OfWrite(target.Counted(
                    await target.Instance.TrackHeldEntityAsync(Kind, entityId, writeCt).ConfigureAwait(false)));
            },
            ct).ConfigureAwait(false);
        if (tracked is not RefusalKind.None)
        {
            return tracked;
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
        internal string ForeignId => performer.ProviderEntityId;

        internal Task<ProviderScenePage?> ReadPageAsync(int page, CancellationToken ct)
            => catalogue.ReadScenePageAsync(performer, page, ct);

        // One page at a time, so what is held does not grow with the performer.
        internal async Task<RefusalKind> NotListedBecauseAsync(CancellationToken ct)
        {
            var page = 0;
            ProviderScenePage? scenes;
            do
            {
                scenes = await ReadPageAsync(++page, ct).ConfigureAwait(false);
                if (scenes is null)
                {
                    return RefusalKind.SourceScenesNotRead;
                }

                var held = target.Counted(
                    await target.Instance.ReadHeldSceneCardsAsync(scenes.SceneIds, ct).ConfigureAwait(false));
                if (held.Value is not { } cards)
                {
                    return Refusal.OfUnusableRead(held);
                }

                string[] absent = [.. scenes.SceneIds.Where(id => !cards.ContainsKey(id))];
                var excluded = target.Counted(
                    await target.Instance.ReduceExclusionsAsync(absent, ct).ConfigureAwait(false));
                if (excluded.Value is not { } onTheList)
                {
                    return Refusal.OfUnusableRead(excluded);
                }

                if (!absent.All(onTheList.Contains))
                {
                    return RefusalKind.ScenesNotAllListed;
                }
            }
            while (scenes.More);

            return RefusalKind.None;
        }
    }
}
