using Cove.Core.Auth;
using Microsoft.AspNetCore.Http.HttpResults;
using Microsoft.Extensions.Logging.Abstractions;
using WhisparrSync.Connection;
using WhisparrSync.Contracts;
using WhisparrSync.Identity;
using WhisparrSync.Missing;
using WhisparrSync.Options;
using WhisparrSync.Providers;
using WhisparrSync.Tests.TestSupport;
using WhisparrSync.Whisparr;

namespace WhisparrSync.Tests.Missing;

public sealed class MissingQueryBindingTests
{
    private const string ResolvedStudio = "a-studio";

    private static CancellationToken TestCt => TestContext.Current.CancellationToken;

    // The query string is what a shared link carries, so each value has to reach the page a reader
    // is served. The narrowing is applied over the instance's own list, so it is read off the cards
    // rather than off a request composed for a source.
    [Fact]
    public async Task ThePageNumberReachesThePageServed()
    {
        var view = await PlanOverAsync(Listing("a", "b", "c"), page: 2, perPage: 2);

        Assert.Equal(2, view.Page);
        Assert.Equal(["c"], view.Cards.Select(card => card.ProviderSceneId));
    }

    [Fact]
    public async Task TheSortValueReachesTheOrderingApplied()
    {
        var view = await PlanOverAsync(
            Listing(("later", "2024-01-01"), ("earlier", "2020-01-01")),
            sort: InstanceCatalogueLogic.OldestFirst);

        Assert.Equal(InstanceCatalogueLogic.OldestFirst, view.SortInForce);
        Assert.Equal(["earlier", "later"], view.Cards.Select(card => card.ProviderSceneId));
    }

    [Fact]
    public async Task TheTitleSearchNarrowsThePage()
    {
        var view = await PlanOverAsync(Listing("poolside", "kitchen"), q: "pool");

        Assert.Equal(["poolside"], view.Cards.Select(card => card.ProviderSceneId));
    }

    [Fact]
    public async Task AFacetSelectionNarrowsThePage()
    {
        var view = await PlanOverAsync(WithPerformers(), filters: "performer:mia");

        Assert.Equal(["hers"], view.Cards.Select(card => card.ProviderSceneId));
    }

    // Each segment is what the browser's encodeURIComponent writes for the key and for the value.
    [Theory]
    [InlineData("year:2024", "year", "2024")]
    [InlineData("studio:a%2Cb", "studio", "a,b")]
    [InlineData("tag:a%3Ab", "tag", "a:b")]
    public void AValueCarryingASeparatorIsReadFromTheBrowsersEncoding(
        string written, string key, string value)
    {
        Assert.Equal(value, MissingFilterForm.Read(written)[key]);
    }

    [Fact]
    public async Task AFacetTheCatalogueCarriesNoValueForNarrowsToNothing()
    {
        var view = await PlanOverAsync(WithPerformers(), filters: "performer:nobody");

        Assert.Empty(view.Cards);
        Assert.Equal(0, view.CatalogueSize);
    }

    [Fact]
    public async Task TheAnswerCarriesTheMenusTheScenesFillAndTheSortsOffered()
    {
        var view = await PlanOverAsync(WithPerformers());

        var menu = Assert.Single(view.Facets);
        Assert.Equal("performer", menu.Key);
        Assert.Equal("mia", Assert.Single(menu.Values).Value);
        Assert.Equal(
            [.. InstanceCatalogueLogic.Sorts.Select(sort => sort.Value)],
            view.Sorts.Select(sort => sort.Value));
    }

    [Fact]
    public async Task ACatalogueCarryingNoFacetValueAnswersAnEmptyList()
    {
        var view = await PlanOverAsync(Listing("a"));

        Assert.Empty(view.Facets);
    }

    [Theory]
    [InlineData(41)]
    [InlineData(1000)]
    public async Task APageSizeAboveTheBoundIsRefused(int perPage)
    {
        var answered = await WhisparrSync.ReadMissingPageAsync(
            new EntityRoute("studio", 7),
            new MissingNarrowing(1, perPage, null, null, null, null, null),
            FakePrincipalAccessor.WithPermissions(Permissions.VideosRead),
            WhisparrOver(new RecordingWhisparrClient()),
            new ProviderEndpointPort(null),
            PlannerOver(new RecordingCatalogue()),
            TestCt);

        Assert.IsType<BadRequest>(answered.Result);
    }

