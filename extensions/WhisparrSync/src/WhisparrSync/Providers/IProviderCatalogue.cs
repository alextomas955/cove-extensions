using WhisparrSync.Contracts;

namespace WhisparrSync.Providers;

internal sealed record ProviderCatalogueRequest(WhisparrEntityKind Kind, string ProviderEntityId);

/// <summary>
/// <c>Counted</c> names the entities whose scenes are in <c>Scenes</c>. One that could not be read is
/// not in it.
/// </summary>
internal sealed record ProviderSceneCount(int Scenes, IReadOnlyList<string> Counted);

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

internal enum SceneHashAlgorithm
{
    Oshash,

    Phash,
}

/// <summary>
/// A hash that users of the source submitted for the scene. <c>DurationSeconds</c> is the length of
/// the file it was made from, and null where the source gives none.
/// </summary>
internal sealed record SceneFingerprint(
    string ProviderSceneId, SceneHashAlgorithm Algorithm, string Hash, int? DurationSeconds);

/// <summary>
/// Reads one page of an entity's scenes by the provider's own identifiers. The first page is one. Null
/// where it could not be read.
/// </summary>
internal delegate Task<IReadOnlyList<string>?> ReadScenePage(int page, CancellationToken ct);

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
    /// How many scenes the provider lists for all of the entities together. Null where none could be
    /// read, or where so many entities would cost too many requests.
    /// </summary>
    /// <param name="providerEntityIds">At least one, and each once.</param>
    Task<ProviderSceneCount?> CountScenesAsync(
        WhisparrEntityKind kind, IReadOnlyList<string> providerEntityIds, CancellationToken ct);

    /// <summary>The scenes on each page of the list that <see cref="OpenScenesAsync"/> opens.</summary>
    int ScenesPerPage { get; }

    /// <summary>
    /// Opens the list of the entity's scenes, or null where it could not be opened. This can cost a
    /// request of its own, so open the list once and read all of its pages from it.
    /// </summary>
    Task<ReadScenePage?> OpenScenesAsync(ProviderCatalogueRequest request, CancellationToken ct);

    /// <summary>
    /// Matched exactly. <paramref name="aliases"/> are ignored by a provider that does not match on
    /// them.
    /// </summary>
    Task<ProviderIdentityLookup> LookUpByNameAsync(
        WhisparrEntityKind kind, string name, IReadOnlyList<string> aliases, CancellationToken ct);

    /// <summary>The most scenes <see cref="ReadFingerprintsAsync"/> takes.</summary>
    int ScenesPerFingerprintRead { get; }

    /// <summary>
    /// One request. Null where the provider gave no answer, or refused the key or the query. A scene
    /// the provider does not know has no fingerprints.
    /// </summary>
    Task<IReadOnlyList<SceneFingerprint>?> ReadFingerprintsAsync(
        IReadOnlyList<string> providerSceneIds, CancellationToken ct);
}

/// <summary>
/// Reads a scene's cover picture by its stored identifier. A provider that holds no cover pictures
/// does not implement this.
/// </summary>
internal interface IReadsSceneCover
{
    /// <summary>Empty for a scene with no picture, and null where that was not read.</summary>
    Task<string?> ReadSceneCoverAsync(string providerSceneId, CancellationToken ct);
}

/// <summary>
/// The catalogue of the metadata source Whisparr reads its scenes from. Read the source from
/// Whisparr once per operation: the catalogue of the other source names no scene Whisparr holds.
/// </summary>
internal delegate IProviderCatalogue ProviderCatalogueSource(MetadataSource source);
