using WhisparrSync.Contracts;
using WhisparrSync.Identity;
using WhisparrSync.Missing;
using WhisparrSync.Monitoring;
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

    public Task<ProviderFacetSearch> SearchFacetValuesAsync(
        WhisparrEntityKind kind,
        string providerEntityId,
        string facetKey,
        string fragment,
        CancellationToken ct)
        => Task.FromResult(ProviderFacetSearch.NotReached);
}

internal sealed class StubEntityIdentities(IdentityResolution answer) : IEntityIdentityPort
{
    public StubEntityIdentities(string? foreignId)
        : this(foreignId is null ? IdentityResolution.Unmatched : IdentityResolution.At(foreignId))
    {
    }

    public Task<IdentityResolution> ResolveAsync(
        WhisparrEntityKind kind, int coveId, MetadataSource source, CancellationToken ct)
        => Task.FromResult(answer);
}

internal sealed class StubOwnedScenes(params string[] owned) : IOwnedScenePort
{
    public Task<IReadOnlySet<string>> ReadOwnedAsync(
        string identityEndpoint, IReadOnlyList<string> providerSceneIds, CancellationToken ct)
        => Task.FromResult<IReadOnlySet<string>>(owned.ToHashSet(StringComparer.Ordinal));
}
