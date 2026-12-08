using WhisparrSync.Contracts;

namespace WhisparrSync.Providers;

/// <summary>What one page of a provider's catalogue is asked for.</summary>
/// <remarks>
/// Page is counted from one. Sort, and every filter key and value, are opaque strings the provider
/// itself issued: this product composes none of its own.
/// </remarks>
public sealed record ProviderCatalogueRequest(
    WhisparrEntityKind Kind,
    string ProviderEntityId,
    int Page,
    int PerPage,
    string? Sort,
    string? TitleSearch,
    IReadOnlyDictionary<string, string> Filters);

/// <summary>One value a provider's facet menu offers.</summary>
public sealed record ProviderFacetValue(string Value, string Label);

/// <summary>One facet menu offered beside a catalogue page.</summary>
/// <remarks>
/// ReportedValueCount is how many values the provider says the menu holds, which may exceed the
/// number carried. A count equal to the number carried is a whole menu.
/// </remarks>
public sealed record ProviderFacetMenu(
    string Key,
    string Label,
    IReadOnlyList<ProviderFacetValue> Values,
    int ReportedValueCount);

/// <summary>What a provider answered when one facet's values were searched.</summary>
/// <remarks>
/// Three answers. A search that matched nothing carries an empty list; a read that answered nothing
/// carries no list at all. A facet the provider has no value list to search is the third answer,
/// not a flag a caller tests before asking.
/// </remarks>
public sealed record ProviderFacetSearch
{
    private ProviderFacetSearch(
        IReadOnlyList<ProviderFacetValue>? values, int reportedValueCount, bool isSearchable)
    {
        Values = values;
        ReportedValueCount = reportedValueCount;
        IsSearchable = isSearchable;
    }

    public IReadOnlyList<ProviderFacetValue>? Values { get; }

    // How many values the provider says match, which may exceed the number carried.
    public int ReportedValueCount { get; }

    public bool IsSearchable { get; }

    public static ProviderFacetSearch NotReached { get; } = new(null, 0, true);

    public static ProviderFacetSearch NotSearchable { get; } = new(null, 0, false);

    public static ProviderFacetSearch Matched(
        IReadOnlyList<ProviderFacetValue> values, int reported) => new(values, reported, true);
}

/// <summary>One ordering a provider offers.</summary>
public sealed record ProviderSortOption(string Value, string Label);

/// <summary>What a provider is known to call one entity, or why it has no name for it.</summary>
/// <remarks>
/// A lookup that never reached the provider names no entity and states no absence. The two are held
/// apart so an implementation cannot answer one for the other. Two exact matches would leave the
/// choice to match order, so ambiguity is its own answer and counts as no identifier.
/// </remarks>
public sealed record ProviderIdentityLookup
{
    private ProviderIdentityLookup(string? providerEntityId, bool isAmbiguous, bool wasReached)
    {
        ProviderEntityId = providerEntityId;
        IsAmbiguous = isAmbiguous;
        WasReached = wasReached;
    }

    public string? ProviderEntityId { get; }

    public bool IsAmbiguous { get; }

    // The provider answered, whatever it answered.
    public bool WasReached { get; }

    public static ProviderIdentityLookup NotReached { get; } = new(null, false, false);

    public static ProviderIdentityLookup Unmatched { get; } = new(null, false, true);

    public static ProviderIdentityLookup Ambiguous { get; } = new(null, true, true);

    public static ProviderIdentityLookup Matched(string providerEntityId)
        => new(providerEntityId, false, true);
}

/// <summary>The metadata provider Cove is configured with, as this product reads it.</summary>
/// <remarks>
/// No member takes a caller-supplied path, verb or query string, so aiming the stored credential at
/// an address of someone's choosing is not expressible rather than being a value a validation step
/// has to refuse.
/// </remarks>
public interface IProviderCatalogue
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

    /// <summary>
    /// The values of the facet <paramref name="facetKey"/> names that match
    /// <paramref name="fragment"/>, for the <paramref name="kind"/> entity
    /// <paramref name="providerEntityId"/> names.
    /// </summary>
    /// <remarks>
    /// Asked of the provider, so a value the menu was never handed is reachable. Bounded to one
    /// page of values, with the provider's own count of the matches carried beside them. A facet
    /// this provider derives rather than lists answers that it cannot be searched, and the caller
    /// keeps narrowing the values it already holds.
    /// </remarks>
    Task<ProviderFacetSearch> SearchFacetValuesAsync(
        WhisparrEntityKind kind,
        string providerEntityId,
        string facetKey,
        string fragment,
        CancellationToken ct);
}
