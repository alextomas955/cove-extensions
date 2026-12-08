using System.Net;
using System.Text.Json;
using System.Text.Json.Nodes;
using Cove.Core.Interfaces;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Logging.Abstractions;
using WhisparrSync.Contracts;
using WhisparrSync.Options;
using WhisparrSync.Providers;
using WhisparrSync.Tests.TestSupport;

namespace WhisparrSync.Tests.Providers;

// The recorded page is one live read, not a document written to suit the reader.
// StashDB answers an authentication failure with 200 and an errors member, so the refusal cases
// answer a success status on purpose.
public sealed class StashDbCatalogueTests
{
    private const string FixtureName = "stashdb-2026-09-scene-page.json";
    private const string FacetFixtureName = "stashdb-2026-09-facet-menus.json";
    private const string ConfiguredSpelling = "https://stashdb.org/graphql";
    private const string SomeKey = "0e2e0e2e0e2e0e2e0e2e0e2e0e2e0e2e";

    private static CancellationToken TestCt => TestContext.Current.CancellationToken;

    [Fact]
    public async Task ASizeReadIsOneOutboundCall()
    {
        var (catalogue, handler) = CatalogueOver(RecordedPage());

        await catalogue.ReadCatalogueSizeAsync(StudioPage(), TestCt);

        Assert.Single(handler.Requests);
        Assert.Equal(HttpMethod.Post, handler.Requests[0].Method);
    }

    // A query string reaches a proxy log and a browser history. A header does not.
    [Fact]
    public async Task TheCredentialTravelsInTheHeaderAndNeverInTheAddress()
    {
        var (catalogue, handler) = CatalogueOver(RecordedPage());

        await catalogue.ReadCatalogueSizeAsync(StudioPage(), TestCt);

        Assert.DoesNotContain(SomeKey, handler.Targets[0], StringComparison.Ordinal);
        Assert.DoesNotContain("apikey=", handler.Targets[0], StringComparison.OrdinalIgnoreCase);
    }

    // Taken from the served array's length the size would read as forty scenes for every studio.
    [Fact]
    public async Task TheCatalogueSizeIsTheProvidersCountAndNotThePagesLength()
    {
        var (catalogue, _) = CatalogueOver(RecordedPage());

        var size = await catalogue.ReadCatalogueSizeAsync(StudioPage(), TestCt);

        var served = JsonDocument.Parse(ProbeFixtures.Read(FixtureName))
            .RootElement.GetProperty("response")
            .GetProperty("queryScenes");

        Assert.Equal(served.GetProperty("count").GetInt32(), size);
        Assert.NotEqual(served.GetProperty("scenes").GetArrayLength(), size);
    }

    // No size rather than zero, which reads as a catalogue that lists nothing. A refusal is the
    // provider's own answer, so a second attempt collects the same one.
    [Fact]
    public async Task ASizeReadOverARefusedCredentialAnswersNoSizeAndIsSentOnce()
    {
        var (catalogue, handler) = CatalogueAnswering((HttpStatusCode.Unauthorized, "{}"));

        Assert.Null(await catalogue.ReadCatalogueSizeAsync(StudioPage(), TestCt));
        Assert.Single(handler.Requests);
    }

    [Fact]
    public async Task ASizeReadOverARefusalInsideASuccessStatusAnswersNoSizeAndIsSentOnce()
    {
        var (catalogue, handler) = CatalogueAnswering(
            (HttpStatusCode.OK, """{"errors":[{"message":"not authorized"}],"data":null}"""));

        Assert.Null(await catalogue.ReadCatalogueSizeAsync(StudioPage(), TestCt));
        Assert.Single(handler.Requests);
    }

    // A rate limit and a gateway failure are passing, so each takes a second attempt.
    [Theory]
    [InlineData(HttpStatusCode.TooManyRequests)]
    [InlineData(HttpStatusCode.RequestTimeout)]
    [InlineData(HttpStatusCode.BadGateway)]
    [InlineData(HttpStatusCode.ServiceUnavailable)]
    public async Task ASizeReadOverAPassingFailureIsSentTwice(HttpStatusCode status)
    {
        var (catalogue, handler) = CatalogueAnswering((status, "{}"));

        Assert.Null(await catalogue.ReadCatalogueSizeAsync(StudioPage(), TestCt));
        Assert.Equal(2, handler.Requests.Count);
    }

