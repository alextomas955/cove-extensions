using WhisparrSync.Contracts;
using WhisparrSync.Identity;
using WhisparrSync.Missing;
using WhisparrSync.Monitoring;
using WhisparrSync.Providers;
using WhisparrSync.Whisparr;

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

    public VideosWithoutSourceId WithoutSourceId { get; init; } = new(0, 0);

    public Task<IReadOnlySet<string>> ReadOwnedAsync(
        string identityEndpoint, IReadOnlyList<string> providerSceneIds, CancellationToken ct)
    {
        Asked.Add([.. providerSceneIds]);

        return Task.FromResult<IReadOnlySet<string>>(
            providerSceneIds.Where(_owned.Contains).ToHashSet(StringComparer.Ordinal));
    }

    public Task<VideosWithoutSourceId> CountWithoutSourceIdAsync(
        WhisparrEntityKind kind, int coveId, string identityEndpoint, CancellationToken ct)
        => Task.FromResult(WithoutSourceId);
}

// The planner over stubs, wired as the container wires it: one naming source shared by the resolver
// and the planner, and a fresh instance catalogue cache. The instance a page reads travels in the
// context, so it is not named here.
internal static class MissingPlanning
{
    // The identifier a stubbed entity resolves to unless a case names another.
    public const string ListedEntity = "a-studio";

    public static MissingPagePlanner PlannerOver(
        IProviderCatalogue? catalogue = null,
        IOwnedScenePort? owned = null,
        string? identity = ListedEntity,
        IEntityNamePort? names = null)
    {
        var source = TestProviderCatalogues.Naming(catalogue ?? new StubProviderCatalogue());
        var resolver = new MissingIdentityResolver(
            new StubEntityIdentities(identity), source, names ?? new StubEntityNames());

        return new MissingPagePlanner(
            resolver, source, owned ?? new RecordingOwnedScenes(), new InstanceCatalogueCache(TimeProvider.System));
    }

    public static MissingPageRequest Request(
        WhisparrEntityKind kind = WhisparrEntityKind.Studio, int perPage = 40, bool menusAlreadyHeld = false)
        => new(
            kind,
            7,
            Page: 1,
            PerPage: perPage,
            Sort: null,
            TitleSearch: null,
            Filters: new Dictionary<string, string>(),
            MenusAlreadyHeld: menusAlreadyHeld);

    // The absence is named rather than passed as null, so a case asking for no provider cannot
    // silently get the default one.
    public static MissingPageContext Context(
        IWhisparrClient instance,
        bool withProvider = true,
        string address = "http://whisparr.invalid:6969")
        => new(
            new WhisparrBinding(new Uri(address), "0e2e0e2e0e2e0e2e0e2e0e2e0e2e0e2e"),
            MetadataSource.StashDb,
            withProvider ? new ResolvedProvider("https://stashdb.org/graphql", "a-key", 240) : null,
            instance,
            new Uri(address));
}
