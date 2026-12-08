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

// Keeps the identifier arrays it was handed and answers only about the ones in each, as the
// library query does, so a case can read what one query actually carried rather than what the loop
// was asked to send.
internal sealed class RecordingOwnedScenes(params string[] owned) : IOwnedScenePort
{
    private readonly HashSet<string> _owned = owned.ToHashSet(StringComparer.Ordinal);

    public List<IReadOnlyList<string>> Asked { get; } = [];

    public Task<IReadOnlySet<string>> ReadOwnedAsync(
        string identityEndpoint, IReadOnlyList<string> providerSceneIds, CancellationToken ct)
    {
        Asked.Add([.. providerSceneIds]);

        return Task.FromResult<IReadOnlySet<string>>(
            providerSceneIds.Where(_owned.Contains).ToHashSet(StringComparer.Ordinal));
    }
}