    [Theory]
    [InlineData(HttpStatusCode.Unauthorized)]
    [InlineData(HttpStatusCode.Forbidden)]
    [InlineData(HttpStatusCode.NotFound)]
    public async Task ASizeReadOverAStatedStatusIsSentOnce(HttpStatusCode status)
    {
        var (catalogue, handler) = CatalogueAnswering((status, "{}"));

        Assert.Null(await catalogue.ReadCatalogueSizeAsync(StudioPage(), TestCt));
        Assert.Single(handler.Requests);
    }

    [Fact]
    public async Task ASizeReadOverADroppedConnectionAnswersNoSize()
    {
        var (catalogue, _) = CatalogueOver(
            BodyRecordingHandler.AnsweringWithABodyThatStopsPartWay());

        Assert.Null(await catalogue.ReadCatalogueSizeAsync(StudioPage(), TestCt));
    }

    // One line per attempt a dropped connection cost, so a provider that cannot be reached is told
    // apart from one that answered an empty catalogue.
    [Fact]
    public async Task ADroppedConnectionEmitsOneLinePerAttempt()
    {
        var log = new CapturingLogger<StashDbCatalogueTests>();
        var (catalogue, handler) = CatalogueOver(
            BodyRecordingHandler.AnsweringWithABodyThatStopsPartWay(), log);

        await catalogue.ReadCatalogueSizeAsync(StudioPage(), TestCt);

        Assert.Equal(2, handler.Requests.Count);
        Assert.Equal([2140, 2140], log.Entries.Select(entry => entry.EventId));
    }

    [Fact]
    public async Task AnAnswerThatIsNotJsonEmitsOneLinePerAttempt()
    {
        var log = new CapturingLogger<StashDbCatalogueTests>();
        var (catalogue, handler) = CatalogueOver(
            BodyRecordingHandler.Answering(HttpStatusCode.OK, "not json"), log);

        await catalogue.ReadCatalogueSizeAsync(StudioPage(), TestCt);

        Assert.Equal(2, handler.Requests.Count);
        Assert.Equal([2141, 2141], log.Entries.Select(entry => entry.EventId));
    }

    [Fact]
    public async Task ASizeReadOverAnAnswerPastTheReadBoundAnswersNoSize()
    {
        var (catalogue, _) = CatalogueOver(BodyRecordingHandler.AnsweringPastTheReadBound());

        Assert.Null(await catalogue.ReadCatalogueSizeAsync(StudioPage(), TestCt));
    }

    [Fact]
    public async Task AnUnreadCountIsNullAndAnEmptyCatalogueIsZero()
    {
        var (empty, _) = CatalogueOver("""{"data":{"queryScenes":{"count":0,"scenes":[]}}}""");

        Assert.Equal(0, await empty.ReadCatalogueSizeAsync(StudioPage(), TestCt));
    }

    // StashDB attributes a parent studio's scenes to its children, so on a network the direct
    // spelling answers nothing.
    [Fact]
    public void TheSubStudioToggleChoosesBetweenTheTwoStudioSpellings()
    {
        var direct = StashDbCatalogue.ScopeFor(StudioPage());
        var withChildren = StashDbCatalogue.ScopeFor(
            StudioPage(
                new Dictionary<string, string>
                {
                    [StashDbCatalogue.IncludeSubStudiosKey] = "true",
                }));

        Assert.Null(direct["parentStudio"]);
        Assert.NotNull(direct["studios"]);
        Assert.Equal("INCLUDES", direct["studios"]!["modifier"]!.GetValue<string>());

        Assert.Equal("a-studio", withChildren["parentStudio"]!.GetValue<string>());
        Assert.Null(withChildren["studios"]);
    }

    // Both are non-null on the provider's own input type, so both are always sent.
    [Fact]
    public void TheSortAndTheDirectionAreAlwaysSent()
    {
        var scope = StashDbCatalogue.ScopeFor(StudioPage());

        Assert.Equal("DATE", scope["sort"]!.GetValue<string>());
        Assert.Equal("DESC", scope["direction"]!.GetValue<string>());
    }

