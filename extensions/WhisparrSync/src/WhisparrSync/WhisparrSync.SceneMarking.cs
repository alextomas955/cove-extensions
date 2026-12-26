using Microsoft.Extensions.DependencyInjection;
using WhisparrSync.Adding;
using WhisparrSync.Connection;
using WhisparrSync.Contracts;
using WhisparrSync.Identity;
using WhisparrSync.Missing;
using WhisparrSync.Refusals;
using WhisparrSync.Whisparr;

namespace WhisparrSync;

public sealed partial class WhisparrSync
{
    private async Task<SceneMarking> ComposeSceneMarkAsync(
        WhisparrEntityKind owningKind,
        int owningId,
        MissingBulkVerb verb,
        string? checkedAddress,
        IServiceProvider services,
        CancellationToken runCt)
        => await ResolveTargetAsync(WhisparrAccess.ForRun(services, checkedAddress), runCt)
                .ConfigureAwait(false) is { } target
            ? await ComposeSceneMarkAsync(owningKind, owningId, verb, target, services, runCt)
                .ConfigureAwait(false)
            : SceneMarking.NotStarted(MonitorRefusalKind.NotConfigured);

    // How one marking run marks, whether its scenes came from a selection or from a whole catalogue.
    // Marking is a flip of the row the instance already holds wherever its catalogue names one. The
    // rows come from the entity's own catalogue as the instance holds it when the run starts, not
    // from the copy the page was drawn from. It is read once for the whole run and kept by provider
    // id, so the run costs one catalogue read plus one write per scene whose flag differs rather
    // than a read per scene.
    //
    // The add carries the scenes the catalogue names no row for, and only a monitoring run carries
    // it: such a scene was never asked for, so an unmonitoring run sends nothing for it. An add that
    // could not be composed stops none of the flips.
    private async Task<SceneMarking> ComposeSceneMarkAsync(
        WhisparrEntityKind owningKind,
        int owningId,
        MissingBulkVerb verb,
        MonitoringTarget target,
        IServiceProvider services,
        CancellationToken runCt)
    {
        if (target.Source is not { } source)
        {
            return SceneMarking.NotStarted(target.SourceRefusal);
        }

        var monitored = verb == MissingBulkVerb.Monitor;
        var adding = monitored
            ? await ComposeSceneAddAsync(owningKind, owningId, target, services, runCt)
                .ConfigureAwait(false)
            : null;

        var (rows, refusal) = await ReadHeldRowsAsync(owningKind, owningId, source, target, services, runCt)
            .ConfigureAwait(false);
        switch (refusal)
        {
            case WhisparrCatalogueRefusal.TooLargeToRead:
                return SceneMarking.NotStarted(MonitorRefusalKind.AnswerTooLargeToRead);

            // A catalogue that was not read says nothing about which scenes the instance holds, so
            // the run marks none.
            case WhisparrCatalogueRefusal.NotReached:
                return SceneMarking.ScenesNotRead;
        }

        return new SceneMarking(MarkAsync, adding?.Refusal ?? default);

        async Task<SceneRegistration> MarkAsync(string providerSceneId, CancellationToken markCt)
        {
            target.Unanswered.ThrowIfStopped();

            if (rows?.GetValueOrDefault(providerSceneId) is not { InstanceSceneId: { } sceneId } row)
            {
                if (adding is null)
                {
                    return SceneRegistration.NotHeld;
                }

                return adding.Add is { } add
                    ? Offered(await add(providerSceneId, markCt).ConfigureAwait(false))
                    : SceneRegistration.NotAdded;
            }

            // Whisparr answers a write that changes nothing with success, so the write would count
            // the scene as newly marked.
            if (row.Monitored == monitored)
            {
                return SceneRegistration.AlreadyHeld;
            }

            return SceneRegistrar.Classify(
                await ContainedAsync(
                        () => target.Instance.SetSceneMonitoredAsync(
                            sceneId, monitored, markCt),
                        target,
                        _log,
                        markCt)
                    .ConfigureAwait(false));
        }

        // An add Whisparr turns down because it already holds the scene neither reads nor sets that
        // scene's monitored flag, so the run counts it as refused rather than as already monitored.
        static SceneRegistration Offered(SceneRegistration added)
            => added is SceneRegistration.AlreadyHeld ? SceneRegistration.Refused : added;
    }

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
            .ReadUnheldAsync(target.Binding, target.Instance, owning, foreignId, _log, runCt)
            .ConfigureAwait(false);
        if (catalogue.Scenes is not { } scenes)
        {
            return (null, catalogue.Refusal);
        }

        var rows = new Dictionary<string, WhisparrCatalogueScene>(StringComparer.Ordinal);
        foreach (var scene in scenes)
        {
            if (scene.InstanceSceneId is not null)
            {
                rows[scene.ProviderSceneId] = scene;
            }
        }

        return (rows, WhisparrCatalogueRefusal.None);
    }

    // Add is null where no add could be composed, and Refusal says why.
    private sealed record SceneAdding(
        Func<string, CancellationToken, Task<SceneRegistration>>? Add, Refusal Refusal);

    // For a scene a reader asked for by name, whose caller answers for the exclusion list.
    //
    // Composed once for the run rather than once per scene. The agreement is cached per library root,
    // but a per-scene composition would still repeat the counts for every scene in a page.
    private async Task<SceneAdding> ComposeSceneAddAsync(
        WhisparrEntityKind owningKind,
        int owningId,
        MonitoringTarget target,
        IServiceProvider services,
        CancellationToken runCt)
    {
        var defaults = await ReadAddDefaultsAsync(
                target,
                _log,
                services.GetRequiredService<EntityRoot>()
                    .InThisScope(target.Folders, EntityRoot.FilesOfEntity(owningKind, owningId)),
                runCt)
            .ConfigureAwait(false);

        return defaults.Defaults is { } composeWith
            ? new SceneAdding(
                async (providerSceneId, markCt) => SceneRegistrar.Classify(
                    await target.Registrar(_log).AddAsync(providerSceneId, monitored: true, composeWith, markCt)
                        .ConfigureAwait(false)),
                MonitorRefusalKind.None)
            : new SceneAdding(null, defaults.Refusal);
    }
}
