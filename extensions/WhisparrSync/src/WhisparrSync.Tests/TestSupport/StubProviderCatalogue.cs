using WhisparrSync.Contracts;
using WhisparrSync.Providers;

namespace WhisparrSync.Tests.TestSupport;

// The counts are the point: a case claiming that a refusal reaches no provider asserts a zero here
// rather than an empty result, which an implementation that called and discarded would also
// produce.
internal sealed class StubProviderCatalogue(
    int? catalogueSize = 0, ProviderIdentityLookup? lookup = null) : IProviderCatalogue
{
    public int SizeReads { get; private set; }

    public List<(WhisparrEntityKind Kind, string Name, IReadOnlyList<string> Aliases)> Lookups { get; }
        = [];

    public string ProviderName => "StashDB";

    public string? SceneAddress(string providerSceneId) => null;

    public Task<int?> ReadCatalogueSizeAsync(ProviderCatalogueRequest request, CancellationToken ct)
    {
        SizeReads++;
        return Task.FromResult(catalogueSize);
    }

    public Task<ProviderIdentityLookup> LookUpByNameAsync(
        WhisparrEntityKind kind, string name, IReadOnlyList<string> aliases, CancellationToken ct)
    {
        Lookups.Add((kind, name, aliases));
        return Task.FromResult(lookup ?? ProviderIdentityLookup.Unmatched);
    }
}
