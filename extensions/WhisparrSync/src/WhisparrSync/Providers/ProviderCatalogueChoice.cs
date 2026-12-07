using WhisparrSync.Identity;

namespace WhisparrSync.Providers;

/// <summary>The catalogue of the metadata source the connected instance reads its scenes from.</summary>
/// <remarks>
/// A caller reads the source from the instance once at the boundary of its own operation and uses
/// the catalogue answered for it for the rest of that operation. The catalogue of the other source
/// names no scene the instance holds.
/// </remarks>
internal delegate IProviderCatalogue ProviderCatalogueSource(MetadataSource source);

// Registered per scope, so both arms of one request answer against the same catalogue instances.
internal sealed class ProviderCatalogueChoice(StashDbCatalogue stashDb, ThePornDbCatalogue thePornDb)
{
    public IProviderCatalogue For(MetadataSource source)
        => source == MetadataSource.ThePornDb ? thePornDb : stashDb;
}
