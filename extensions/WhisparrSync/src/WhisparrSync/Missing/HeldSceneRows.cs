using WhisparrSync.Connection;
using WhisparrSync.Contracts;
using WhisparrSync.Refusals;
using WhisparrSync.Whisparr;

namespace WhisparrSync.Missing;

/// <summary>Reads the rows Whisparr holds for the scenes of one studio or performer.</summary>
internal sealed class HeldSceneRows(MissingIdentityResolver identities)
{
    // The rows the instance holds under one entity's catalogue, by provider id, as the instance
    // holds them when the run starts rather than as the page was drawn: a held copy can predate a row the
    // instance gained since. What a writer read predates its own writes, so it is not held for a page to
    // draw from. The identifier is resolved as the tab resolves it, by name where the library stores
    // none. An entity neither way identified has no catalogue there, so it answers as one the instance
    // does not hold.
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
                ? MonitorRefusalKind.DidNotReachWhisparr
                : MonitorRefusalKind.InstanceHoldsNoSuchEntity;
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
}
