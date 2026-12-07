using WhisparrSync.Providers;

namespace WhisparrSync.Tests.TestSupport;

internal static class TestProviderCatalogues
{
    // Production chooses by the source the instance reads. A case that names its catalogue outright
    // answers that one whatever source it is asked for, so what the case drives is the catalogue it
    // supplied.
    internal static ProviderCatalogueSource Naming(IProviderCatalogue catalogue)
        => _ => catalogue;
}
