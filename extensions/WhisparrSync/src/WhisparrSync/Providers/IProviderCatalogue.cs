using WhisparrSync.Contracts;

namespace WhisparrSync.Providers;

internal sealed record ProviderCatalogueRequest(WhisparrEntityKind Kind, string ProviderEntityId);

internal enum ProviderLookupOutcome
{
    /// <summary>
    /// The provider did not answer, which does not say that the entity is absent.
    /// </summary>
    NotReached,

    KeyRefused,

    Unmatched,

    /// <summary>
    /// The provider has several entities with the name. A pick would depend on the order they came
    /// in.
    /// </summary>
    Ambiguous,

    Matched,
}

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

/// <summary>One page of the scenes the provider lists, by its own identifiers.</summary>
internal sealed record ProviderScenePage(IReadOnlyList<string> SceneIds, bool More);

/// <summary>
/// The metadata provider configured in Cove. No member takes a path, verb or query string, so a
/// caller cannot send the stored key to an address of its choosing.
/// </summary>
internal interface IProviderCatalogue
{
    string ProviderName { get; }

    /// <summary>
    /// Where the provider shows the scene to a browser, or null where the identifier gives no
    /// public address.
    /// </summary>
    string? SceneAddress(string providerSceneId);

    /// <summary>
    /// Null where the size could not be read. Zero is a catalogue the provider lists nothing in.
    /// </summary>
    Task<int?> ReadCatalogueSizeAsync(ProviderCatalogueRequest request, CancellationToken ct);

    /// <summary>
    /// The page of the entity's scenes counted from one, or null where it could not be read.
    /// </summary>
    Task<ProviderScenePage?> ReadScenePageAsync(
        ProviderCatalogueRequest request, int page, CancellationToken ct);

    /// <summary>
    /// Matched exactly. <paramref name="aliases"/> are ignored by a provider that does not match on
    /// them.
    /// </summary>
    Task<ProviderIdentityLookup> LookUpByNameAsync(
        WhisparrEntityKind kind, string name, IReadOnlyList<string> aliases, CancellationToken ct);
}

/// <summary>
/// Reads a scene's cover picture by its stored identifier. A provider that holds no cover pictures
/// does not implement this.
/// </summary>
internal interface IReadsSceneCover
{
    Task<string?> ReadSceneCoverAsync(string providerSceneId, CancellationToken ct);
}

/// <summary>
/// The catalogue of the metadata source Whisparr reads its scenes from. Read the source from
/// Whisparr once per operation: the catalogue of the other source names no scene Whisparr holds.
/// </summary>
internal delegate IProviderCatalogue ProviderCatalogueSource(MetadataSource source);
