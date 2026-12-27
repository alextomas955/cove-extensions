using Microsoft.Extensions.Logging;
using WhisparrSync.Connection;
using WhisparrSync.Contracts;
using WhisparrSync.Diagnostics;
using WhisparrSync.Identity;
using WhisparrSync.Library;
using WhisparrSync.Options;
using WhisparrSync.Whisparr;

namespace WhisparrSync.Linking;

/// <summary>Lists in Whisparr the performers of the scenes it has.</summary>
internal sealed class PerformerLister(
    OptionsStore options,
    EntityIdentityPort identities,
    OwnedScenePort owned,
    ListedPerformerPort seen,
    WhisparrTargets targets,
    LinkingSizes sizes,
    ILogger<PerformerLister> log)
{
    // The last step of an entity's run. Whisparr keeps a performer credited on a scene as a hidden,
    // unmonitored record. This makes the ones the setting names visible and reads their details,
    // and leaves them unmonitored, so Whisparr wants none of their scenes.
    //
    // What is held is bounded by the entity's catalogue, which the works read already caps, and
    // never by the library. A catalogue that could not be read lists nothing rather than a part.
    internal async Task<LinkRun> ListForEntityAsync(
        MonitoredEntity entity,
        WhisparrTarget target,
        CancellationToken ct)
    {
        var listing = (await options.LoadAsync(ct).ConfigureAwait(false))
            .PerformersInWhisparr;
        if (listing == PerformersInWhisparr.HiddenByWhisparr || target.Source is not { } source)
        {
            return new LinkRun();
        }

        var identity = await target.IdentityOfAsync(identities, entity.Kind, entity.CoveId, ct)
            .ConfigureAwait(false);
        if (identity.Value is not { } foreignId)
        {
            return new LinkRun();
        }

        var catalogue = target.Counted(
            await target.Instance.ReadEntityCatalogueAsync(entity.Kind, foreignId, ct).ConfigureAwait(false));
        if (catalogue.Value is not { } scenes)
        {
            return NotAllListed(0);
        }

        if (listing == PerformersInWhisparr.InScenesYouOwn)
        {
            scenes = await OwnedAmongAsync(scenes, IdentityEndpoint.StandardFor(source), ct)
                .ConfigureAwait(false);
        }

        var (listed, stoppedBy) = await ListCreditedAsync(scenes, target, ct).ConfigureAwait(false);
        return stoppedBy is null ? new LinkRun { PerformersListed = listed } : NotAllListed(listed);
    }

    // False where Whisparr did not answer, so the same scenes are worth another try.
    internal async Task<bool> ListForScenesAsync(
        IReadOnlyCollection<string> remoteIds, CancellationToken ct)
    {
        var stored = await options.LoadAsync(ct).ConfigureAwait(false);
        if (stored.PerformersInWhisparr == PerformersInWhisparr.HiddenByWhisparr)
        {
            return true;
        }

        if (await targets.ResolveConnectedAsync(ct).ConfigureAwait(false) is not { Source: not null } target)
        {
            return false;
        }

        var scenes = new List<WhisparrCatalogueScene>();
        foreach (var remoteId in remoteIds)
        {
            // An instance that did not answer for one scene is not asked about the rest: each would
            // hold the worker for the whole time limit.
            var answered = await target.Instance.ReadCatalogueSceneAsync(remoteId, ct).ConfigureAwait(false);
            if (answered.Outcome is WhisparrOutcome.NoAnswer)
            {
                return false;
            }

            if (answered.Value is { } listed)
            {
                scenes.AddRange(listed);
            }
            else
            {
                WhisparrSyncLog.PerformersRefused(log, target.Binding.BaseAddress.Host);
            }
        }

        var (_, stoppedBy) = await ListCreditedAsync(scenes, target, ct).ConfigureAwait(false);
        return stoppedBy is not WhisparrOutcome.NoAnswer;
    }

    // A performer that was visible before and is hidden now was hidden by a person, and stays hidden.
    // StoppedBy is the answer that ended the listing early, and is null where every one was listed.
    private async Task<(int Listed, WhisparrOutcome? StoppedBy)> ListCreditedAsync(
        IEnumerable<WhisparrCatalogueScene> scenes,
        WhisparrTarget target,
        CancellationToken ct)
    {
        // Matched without regard to case, as the list read matches the rows it answers.
        var credited = scenes
            .SelectMany(scene => scene.Performers)
            .Select(performer => performer.ForeignId)
            .Where(id => !string.IsNullOrWhiteSpace(id))
            .Distinct(StringComparer.OrdinalIgnoreCase)
            .ToArray();

        var listed = 0;
        foreach (var chunk in credited.Chunk(sizes.PerformersInOneRead))
        {
            var read = target.CountedWhereRead(
                await target.Instance.ReadHeldEntitiesAsync(WhisparrEntityKind.Performer, chunk, ct)
                    .ConfigureAwait(false));
            if (read.Value is not { } held)
            {
                return (listed, read.Outcome);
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
                .Chunk(sizes.PerformersInOneWrite))
            {
                int[] ids = [.. written.Select(entry => entry.Value.InstanceId).OfType<int>()];
                var shown = target.Counted(
                    await target.Instance.ListPerformersAsync(ids, ct).ConfigureAwait(false));
                if (!shown.Taken)
                {
                    if (shown.Outcome is not WhisparrOutcome.NoAnswer)
                    {
                        WhisparrSyncLog.PerformersRefused(log, target.Binding.BaseAddress.Host);
                    }

                    return (listed, shown.Outcome);
                }

                listed += written.Length;
                await seen.RecordAsync(target.Binding, written, ct).ConfigureAwait(false);

                // A refresh the instance did not take leaves the performer listed with the name and
                // photo its scene carried, which is not a reason to stop listing the rest.
                target.Counted(
                    await target.Instance.RefreshPerformersAsync(ids, ct).ConfigureAwait(false));
            }
        }

        return (listed, null);
    }

    private static LinkRun NotAllListed(int listed)
        => new LinkRun { PerformersListed = listed, PerformersNotAllListed = true };

    // The scenes the library holds, asked one chunk at a time as the missing surface asks them.
    private async Task<IReadOnlyList<WhisparrCatalogueScene>> OwnedAmongAsync(
        IReadOnlyList<WhisparrCatalogueScene> scenes,
        string identityEndpoint,
        CancellationToken ct)
    {
        var kept = new List<WhisparrCatalogueScene>();
        foreach (var chunk in scenes.Chunk(sizes.PerformersInOneRead))
        {
            var held = await owned
                .ReadOwnedAsync(identityEndpoint, [.. chunk.Select(scene => scene.ProviderSceneId)], ct)
                .ConfigureAwait(false);
            kept.AddRange(chunk.Where(scene => held.Contains(scene.ProviderSceneId)));
        }

        return kept;
    }
}
