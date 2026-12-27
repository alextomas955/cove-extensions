using WhisparrSync.Connection;
using WhisparrSync.Contracts;
using WhisparrSync.Refusals;
using WhisparrSync.Whisparr;

namespace WhisparrSync.Missing;

internal sealed class HeldSceneRows(MissingIdentityResolver identities)
{
    // The rows Whisparr holds under one entity's catalogue, by provider id, as they are when the
    // run starts. The copy a page was drawn from can predate a row Whisparr gained since. What is
    // read here predates the run's own writes, so it is not held for a page. An entity with no
    // identifier answers as one Whisparr does not hold.
    internal async Task<Resolved<Dictionary<string, WhisparrCatalogueScene>>>
        ReadAsync(
            WhisparrEntityKind owning,
            int owningId,
            MetadataSource source,
            WhisparrTarget target,
            CancellationToken runCt)
    {
        var identity = await identities
            .ResolveAsync(owning, owningId, source, runCt).ConfigureAwait(false);
        if (identity.ProviderEntityId is not { } foreignId)
        {
            return identity.Refusal is MissingRefusalKind.ProviderUnreachable or MissingRefusalKind.ProviderRefusedKey
                ? RefusalKind.DidNotReachWhisparr
                : RefusalKind.InstanceHoldsNoSuchEntity;
        }

        var catalogue = await target.Instance.ReadEntityCatalogueAsync(owning, foreignId, runCt)
            .ConfigureAwait(false);
        if (catalogue.Value is not { } scenes)
        {
            return catalogue switch
            {
                { NotFound: true } => RefusalKind.InstanceHoldsNoSuchEntity,
                { Outcome: WhisparrOutcome.TooLarge } => RefusalKind.AnswerTooLargeToRead,
                _ => RefusalKind.DidNotReachWhisparr,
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
}
