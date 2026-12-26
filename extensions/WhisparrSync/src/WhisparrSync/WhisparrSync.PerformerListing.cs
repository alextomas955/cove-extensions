using Cove.Extensions.Shared;
using Cove.Plugins;
using Microsoft.Extensions.DependencyInjection;
using WhisparrSync.Connection;
using WhisparrSync.Contracts;
using WhisparrSync.Identity;
using WhisparrSync.Missing;
using WhisparrSync.Monitoring;
using WhisparrSync.Options;
using WhisparrSync.Whisparr;

namespace WhisparrSync;

public sealed partial class WhisparrSync
{
    // How many performers one list read carries, and how many scenes one read of the library names.
    // Settable so a case can cross a chunk boundary without seeding hundreds of performers.
    internal int PerformerListChunk { get; set; } = 500;

    // How many performers one editor write and one refresh carry. Whisparr starts a photo download for
    // every performer a write makes visible, all at once and on the threads its own requests need, so
    // each performer costs more in a larger write and one the size of a list read outlives its limit.
    internal int PerformerWriteChunk { get; set; } = 25;

    // The last step of an entity's run. Whisparr keeps a performer credited on a scene as a hidden,
    // unmonitored record. This makes the ones the setting names visible and reads their details,
    // and leaves them unmonitored, so Whisparr wants none of their scenes.
    //
    // What is held is bounded by the entity's catalogue, which the works read already caps, and
    // never by the library. A catalogue that could not be read lists nothing rather than a part.
    private async Task<ReflectOwnedRun> ListPerformersAsync(
        MonitoredEntity entity,
        MonitoringTarget target,
        IServiceProvider services,
        CancellationToken ct)
    {
        var options = services.GetRequiredService<OptionsStore>();
        var listing = (await options.LoadAsync(ct).ConfigureAwait(false)).PerformersInWhisparr;
        if (listing == PerformersInWhisparr.HiddenByWhisparr || target.Source is not { } source)
        {
            return ReflectOwnedJob.Untaken;
        }

        var identity = await IdentityOfAsync(
                services.GetRequiredService<EntityIdentityPort>(), entity.Kind, entity.CoveId, target, ct)
            .ConfigureAwait(false);
        if (identity.ForeignId is not { } foreignId)
        {
            return ReflectOwnedJob.Untaken;
        }

        var catalogue = await ContainedAsync<WhisparrEntityCatalogue?>(
                async () => await target.Instance.ReadEntityCatalogueAsync(entity.Kind, foreignId, ct)
                    .ConfigureAwait(false),
                target,
                null,
                _log,
                ct)
            .ConfigureAwait(false);
        if (catalogue?.Scenes is not { } scenes)
        {
            return NotAllListed(0);
        }

        if (listing == PerformersInWhisparr.InScenesYouOwn)
        {
            scenes = await OwnedAmongAsync(
                    scenes,
                    services.GetRequiredService<OwnedScenePort>(),
                    await IdentityEndpoint.NamespacedAsync(options, source, ct).ConfigureAwait(false),
                    ct)
                .ConfigureAwait(false);
        }

        var (listed, all) = await ListCreditedAsync(scenes, target, services, ct).ConfigureAwait(false);
        return all ? ReflectOwnedJob.Untaken with { PerformersListed = listed } : NotAllListed(listed);
    }

    // The performers of the scenes whose files the library has just taken. In a scope of its own, so
    // its save commits nothing an import left unsaved. Every failure ends here, because a backstop
    // walk that raised would not store how far it read.
    private Task ListScenePerformersAsync(
        IExtensionServiceScopeFactory scopes, IReadOnlyCollection<string> remoteIds, CancellationToken ct)
        => ContainedAsync(
            () => RunAsSystem.RunInSystemScopeAsync(
                scopes, services => ListScenePerformersAsync(services, remoteIds, ct)),
            WhisparrSyncLog.ScenePerformersFaulted,
            ct);

