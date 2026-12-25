using Microsoft.AspNetCore.Http;
using Microsoft.Extensions.DependencyInjection;
using WhisparrSync.Connection;
using WhisparrSync.Contracts;
using WhisparrSync.Identity;
using WhisparrSync.Missing;
using WhisparrSync.Monitoring;
using WhisparrSync.Whisparr;

namespace WhisparrSync;

public sealed partial class WhisparrSync
{
    private static void ForgetHeldCatalogue(IServiceScopeFactory scopes)
    {
        using var scope = scopes.CreateScope();
        scope.ServiceProvider.GetRequiredService<InstanceCatalogueCache>().Forget();
    }

    // Which marker one marking run uses, whether its scenes came from a selection or from a whole
    // catalogue. Marking is a flip of the row the instance already holds wherever its catalogue names
    // one. The add carries the scenes it names none of, and only a monitoring run carries it: a
    // scene the instance holds no row for was never asked for, so an unmonitoring run leaves it
    // alone.
    private async Task<Func<string, CancellationToken, Task<SceneRegistration>>?>
        ComposeSceneMarkAsync(
            WhisparrEntityKind? owningKind,
            int owningId,
            MissingBulkVerb verb,
            string? checkedAddress,
            IServiceProvider services,
            CancellationToken runCt)
    {
        if (await ResolveTargetAsync(
                WhisparrAccess.ForRun(services, checkedAddress),
                runCt).ConfigureAwait(false) is not { } target)
        {
            return null;
        }

        return await ComposeSceneMarkAsync(owningKind, owningId, verb, target, services, runCt)
            .ConfigureAwait(false);
    }

    private async Task<Func<string, CancellationToken, Task<SceneRegistration>>?>
        ComposeSceneMarkAsync(
            WhisparrEntityKind? owningKind,
            int owningId,
            MissingBulkVerb verb,
            MonitoringTarget target,
            IServiceProvider services,
            CancellationToken runCt)
    {
        var add = verb == MissingBulkVerb.Monitor
                ? Offering(
                    await ComposeSceneAddAsync(
                            owningKind, owningId, monitored: true, target, services, runCt)
                        .ConfigureAwait(false))
                : null;

        var mark = await ComposeSceneFlipAsync(
                owningKind, owningId, verb, target, services, add, runCt)
                .ConfigureAwait(false)
            ?? add;

        return mark is null
            ? null
            : async (providerSceneId, markCt) =>
            {
                target.Unanswered.ThrowIfStopped();
                return await mark(providerSceneId, markCt).ConfigureAwait(false);
            };
    }

    // The marker for a run that flips flags on rows the instance already holds. The rows come from
    // the entity's own catalogue as the instance holds it when the run starts, not from the copy the
    // page was drawn from. It is read once for the whole run and kept by provider id, so the run
    // costs one catalogue read plus one write per scene whose flag differs rather than a read per
    // scene.
    //
    // A scene the rows name none for goes to whereNoRow, and is passed over where the caller has
    // nothing to hand it. Null answers that the instance keeps no catalogue for the entity, which
    // leaves the caller's own marker as the run's. A catalogue that was not read says nothing about
    // which scenes the instance holds, so the run ends at its first scene.
    private async Task<Func<string, CancellationToken, Task<SceneRegistration>>?>
        ComposeSceneFlipAsync(
            WhisparrEntityKind? owningKind,
            int owningId,
            MissingBulkVerb verb,
            MonitoringTarget target,
            IServiceProvider services,
            Func<string, CancellationToken, Task<SceneRegistration>>? whereNoRow,
            CancellationToken runCt)
    {
        // A run over no one entity has no catalogue to read the instance's own row ids from.
        if (owningKind is not { } owning)
        {
            return null;
        }

        if (target.Source is not { } source)
        {
            return StopsTheRun;
        }

        var (rows, refusal) = await ReadHeldRowsAsync(owning, owningId, source, target, services, runCt)
            .ConfigureAwait(false);
        if (rows is null)
        {
            return refusal == WhisparrCatalogueRefusal.EntityNotHeld ? null : StopsTheRun;
        }

        var monitored = verb == MissingBulkVerb.Monitor;
        return async (providerSceneId, markCt) =>
        {
            // A scene the catalogue named no row for is one the instance holds nothing to flip, and
            // the rest of the selection is still worth marking.
            if (!rows.TryGetValue(providerSceneId, out var row))
            {
                return whereNoRow is null
                    ? SceneRegistration.Refused
                    : await whereNoRow(providerSceneId, markCt).ConfigureAwait(false);
            }

            // Whisparr answers a write that changes nothing with success, so the write would count
            // the scene as newly marked.
            if (row.Monitored == monitored)
            {
                return SceneRegistration.AlreadyHeld;
            }

            return AddAllMissingPlanner.Classify(
                await ContainedAsync(
                        () => target.Instance.SetSceneMonitoredAsync(
                            row.InstanceSceneId, monitored, markCt),
                        target,
                        _log,
                        markCt)
                    .ConfigureAwait(false));
        };
    }