    // Composed into the provider's query, a search narrows the whole catalogue rather than the page
    // that happened to load. The same holds for the facet cases below.
    [Fact]
    public void ATitleSearchIsComposedIntoTheProvidersOwnQuery()
    {
        var scope = StashDbCatalogue.ScopeFor(StudioPage(titleSearch: "pool"));

        Assert.Equal("pool", scope["title"]!.GetValue<string>());
    }

    [Fact]
    public void AFacetSelectionIsComposedIntoTheProvidersOwnQuery()
    {
        var chosen = StashDbCatalogue.ScopeFor(
            StudioPage(
                new Dictionary<string, string>
                {
                    [StashDbCatalogue.PerformerFacetKey] = "a-performer",
                }));

        Assert.Equal(
            "a-performer",
            chosen[StashDbCatalogue.PerformerFacetKey]!["value"]![0]!.GetValue<string>());
        Assert.Null(StashDbCatalogue.ScopeFor(StudioPage())[StashDbCatalogue.PerformerFacetKey]);
    }

    // Added beside the studio scope rather than replacing it, the selection would widen the read.
    [Fact]
    public void AChosenSubStudioReplacesTheStudioScope()
    {
        var chosen = StashDbCatalogue.ScopeFor(
            StudioPage(
                new Dictionary<string, string>
                {
                    [StashDbCatalogue.IncludeSubStudiosKey] = "true",
                    [StashDbCatalogue.SubStudioFacetKey] = "a-child",
                }));

        Assert.Null(chosen["parentStudio"]);
        Assert.Equal(
            "a-child", chosen[StashDbCatalogue.SubStudioFacetKey]!["value"]![0]!.GetValue<string>());
    }

    [Fact]
    public void AChosenOrderingReachesBothOfTheProvidersFields()
    {
        var scope = StashDbCatalogue.ScopeFor(StudioPage(sort: "TITLE:ASC"));

        Assert.Equal("TITLE", scope["sort"]!.GetValue<string>());
        Assert.Equal("ASC", scope["direction"]!.GetValue<string>());
    }

    [Fact]
    public void AnOrderingTheProviderDidNotIssueFallsBackToTheDefault()
    {
        var scope = StashDbCatalogue.ScopeFor(StudioPage(sort: "not-an-ordering"));

        Assert.Equal("DATE", scope["sort"]!.GetValue<string>());
        Assert.Equal("DESC", scope["direction"]!.GetValue<string>());
    }

    // The fragment travels on the query the menu is filled from, so a value the menu never carried
    // is still found.
    [Fact]
    public async Task AFragmentTravelsAsTheProvidersOwnNameCriterion()
    {
        var (catalogue, handler) = CatalogueOver(Facet("tags"));

        var answer = await catalogue.SearchFacetValuesAsync(
            WhisparrEntityKind.Studio, "a-studio", StashDbCatalogue.TagFacetKey, "ana", TestCt);

        Assert.True(answer.IsSearchable);
        Assert.NotEmpty(answer.Values!);
        Assert.True(answer.ReportedValueCount > answer.Values!.Count);

        var input = JsonNode.Parse(handler.Requests[0].Body)!["variables"]!["input"]!;
        Assert.Equal("ana", input["name"]!.GetValue<string>());
        Assert.Equal(StashDbCatalogue.FacetPageSize, input["per_page"]!.GetValue<int>());

        // StashDB was measured ignoring its alias criterion, so a filter sent under that name is
        // dropped in silence.
        Assert.Null(input["alias"]);
    }

    // Reported as the same answer, a failed read would state that a value does not exist.
    [Fact]
    public async Task AMatchOfNothingAndAReadThatAnsweredNothingAreDifferentAnswers()
    {
        var (matched, _) = CatalogueOver(
            """{"data":{"queryTags":{"count":0,"tags":[]}}}""");
        var (refused, _) = CatalogueOver(
            """{"errors":[{"message":"invalid"}]}""");

        var none = await matched.SearchFacetValuesAsync(
            WhisparrEntityKind.Studio, "a-studio", StashDbCatalogue.TagFacetKey, "zz", TestCt);
        var unread = await refused.SearchFacetValuesAsync(
            WhisparrEntityKind.Studio, "a-studio", StashDbCatalogue.TagFacetKey, "zz", TestCt);

        Assert.Empty(none.Values!);
        Assert.Null(unread.Values);
        Assert.True(unread.IsSearchable);
    }