    [Theory]
    [InlineData(0)]
    [InlineData(-1)]
    public async Task APageBelowOneIsRefused(int page)
    {
        var answered = await WhisparrSync.ReadMissingPageAsync(
            new EntityRoute("studio", 7),
            new MissingNarrowing(page, 40, null, null, null, null, null),
            FakePrincipalAccessor.WithPermissions(Permissions.VideosRead),
            WhisparrOver(new RecordingWhisparrClient()),
            new ProviderEndpointPort(null),
            PlannerOver(new RecordingCatalogue()),
            TestCt);

        Assert.IsType<BadRequest>(answered.Result);
    }

    // The bundle a handler reaches the instance through, over a client a case supplies.
    private static WhisparrAccess WhisparrOver(IWhisparrClient client)
        => new(
            new OptionsStore(new FakeStore(), NullLogger.Instance),
            ExtensionTables.HoldingTheTestInstance(),
            TestWhisparrClient.SourceOf(client),
            new MetadataSourcePort(NullLogger<MetadataSourcePort>.Instance),
            NullLogger.Instance);

    private static RecordingWhisparrClient Listing(params string[] ids)
        => new RecordingWhisparrClient().Listing(ResolvedStudio, ids);

    private static RecordingWhisparrClient Listing(params (string Id, string Date)[] dated)
        => new RecordingWhisparrClient().Listing(
            ResolvedStudio,
            [.. dated.Select(scene => RecordingWhisparrClient.CatalogueScene(scene.Id, date: scene.Date))]);

    // One scene a performer is named on and one they are not, so a facet narrowing is observable.
    private static RecordingWhisparrClient WithPerformers()
        => new RecordingWhisparrClient().Listing(
            ResolvedStudio,
        [
            new WhisparrCatalogueScene(
                "hers",
                "hers",
                null,
                null,
                null,
                null,
                [new WhisparrCataloguePerformer("mia", "Mia", null)],
                [],
                Monitored: false,
                HasFile: false,
                InstanceSceneId: 0),
            RecordingWhisparrClient.CatalogueScene("theirs"),
        ]);

    // The planner is driven directly rather than through the route, because the route resolves a
    // connection from stored options and the claim here is about what the query string becomes.
    private static async Task<MissingPageView> PlanOverAsync(
        RecordingWhisparrClient instance,
        int page = 1,
        int perPage = 40,
        string? sort = null,
        string? q = null,
        string? filters = null)
    {
        var catalogue = new RecordingCatalogue();
        var request = new MissingPageRequest(
            WhisparrEntityKind.Studio,
            7,
            page,
            perPage,
            sort,
            q,
            MissingFilterForm.Read(filters),
            MenusAlreadyHeld: false);

        var context = new MissingPageContext(
            new WhisparrBinding(new Uri("http://whisparr.invalid:6969"), "0e2e0e2e0e2e0e2e"),
            MetadataSource.StashDb,
            new ResolvedProvider("https://stashdb.org/graphql", "a-key", 240),
            instance);

        return await PlannerOver(catalogue).PlanAsync(request, context, NullLogger.Instance, TestCt);
    }

    private static MissingPagePlanner PlannerOver(RecordingCatalogue catalogue)
        => new(
            new MissingIdentityResolver(
                new StubEntityIdentities(ResolvedStudio),
                TestProviderCatalogues.Naming(catalogue),
                new StubEntityNames()),
            TestProviderCatalogues.Naming(catalogue),
            new RecordingOwnedScenes(),
            new InstanceCatalogueCache(TimeProvider.System));

    private sealed class RecordingCatalogue : IProviderCatalogue
    {
        public string? SceneAddress(string providerSceneId) => null;

        public string ProviderName => "StashDB";

        public Task<int?> ReadCatalogueSizeAsync(
            ProviderCatalogueRequest request, CancellationToken ct)
        {
            return Task.FromResult<int?>(0);
        }

        public Task<ProviderIdentityLookup> LookUpByNameAsync(
            WhisparrEntityKind kind,
            string name,
            IReadOnlyList<string> aliases,
            CancellationToken ct)
            => Task.FromResult(ProviderIdentityLookup.Unmatched);
    }
}