    private static Task<SceneRegistration> StopsTheRun(string providerSceneId, CancellationToken ct)
        => throw new WhisparrStoppedAnsweringException();

    // The rows the instance holds under one entity's catalogue, by provider id, as the instance
    // holds them when the run starts rather than as the page was drawn. Null where no catalogue was
    // read, and the refusal says why. The identifier is resolved as the tab resolves it, by name
    // where the library stores none. An entity neither way identified has no catalogue there, so it
    // answers as one the instance does not hold.
    private async Task<(Dictionary<string, WhisparrCatalogueScene>? Rows,
            WhisparrCatalogueRefusal Refusal)>
        ReadHeldRowsAsync(
            WhisparrEntityKind owning,
            int owningId,
            MetadataSource source,
            MonitoringTarget target,
            IServiceProvider services,
            CancellationToken runCt)
    {
        var identity = await services.GetRequiredService<MissingIdentityResolver>()
            .ResolveAsync(owning, owningId, source, runCt).ConfigureAwait(false);
        if (identity.ProviderEntityId is not { Length: > 0 } foreignId)
        {
            return (null, identity.WasReached
                ? WhisparrCatalogueRefusal.EntityNotHeld
                : WhisparrCatalogueRefusal.NotReached);
        }

        var catalogue = await InstanceCatalogueCache
            .ReadUnheldAsync(target.Instance, owning, foreignId, _log, runCt)
            .ConfigureAwait(false);
        if (catalogue.Scenes is not { } scenes)
        {
            return (null, catalogue.Refusal);
        }

        var rows = new Dictionary<string, WhisparrCatalogueScene>(StringComparer.Ordinal);
        foreach (var scene in scenes)
        {
            if (scene.InstanceSceneId > 0)
            {
                rows[scene.ProviderSceneId] = scene;
            }
        }

        return (rows, WhisparrCatalogueRefusal.None);
    }

    // A caller with one root for the whole run offers every scene against it.
    //
    // An add Whisparr turns down because it already holds the scene neither reads nor sets that
    // scene's monitored flag, so the run counts it as refused rather than as already monitored.
    private static Func<string, CancellationToken, Task<SceneRegistration>>? Offering(
        Func<string, EntityPlacement, CancellationToken, Task<SyncRegistration>>? add)
        => add is null
            ? null
            : async (providerSceneId, ct) =>
                (await add(providerSceneId, EntityPlacement.Nowhere, ct).ConfigureAwait(false))
                    .Registration is SceneRegistration.Registered
                    ? SceneRegistration.Registered
                    : SceneRegistration.Refused;