    [Theory]
    [InlineData(WhisparrEntityKind.Tag, StashDbCatalogue.TagFacetKey)]
    [InlineData(WhisparrEntityKind.Performer, StashDbCatalogue.PerformerFacetKey)]
    [InlineData(WhisparrEntityKind.Studio, ThePornDbCatalogue.YearKey)]
    public async Task AFacetThisPageIsOfferedNoMenuOfIsNotSearchable(
        WhisparrEntityKind kind, string facetKey)
    {
        var (catalogue, handler) = CatalogueOver(Facet("tags"));

        var answer = await catalogue.SearchFacetValuesAsync(kind, "an-entity", facetKey, "an", TestCt);

        Assert.False(answer.IsSearchable);
        Assert.Null(answer.Values);
        Assert.Empty(handler.Requests);
    }

    private static string Facet(string label)
        => JsonNode.Parse(ProbeFixtures.Read(FacetFixtureName))!["cases"]![label]!["response"]!
            .DeepClone()
            .ToJsonString();

    // The fixture wraps the response with its own provenance, so the client is answered the
    // response half alone.
    private static string RecordedPage()
    {
        var response = JsonNode.Parse(ProbeFixtures.Read(FixtureName))!["response"]!;
        return new JsonObject { ["data"] = response.DeepClone() }.ToJsonString();
    }

    private static ProviderCatalogueRequest StudioPage(
        IReadOnlyDictionary<string, string>? filters = null,
        string? titleSearch = null,
        string? sort = null)
        => new(
            WhisparrEntityKind.Studio,
            "a-studio",
            1,
            40,
            sort,
            titleSearch,
            filters ?? new Dictionary<string, string>());

    // Measured 2026-09-09: a real identifier under this path redirected to the sign-in page
    // carrying the same path back, so the route resolves.
    [Fact]
    public void ASceneIsAddressedOnTheSiteRatherThanWhereTheCatalogueIsRead()
    {
        var (catalogue, _) = CatalogueOver("{}");

        Assert.Equal(
            "https://stashdb.org/scenes/3ac7838f-0e3f-4f19-9d2b-7c1a5b9e2f10",
            catalogue.SceneAddress("3ac7838f-0e3f-4f19-9d2b-7c1a5b9e2f10"));
    }

    [Fact]
    public void AnIdentifierCannotWidenThePathItIsPlacedIn()
    {
        var (catalogue, _) = CatalogueOver("{}");

        Assert.Equal("https://stashdb.org/scenes/..%2Fusers", catalogue.SceneAddress("../users"));
    }

    private static (StashDbCatalogue Catalogue, BodyRecordingHandler Handler) CatalogueAnswering(
        params (HttpStatusCode Status, string Answer)[] answers)
        => CatalogueOver(BodyRecordingHandler.AnsweringInTurn(answers));

    private static (StashDbCatalogue Catalogue, BodyRecordingHandler Handler) CatalogueOver(
        string answer)
        => CatalogueOver(BodyRecordingHandler.Answering(HttpStatusCode.OK, answer));

    private static (StashDbCatalogue Catalogue, BodyRecordingHandler Handler) CatalogueOver(
        BodyRecordingHandler handler, ILogger? log = null)
    {
        var http = new HttpClient(handler) { BaseAddress = new Uri(ConfiguredSpelling) };

        var config = new CoveConfiguration();
        config.Scraping.MetadataServers.Add(
            new MetadataServerInstance
            {
                Endpoint = ConfiguredSpelling,
                ApiKey = SomeKey,
                Name = "stashdb",

                // Zero paces nothing, so no case waits on the limiter.
                MaxRequestsPerMinute = 0,
            });

        var catalogue = new StashDbCatalogue(
            http,
            new ProviderEndpointPort(config),
            new OptionsStore(new FakeStore()),
            new ProviderPacer(),
            log ?? NullLogger.Instance);

        return (catalogue, handler);
    }
}
