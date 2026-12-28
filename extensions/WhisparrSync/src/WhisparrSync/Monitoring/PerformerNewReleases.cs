using WhisparrSync.Connection;
using WhisparrSync.Contracts;
using WhisparrSync.Identity;
using WhisparrSync.Providers;
using WhisparrSync.Refusals;
using WhisparrSync.Whisparr;

using IJobProgress = Cove.Core.Interfaces.IJobProgress;

namespace WhisparrSync.Monitoring;

/// <summary>
/// Monitors a performer for new releases only. Where Whisparr does not monitor the performer yet, it
/// first lists the older scenes unmonitored, and only then does the choice take effect.
/// </summary>
/// <remarks>
/// A date gate would do it in one write, and put every older scene on Whisparr's exclusion list.
/// Listing takes as long as Whisparr's read of the performer, so only a job calls this.
/// <para>
/// For a performer that Whisparr monitors, no field there changes, so the choice is only recorded.
/// The older scenes keep their monitoring, and Whisparr lists any others monitored.
/// </para>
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

    internal const string OlderScenesCanDownload = " Older scenes that Whisparr monitors can still download.";

    /// <summary>
    /// The performer was monitored before the run, so older scenes can be monitored too.
    /// </summary>
    internal bool WasMonitored { get; private set; }

    /// <summary>
    /// The metadata source knows no scene of the performer, so nothing shows that the ID is the
    /// right one. Not asked where the performer was monitored.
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
        (WasMonitored, SourceListsNoScenes) = (false, false);
        if (!press.Wants(coveId))
        {
            return EntityMonitoringView.Refused(Kind, RefusalKind.MonitoringChangedSince);
        }

        var resolution = await SetAsync(coveId, press, target, readDefaults, progress, ct).ConfigureAwait(false);
        return resolution.View.Refusal.Kind is RefusalKind.None || press.Wants(coveId)
            ? resolution
            : EntityMonitoringView.Refused(Kind, RefusalKind.MonitoringChangedSince);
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
        if (read.Value is null && !read.NotFound)
        {
            return EntityMonitoringView.Refused(Kind, Refusal.OfRead(read));
        }

        WasMonitored = read.Value is { Monitored: true };
        if (read.Value?.ScopeInForce is MonitorScope.FutureScenes)
        {
            return new MonitorResolution(OnNewReleases, ListedScenesUnmarked: false, AlreadyInThatState: true);
        }

        var ready = WasMonitored
            ? OwnIdOf(read.Value)
            : await ListOlderScenesAsync().ConfigureAwait(false);
        if (ready.Value is not { } entityId)
        {
            return EntityMonitoringView.Refused(Kind, ready.Refusal);
        }

        var set = await presses.WriteAsync(
            press,
            coveId,
            // Not the job's token: a cancel part way would report a choice that took effect as one
            // that did not finish.
            _ => SetAndReadBackAsync(foreignId, entityId, target, CancellationToken.None),
            ct).ConfigureAwait(false);
        return set is RefusalKind.None ? OnNewReleases : EntityMonitoringView.Refused(Kind, set);

        async Task<Resolved<int?>> ListOlderScenesAsync()
        {
            var older = new OlderScenes(
                target, catalogues(source), new ProviderCatalogueRequest(Kind, foreignId));

            // Asked before anything is sent, so a source Cove cannot read leaves Whisparr as it is.
            if (await older.ReadPageAsync(1, ct).ConfigureAwait(false) is not { } first)
            {
                return RefusalKind.SourceScenesNotRead;
            }

            SourceListsNoScenes = first is { SceneIds.Count: 0, More: false };

            // What is remembered for a performer that is not monitored is from an earlier choice.
            await chosen.ForgetAsync(foreignId, ct).ConfigureAwait(false);
            return read.Value is { } held
                ? await ListHeldAsync(coveId, press, held, older, target, progress, ct).ConfigureAwait(false)
                : await AddAndListAsync(coveId, press, older, target, readDefaults, progress, ct).ConfigureAwait(false);
        }
    }

    private static EntityMonitoringView OnNewReleases
        => EntityMonitoringView.State(Kind, present: true, monitored: true, MonitorScope.FutureScenes);

    private static Resolved<int?> OwnIdOf(EntityOnInstance? held)
        => held?.EntityId is { } entityId ? entityId : RefusalKind.InstanceRefused;

    private async Task<RefusalKind> SetAndReadBackAsync(
        string foreignId, int entityId, WhisparrTarget target, CancellationToken ct)
    {
        // Recorded first. A performer that Whisparr then does not monitor reads as unmonitored
        // whatever is recorded.
        await chosen.RecordAsync(foreignId, entityId, ct).ConfigureAwait(false);
        if (!WasMonitored)
        {
            var written = Refusal.OfWrite(target.Counted(
                await target.Instance.SetEntityMonitoredAsync(Kind, entityId, monitored: true, ct)
                    .ConfigureAwait(false)));
            if (written is not RefusalKind.None)
            {
                return written;
            }
        }

        return (await monitoring.ReadBackMonitoredAsync(Kind, foreignId, MonitorScope.FutureScenes, target, ct)
            .ConfigureAwait(false)).Refusal.Kind;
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
        var own = OwnIdOf(held);
        if (own.Value is not { } entityId)
        {
            return own;
        }

        // The wait comes before the write below: a read under way saves its older copy of the
        // performer over a flag written meanwhile.
        if (held.ReadsCatalogue == true)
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
            async writeCt => Refusal.OfWrite(target.Counted(
                await target.Instance.TrackHeldEntityAsync(Kind, entityId, writeCt).ConfigureAwait(false))),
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
