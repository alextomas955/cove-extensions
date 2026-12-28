using WhisparrSync.Contracts;

namespace WhisparrSync.Providers;

internal static class MetadataSourceName
{
    internal static string Of(MetadataSource source)
        => source == MetadataSource.StashDb ? StashDbCatalogue.ProviderName : ThePornDbCatalogue.ProviderName;
}