    // Monitored is a scene a reader asked for by name, and its caller answers for the exclusion list.
    // Unmonitored is one of the scenes the library holds, which is left out where a person excluded it.
    private async Task<Func<string, EntityPlacement, CancellationToken, Task<SyncRegistration>>?>
        ComposeSceneAddAsync(
            WhisparrEntityKind? owningKind,
            int owningId,
            bool monitored,
            MonitoringTarget target,
            IServiceProvider services,
            CancellationToken runCt)
    {
        // Composed once for the run rather than once per scene. The agreement is cached per library
        // root, but a per-scene composition would still repeat the counts for every scene in a page.
        //
        // A pass naming no owning entity keeps the run-wide root: the library-wide scene pass offers
        // every scene the library holds, and there is no one entity to derive a root from.
        var defaults = await ReadAddDefaultsAsync(
                target,
                _log,
                owningKind is { } owning
                    ? EntityRootIn(services, target, FilesOfEntity(owning, owningId))
                    : null,
                runCt)
            .ConfigureAwait(false);
        if (defaults?.Defaults is not { } composeWith)
        {
            return null;
        }

        // The root and the folder travel per call rather than being fixed for the run: a library
        // spread over several volumes needs each scene registered on the one holding its own files,
        // because a hard link cannot cross a filesystem and the import copies the bytes instead,
        // and the folder is one entity's own.
        return monitored
            ? async (providerSceneId, placement, markCt) => SyncRegistration.Offered(
                await ContainedAsync(
                        () => AddPastDateGateAsync(
                            target.Instance,
                            providerSceneId,
                            monitored: true,
                            At(composeWith, placement),
                            markCt),
                        target,
                        _log,
                        markCt)
                    .ConfigureAwait(false))
            : (providerSceneId, placement, markCt) => AddOwnedSceneAsync(
                target, providerSceneId, At(composeWith, placement), markCt);
    }

    // An add Whisparr accepts takes the scene off its exclusion list, so a scene a person excluded is
    // sent none. The entry a date gate made is no person's choice about the scene and does not leave
    // it out. A list that was not read cannot say the scene is not excluded.
    private async Task<SyncRegistration> AddOwnedSceneAsync(
        MonitoringTarget target, string foreignId, AddDefaults defaults, CancellationToken ct)
    {
        var listed = await ReadExclusionBeforeActingAsync(target, foreignId, ct).ConfigureAwait(false);
        if (!listed.ReadCompleted)
        {
            return SyncRegistration.Offered(null);
        }

        if (listed is { ExclusionId: not null, ByDateGate: false })
        {
            return SyncRegistration.LeftOut;
        }

        return SyncRegistration.Offered(
            await ContainedAsync(
                    () => AddPastDateGateAsync(
                        target.Instance, foreignId, monitored: false, defaults, ct),
                    target,
                    _log,
                    ct)
                .ConfigureAwait(false));
    }

    // An answer here does not end a row of unanswered requests: the add or the write after it takes
    // longer, so an instance too busy for that can still answer this and the run would never stop.
    private async Task<SceneExclusionLookup> ReadExclusionBeforeActingAsync(
        MonitoringTarget target, string foreignId, CancellationToken ct)
    {
        try
        {
            return await target.Instance.FindSceneExclusionAsync(foreignId, ct).ConfigureAwait(false);
        }
        catch (Exception failure) when (OutboundFailure.Contained(failure, ct))
        {
            WhisparrSyncLog.MonitoringRequestContained(
                _log, WhisparrSyncLog.Classify(failure), target.Binding.BaseAddress.Host);
            target.Unanswered.NotAnswered();
            return SceneExclusionLookup.DidNotComplete;
        }
    }

    // Whisparr turns down an add for a scene released before the date its studio or performer is
    // monitored from, and puts the scene on its exclusion list as it does. It accepts an add for a
    // scene that is on the list and takes it off, so the same add sent again is the one that lands.
    private static async Task<WhisparrResponse> AddPastDateGateAsync(
        IWhisparrClient instance,
        string foreignId,
        bool monitored,
        AddDefaults defaults,
        CancellationToken ct)
    {
        var answered = await instance.AddSceneAsync(foreignId, monitored, defaults, ct)
            .ConfigureAwait(false);
        if (answered.StatusCode != StatusCodes.Status409Conflict)
        {
            return answered;
        }

        var listed = await instance.FindSceneExclusionAsync(foreignId, ct).ConfigureAwait(false);
        return listed.ByDateGate
            ? await instance.AddSceneAsync(foreignId, monitored, defaults, ct).ConfigureAwait(false)
            : answered;
    }

    // A member the placement left unsettled keeps the run-wide value, so a scene nothing settled a
    // root or a folder for registers exactly as it did before either existed.
    private static AddDefaults At(AddDefaults runWide, EntityPlacement placement)
        => runWide with
        {
            RootFolderPath = placement.RootFolderPath ?? runWide.RootFolderPath,
            EntityFolderPath = placement.EntityFolderPath,
        };
}
