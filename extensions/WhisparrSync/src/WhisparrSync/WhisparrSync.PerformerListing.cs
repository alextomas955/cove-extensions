using Microsoft.Extensions.DependencyInjection;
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
                services.GetRequiredService<IEntityIdentityPort>(), entity.Kind, entity.CoveId, target, ct)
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
                    services.GetRequiredService<IOwnedScenePort>(),
                    await IdentityEndpoint.NamespacedAsync(options, source, ct).ConfigureAwait(false),
                    ct)
                .ConfigureAwait(false);
        }

        // Matched without regard to case, as the list read matches the rows it answers.
        var credited = scenes
            .SelectMany(scene => scene.Performers)
            .Select(performer => performer.ForeignId)
            .Where(id => !string.IsNullOrWhiteSpace(id))
            .Distinct(StringComparer.OrdinalIgnoreCase)
            .ToArray();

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
                return NotAllListed(listed);
            }

            int[] hidden = [.. held.Values
                .Where(card => card.Hidden == true)
                .Select(card => card.InstanceId)
                .OfType<int>()];
            foreach (var written in hidden.Chunk(PerformerWriteChunk))
            {
                var shown = await ContainedAsync(
                        () => target.Instance.ListPerformersAsync(written, ct), target, _log, ct)
                    .ConfigureAwait(false);
                if (shown?.Outcome() is not MonitorRefusalKind.None)
                {
                    return NotAllListed(listed);
                }

                listed += written.Length;

                // A refresh the instance did not take leaves the performer listed with the name and
                // photo its scene carried, which is not a reason to stop listing the rest.
                await ContainedAsync(
                        () => target.Instance.RefreshPerformersAsync(written, ct), target, _log, ct)
                    .ConfigureAwait(false);
            }
        }

        return ReflectOwnedJob.Untaken with { PerformersListed = listed };
    }

    private static ReflectOwnedRun NotAllListed(int listed)
        => ReflectOwnedJob.Untaken with { PerformersListed = listed, PerformersNotAllListed = true };

    // The scenes the library holds, asked one chunk at a time as the missing surface asks them.
    private async Task<IReadOnlyList<WhisparrCatalogueScene>> OwnedAmongAsync(
        IReadOnlyList<WhisparrCatalogueScene> scenes,
        IOwnedScenePort owned,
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
