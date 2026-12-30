using Microsoft.Extensions.Logging;
using WhisparrSync.Connection;
using WhisparrSync.Contracts;
using WhisparrSync.Diagnostics;
using WhisparrSync.Identity;
using WhisparrSync.Library;
using WhisparrSync.Options;
using WhisparrSync.Whisparr;

namespace WhisparrSync.Linking;

internal sealed class PerformerLister(
    OptionsStore options,
    EntityIdentityPort identities,
    OwnedScenePort owned,
    ListedPerformerPort seen,
    WhisparrTargets targets,
    LinkingSizes sizes,
    ILogger<PerformerLister> log)
{
    // Whisparr keeps a performer credited on a scene as a hidden, unmonitored record. This makes
    // the ones the setting names visible and leaves them unmonitored, so Whisparr wants none of
    // their scenes.
    //
    // A catalogue that could not be read lists nothing rather than a part.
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

    // False where Whisparr did not answer, so the same scenes are worth another try. True where it is
    // too old: the update can be months away, and the import history would be read again until then.
    internal async Task<bool> ListForScenesAsync(
        IReadOnlyCollection<string> remoteIds, CancellationToken ct)
    {
        var stored = await options.LoadAsync(ct).ConfigureAwait(false);
        if (stored.PerformersInWhisparr == PerformersInWhisparr.HiddenByWhisparr)
        {
            return true;
        }

        var target = await targets.ResolveConnectedAsync(ct).ConfigureAwait(false);
        if (target is not { Source: not null })
        {
            return target?.SourceRefusal is RefusalKind.WhisparrTooOld;
        }

        var scenes = new List<WhisparrCatalogueScene>();
        foreach (var remoteId in remoteIds)
        {
            // A Whisparr that did not answer for one scene is not asked about the rest, because
            // each would hold the worker for the whole time limit.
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

    // A performer that was visible before and is hidden now was hidden by the user, and stays
    // hidden. StoppedBy is the answer that ended the listing early, and null where every one was
    // listed.
    private async Task<(int Listed, WhisparrOutcome? StoppedBy)> ListCreditedAsync(
        IEnumerable<WhisparrCatalogueScene> scenes,
        WhisparrTarget target,
        CancellationToken ct)
    {
        // Without regard to case, as the list read matches its rows.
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

                // A performer whose refresh failed stays listed with the name and photo its scene
                // carried, so the rest are still listed.
                target.Counted(
                    await target.Instance.RefreshPerformersAsync(ids, ct).ConfigureAwait(false));
            }
        }

        return (listed, null);
    }

    private static LinkRun NotAllListed(int listed)
        => new LinkRun { PerformersListed = listed, PerformersNotAllListed = true };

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
