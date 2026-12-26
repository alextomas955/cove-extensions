using Cove.Plugins;
using Microsoft.AspNetCore.Http;
using Microsoft.Extensions.DependencyInjection;
using WhisparrSync.Connection;
using WhisparrSync.Contracts;
using WhisparrSync.Identity;
using WhisparrSync.Missing;
using WhisparrSync.Monitoring;
using WhisparrSync.Refusals;
using WhisparrSync.Whisparr;

namespace WhisparrSync;

public sealed partial class WhisparrSync
{
    private static void ForgetHeldCatalogue(IExtensionServiceScopeFactory scopes)
    {
        using var scope = scopes.CreateScope();
        scope.ServiceProvider.GetRequiredService<InstanceCatalogueCache>().Forget();
    }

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

        var held = await ReadHeldRowsAsync(owningKind, owningId, source, target, services, runCt)
            .ConfigureAwait(false);

        if (held.Refusal.Kind is MonitorRefusalKind.AnswerTooLargeToRead)
        {
            return SceneMarking.NotStarted(held.Refusal);
        }

        // A catalogue that was not read says nothing about which scenes the instance holds, so the run
        // marks none. An entity the instance does not hold has no rows, and every scene is an add.
        if (held.Refusal.Kind is MonitorRefusalKind.DidNotReachWhisparr)
        {
            return SceneMarking.ScenesNotRead;
        }

        return new SceneMarking(MarkAsync, adding?.Refusal ?? default);

        async Task<SceneRegistration> MarkAsync(string providerSceneId, CancellationToken markCt)
        {
            target.Unanswered.ThrowIfStopped();

            if (held.Value?.GetValueOrDefault(providerSceneId) is not { InstanceSceneId: { } sceneId } row)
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

            return AddAllMissingPlanner.Classify(
                target.Counted(
                    await target.Instance.SetSceneMonitoredAsync(sceneId, monitored, markCt)
                        .ConfigureAwait(false)));
        }

        // An add Whisparr turns down because it already holds the scene neither reads nor sets that
        // scene's monitored flag, so the run counts it as refused rather than as already monitored.
        static SceneRegistration Offered(SceneRegistration added)
            => added is SceneRegistration.AlreadyHeld ? SceneRegistration.Refused : added;
    }

    // The rows the instance holds under one entity's catalogue, by provider id, as the instance
    // holds them when the run starts rather than as the page was drawn: a held copy can predate a row the
    // instance gained since. What a writer read predates its own writes, so it is not held for a page to
    // draw from. The identifier is resolved as the tab resolves it, by name where the library stores
    // none. An entity neither way identified has no catalogue there, so it answers as one the instance
    // does not hold.
    private static async Task<Resolved<Dictionary<string, WhisparrCatalogueScene>>>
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
            return identity.WasReached
                ? MonitorRefusalKind.InstanceHoldsNoSuchEntity
                : MonitorRefusalKind.DidNotReachWhisparr;
        }

        var catalogue = await target.Instance.ReadEntityCatalogueAsync(owning, foreignId, runCt)
            .ConfigureAwait(false);
        if (catalogue.Value is not { } scenes)
        {
            return catalogue switch
            {
                { NotFound: true } => MonitorRefusalKind.InstanceHoldsNoSuchEntity,
                { Outcome: WhisparrOutcome.TooLarge } => MonitorRefusalKind.AnswerTooLargeToRead,
                _ => MonitorRefusalKind.DidNotReachWhisparr,
            };
        }

        var rows = new Dictionary<string, WhisparrCatalogueScene>(StringComparer.Ordinal);
        foreach (var scene in scenes)
        {
            if (scene.InstanceSceneId is not null)
            {
                rows[scene.ProviderSceneId] = scene;
            }
        }

        return rows;
    }

    // Add is null where no add could be composed, and Refusal says why.
    private sealed record SceneAdding(
        Func<string, CancellationToken, Task<SceneRegistration>>? Add, Refusal Refusal);

    // For a scene a reader asked for by name, whose caller answers for the exclusion list.
    //
    // Composed once for the run rather than once per scene. The agreement is cached per library root,
    // but a per-scene composition would still repeat the counts for every scene in a page.
    private static async Task<SceneAdding> ComposeSceneAddAsync(
        WhisparrEntityKind owningKind,
        int owningId,
        MonitoringTarget target,
        IServiceProvider services,
        CancellationToken runCt)
    {
        var defaults = await ReadAddDefaultsAsync(
                target,
                EntityRootIn(services, target, FilesOfEntity(owningKind, owningId)),
                runCt)
            .ConfigureAwait(false);

        return defaults.Defaults is { } composeWith
            ? new SceneAdding(
                async (providerSceneId, markCt) => AddAllMissingPlanner.Classify(
                    target.Counted(
                        await AddPastDateGateAsync(
                            target.Instance, providerSceneId, monitored: true, composeWith, markCt).ConfigureAwait(false))),
                MonitorRefusalKind.None)
            : new SceneAdding(null, defaults.Refusal);
    }

    // An add Whisparr accepts takes the scene off its exclusion list, so a scene a person excluded is
    // sent none. The entry a date gate made is no person's choice about the scene and does not leave
    // it out. A list that was not read cannot say the scene is not excluded.
    private static async Task<SyncRegistration> AddOwnedSceneAsync(
        MonitoringTarget target, string foreignId, AddDefaults defaults, CancellationToken ct)
    {
        var listed = await ReadExclusionBeforeActingAsync(target, foreignId, ct).ConfigureAwait(false);
        if (listed.Value is not { } exclusion)
        {
            return SyncRegistration.Unanswered;
        }

        if (exclusion.ByAPerson)
        {
            return SyncRegistration.LeftOut;
        }

        return SyncRegistration.Offered(
            target.Counted(
                await AddPastDateGateAsync(target.Instance, foreignId, monitored: false, defaults, ct)
                    .ConfigureAwait(false)));
    }

    // An answer here does not end a row of unanswered requests: the add or the write after it takes
    // longer, so an instance too busy for that can still answer this and the run would never stop.
    private static async Task<WhisparrAnswer<SceneExclusionLookup>> ReadExclusionBeforeActingAsync(
        MonitoringTarget target, string foreignId, CancellationToken ct)
    {
        var listed = await target.Instance.FindSceneExclusionAsync(foreignId, ct).ConfigureAwait(false);
        if (listed.Outcome is WhisparrOutcome.NoAnswer)
        {
            target.Unanswered.NotAnswered();
        }

        return listed;
    }

    // Whisparr turns down an add for a scene released before the date its studio or performer is
    // monitored from, and puts the scene on its exclusion list as it does. It accepts an add for a
    // scene that is on the list and takes it off, so the same add sent again is the one that lands.
    private static async Task<AddedScene> AddPastDateGateAsync(
        WhisparrInstance instance,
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
        return listed switch
        {
            { Value.ByDateGate: true }
                => await instance.AddSceneAsync(foreignId, monitored, defaults, ct).ConfigureAwait(false),
            { Outcome: WhisparrOutcome.NoAnswer }
                => new AddedScene(listed.Outcome, listed.StatusCode, Entry: null, AlreadyHeld: false),
            _ => answered,
        };
    }
}
