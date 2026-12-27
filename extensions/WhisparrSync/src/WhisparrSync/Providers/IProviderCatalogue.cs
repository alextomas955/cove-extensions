using WhisparrSync.Contracts;
using WhisparrSync.Identity;

namespace WhisparrSync.Providers;

/// <summary>The entity whose whole provider catalogue is counted.</summary>
internal sealed record ProviderCatalogueRequest(WhisparrEntityKind Kind, string ProviderEntityId);

/// <summary>What came of looking one entity up by its name.</summary>
internal enum ProviderLookupOutcome
{
    /// <summary>The provider did not answer, which states no absence.</summary>
    NotReached,

    /// <summary>The provider does not accept the key, so nothing was looked up.</summary>
    KeyRefused,

    /// <summary>The provider has no entity with the name.</summary>
    Unmatched,

    /// <summary>
    /// The provider has several entities with the name. A pick would be left to the order they came in.
    /// </summary>
    Ambiguous,

    /// <summary>The provider has exactly one, and ProviderEntityId names it.</summary>
    Matched,
}

/// <summary>What a provider is known to call one entity, or why it has no name for it.</summary>
internal sealed record ProviderIdentityLookup(ProviderLookupOutcome Outcome, string? ProviderEntityId = null)
{
    internal static ProviderIdentityLookup Matched(string providerEntityId)
        => new(ProviderLookupOutcome.Matched, providerEntityId);

    // For an answer that carries no body.
    internal static ProviderIdentityLookup NotFoundOut(ProviderSend answered)
        => new(answered.Outcome is ProviderOutcome.KeyRefused
            ? ProviderLookupOutcome.KeyRefused
            : ProviderLookupOutcome.NotReached);
}

/// <summary>The metadata provider Cove is configured with, as this product reads it.</summary>
/// <remarks>
/// No member takes a caller-supplied path, verb or query string, so aiming the stored credential at
/// an address of someone's choosing is not expressible rather than being a value a validation step
/// has to refuse.
/// </remarks>
internal interface IProviderCatalogue
{
    /// <summary>What this provider is called, for a reader being told where a page came from.</summary>
    string ProviderName { get; }

    /// <summary>
    /// Where this provider shows the scene <paramref name="providerSceneId"/> names, or null where
    /// no public address can be composed from the identifier the provider issued.
    /// </summary>
    string? SceneAddress(string providerSceneId);

    /// <summary>
    /// How many scenes the provider lists for the catalogue <paramref name="request"/> names, or null
    /// where it could not be answered.
    /// </summary>
    /// <remarks>
    /// Null and zero are different answers. Zero is a catalogue the provider lists nothing in; null
    /// is no measurement at all.
    /// </remarks>
    Task<int?> ReadCatalogueSizeAsync(ProviderCatalogueRequest request, CancellationToken ct);

    /// <summary>
    /// What the provider calls the <paramref name="kind"/> entity named <paramref name="name"/>.
    /// </summary>
    /// <remarks>
    /// Matched exactly, never near. <paramref name="aliases"/> are offered to a provider that
    /// matches on them and ignored by one that does not.
    /// </remarks>
    Task<ProviderIdentityLookup> LookUpByNameAsync(
        WhisparrEntityKind kind, string name, IReadOnlyList<string> aliases, CancellationToken ct);
}

/// <summary>A scene's cover picture can be read from the provider by its stored identifier.</summary>
/// <remarks>
/// A provider holding no cover picture does not implement this, so a caller obtains nothing and
/// leaves the card as the instance composed it. Declared apart from
/// <see cref="IProviderCatalogue"/> for that reason.
/// </remarks>
internal interface IReadsSceneCover
{
    Task<string?> ReadSceneCoverAsync(string providerSceneId, CancellationToken ct);
}

/// <summary>The catalogue of the metadata source the connected instance reads its scenes from.</summary>
/// <remarks>
/// A caller reads the source from the instance once at the boundary of its own operation and uses
/// the catalogue answered for it for the rest of that operation. The catalogue of the other source
/// names no scene the instance holds.
/// </remarks>
internal delegate IProviderCatalogue ProviderCatalogueSource(MetadataSource source);