    private async Task ListScenePerformersAsync(
        IServiceProvider services, IReadOnlyCollection<string> remoteIds, CancellationToken ct)
    {
        var whisparr = services.GetRequiredService<WhisparrAccess>();
        if ((await whisparr.Options.LoadAsync(ct).ConfigureAwait(false)).PerformersInWhisparr
                == PerformersInWhisparr.HiddenByWhisparr
            || await ResolveTargetAsync(whisparr, ct).ConfigureAwait(false)
                is not { Source: not null } target)
        {
            return;
        }

        var scenes = new List<WhisparrCatalogueScene>();
        foreach (var remoteId in remoteIds)
        {
            // An instance that did not answer for one scene is not asked about the rest: each would
            // hold the worker for the whole time limit.
            if (await ContainedAsync(
                    () => target.Instance.ReadSceneByRemoteIdAsync(remoteId, ct), target, _log, ct)
                .ConfigureAwait(false) is not { } answered)
            {
                return;
            }

            if (answered.Outcome() is MonitorRefusalKind.None
                && WhisparrPayloadReader.ArrayIn(answered.Body) is { } rows)
            {
                scenes.AddRange(rows.Select(CatalogueSceneProjector.Scene).OfType<WhisparrCatalogueScene>());
            }
            else
            {
                WhisparrSyncLog.PerformersRefused(_log, target.Binding.BaseAddress.Host);
            }
        }

        await ListCreditedAsync(scenes, target, services, ct).ConfigureAwait(false);
    }

    // A performer that was visible before and is hidden now was hidden by a person, and stays hidden.
    private async Task<(int Listed, bool All)> ListCreditedAsync(
        IEnumerable<WhisparrCatalogueScene> scenes,
        MonitoringTarget target,
        IServiceProvider services,
        CancellationToken ct)
    {
        // Matched without regard to case, as the list read matches the rows it answers.
        var credited = scenes
            .SelectMany(scene => scene.Performers)
            .Select(performer => performer.ForeignId)
            .Where(id => !string.IsNullOrWhiteSpace(id))
            .Distinct(StringComparer.OrdinalIgnoreCase)
            .ToArray();

        var seen = services.GetRequiredService<ListedPerformerPort>();
        var listed = 0;
        foreach (var chunk in credited.Chunk(PerformerListChunk))
        {
            var held = await ContainedAsync<IReadOnlyDictionary<string, WhisparrHeldCard>?>(
                    async () => await target.Instance
                        .ReadHeldEntitiesAsync(WhisparrEntityKind.Performer, chunk, ct)
                        .ConfigureAwait(false),
                    target,
                    null,
                    _log,
                    ct)
                .ConfigureAwait(false);
            if (held is null)
            {
                return (listed, false);
            }

            await seen.RecordAsync(
                target.Binding, [.. held.Where(entry => entry.Value.Hidden == false)], ct)
                .ConfigureAwait(false);

            var hidden = held
                .Where(entry => entry.Value is { Hidden: true, InstanceId: not null })
                .ToDictionary(StringComparer.Ordinal);
            var hiddenByAPerson = await seen.SeenVisibleAsync(target.Binding, hidden, ct)
                .ConfigureAwait(false);
            foreach (var written in hidden
                .Where(entry => !hiddenByAPerson.Contains(entry.Key))
                .Chunk(PerformerWriteChunk))
            {
                int[] ids = [.. written.Select(entry => entry.Value.InstanceId!.Value)];
                var shown = await ContainedAsync(
                        () => target.Instance.ListPerformersAsync(ids, ct), target, _log, ct)
                    .ConfigureAwait(false);
                if (shown?.Outcome() is not MonitorRefusalKind.None)
                {
                    if (shown is not null)
                    {
                        WhisparrSyncLog.PerformersRefused(_log, target.Binding.BaseAddress.Host);
                    }

                    return (listed, false);
                }

                listed += written.Length;
                await seen.RecordAsync(target.Binding, written, ct).ConfigureAwait(false);

                // A refresh the instance did not take leaves the performer listed with the name and
                // photo its scene carried, which is not a reason to stop listing the rest.
                await ContainedAsync(
                        () => target.Instance.RefreshPerformersAsync(ids, ct), target, _log, ct)
                    .ConfigureAwait(false);
            }
        }

        return (listed, true);
    }

    private static ReflectOwnedRun NotAllListed(int listed)
        => ReflectOwnedJob.Untaken with { PerformersListed = listed, PerformersNotAllListed = true };

    // The scenes the library holds, asked one chunk at a time as the missing surface asks them.
    private async Task<IReadOnlyList<WhisparrCatalogueScene>> OwnedAmongAsync(
        IReadOnlyList<WhisparrCatalogueScene> scenes,
        OwnedScenePort owned,
        string identityEndpoint,
        CancellationToken ct)
    {
        var kept = new List<WhisparrCatalogueScene>();
        foreach (var chunk in scenes.Chunk(PerformerListChunk))
        {
            var held = await owned
                .ReadOwnedAsync(identityEndpoint, [.. chunk.Select(scene => scene.ProviderSceneId)], ct)
                .ConfigureAwait(false);
            kept.AddRange(chunk.Where(scene => held.Contains(scene.ProviderSceneId)));
        }

        return kept;
    }
}
