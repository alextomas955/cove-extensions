using System.Net;
using System.Text.Json;
using System.Text.Json.Nodes;
using Cove.Core.Interfaces;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Logging.Abstractions;
using WhisparrSync.Contracts;
using WhisparrSync.Identity;
using WhisparrSync.Options;
using WhisparrSync.Providers;
using WhisparrSync.Tests.TestSupport;
using WhisparrSync.Whisparr;

namespace WhisparrSync.Tests.Providers;

// Every page here is a recording of a live read. The client reads the provider's own total, and a
// document written to suit the client would agree with whatever it did.
// ThePornDB refuses a malformed request with a status outside the success range and a body naming
// the field, so the refusal cases answer both.
public sealed class ThePornDbCatalogueTests
{
    private const string PageFixture = "theporndb-2026-09-scenes-page.json";
    private const string CeilingFixture = "theporndb-2026-09-scenes-at-ceiling.json";
    private const string VersionFixture = "theporndb-2026-09-openapi-version.json";
    private const string LookupFixture = "theporndb-2026-09-name-lookups.json";

    private const string ConfiguredSpelling = "https://theporndb.net/graphql";
    private const string SomeKey = "0e2e0e2e0e2e0e2e0e2e0e2e0e2e0e2e";
    private const string StudioUuid = "e3b61b3e-0c20-4bea-9441-b88430ed6317";
    private const string SceneUuid = "2846feb8-f7da-4312-a3a7-a32d32d3b865";

    private static CancellationToken TestCt => TestContext.Current.CancellationToken;

    // The provider's document revision moves often, so every page has to come from the same one.
    [Fact]
    public void TheRecordedPagesWereTakenAgainstTheRecordedDocumentRevision()
    {
        var declared = JsonDocument.Parse(ProbeFixtures.Read(VersionFixture))
            .RootElement.GetProperty("documentVersion")
            .GetString();

        foreach (var fixture in (string[])[PageFixture, CeilingFixture])
        {
            Assert.Equal(
                declared,
                JsonDocument.Parse(ProbeFixtures.Read(fixture))
                    .RootElement.GetProperty("documentVersion")
                    .GetString());
        }
    }

    // ThePornDB refuses a page larger than its own maximum, which reads as a catalogue that could
    // not be reached.
    [Fact]
    public async Task NoComposedRequestAsksForMoreThanTheProvidersLargestPage()
    {
        var (catalogue, handler) = CatalogueOver(Recorded(PageFixture));

        await catalogue.ReadCatalogueSizeAsync(TagPage(perPage: 500), TestCt);

        Assert.Contains(
            $"per_page={ThePornDbCatalogue.MaxPerPage}", handler.Targets[0], StringComparison.Ordinal);
        Assert.DoesNotContain("per_page=500", handler.Targets[0], StringComparison.Ordinal);
    }

    // ThePornDB's scene route refuses the uuid Cove stores, so one read converts it to a number.
    // A uuid reaching that route is an unreachable catalogue rather than an error a reader sees.
    [Fact]
    public async Task AStudioUuidIsResolvedOnceAndTheSceneRouteCarriesTheNumericIdentifier()
    {
        var (catalogue, handler) = CatalogueOver(RecordedSite(), Recorded(PageFixture));

        await catalogue.ReadCatalogueSizeAsync(StudioPage(), TestCt);

        Assert.Equal(2, handler.Targets.Count);
        Assert.Equal($"/sites/{StudioUuid}", handler.Targets[0]);
        Assert.Contains("site_id=92", handler.Targets[1], StringComparison.Ordinal);
        Assert.DoesNotContain(StudioUuid, handler.Targets[1], StringComparison.Ordinal);
    }

    // Taken from the served array's length the size would read as one page for every catalogue.
    [Fact]
    public async Task TheCatalogueSizeIsTheProvidersTotalAndNotThePagesLength()
    {
        var served = Response(PageFixture);
        var (catalogue, _) = CatalogueOver(served.ToJsonString());

        var size = await catalogue.ReadCatalogueSizeAsync(
            StudioPage(providerEntityId: "92"), TestCt);

        Assert.Equal(served["meta"]!["total"]!.GetValue<int>(), size);
        Assert.NotEqual(served["data"]!.AsArray().Count, size);
    }

    [Fact]
    public async Task ARefusalIsNotReadAsAnEmptyCatalogue()
    {
        var (catalogue, _) = CatalogueOver(
            HttpStatusCode.UnprocessableEntity,
            """{"message":"The year field must be a number.","errors":{"year":["The year field must be a number."]}}""");

        Assert.Null(await catalogue.ReadCatalogueSizeAsync(TagPage(), TestCt));
    }

    // No size rather than zero, which reads as a catalogue that lists nothing. A tag already
    // carries the number the scene route takes, so the size costs one read and the request count
    // means something.
    [Fact]
    public async Task ASizeReadOverARefusedCredentialAnswersNoSizeAndIsSentOnce()
    {
        var (catalogue, handler) = CatalogueOver(HttpStatusCode.Unauthorized, "{}");

        Assert.Null(await catalogue.ReadCatalogueSizeAsync(TagPage(), TestCt));
        Assert.Single(handler.Requests);
    }

    // ThePornDB serves its message member inside a success status as well as outside one.
    [Fact]
    public async Task ASizeReadOverARefusalInsideASuccessStatusAnswersNoSizeAndIsSentOnce()
    {
        var (catalogue, handler) = CatalogueOver(
            HttpStatusCode.OK, """{"message":"Unauthenticated."}""");

        Assert.Null(await catalogue.ReadCatalogueSizeAsync(TagPage(), TestCt));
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
        var (catalogue, handler) = CatalogueOver(status, "{}");

        Assert.Null(await catalogue.ReadCatalogueSizeAsync(TagPage(), TestCt));
        Assert.Equal(2, handler.Requests.Count);
    }

    [Theory]
    [InlineData(HttpStatusCode.Unauthorized)]
    [InlineData(HttpStatusCode.Forbidden)]
    [InlineData(HttpStatusCode.NotFound)]
    public async Task ASizeReadOverAStatedStatusIsSentOnce(HttpStatusCode status)
    {
        var (catalogue, handler) = CatalogueOver(status, "{}");

        Assert.Null(await catalogue.ReadCatalogueSizeAsync(TagPage(), TestCt));
        Assert.Single(handler.Requests);
    }

    [Fact]
    public async Task ASizeReadOverADroppedConnectionAnswersNoSize()
    {
        var (catalogue, _) = CatalogueOver(
            BodyRecordingHandler.AnsweringWithABodyThatStopsPartWay());

        Assert.Null(await catalogue.ReadCatalogueSizeAsync(TagPage(), TestCt));
    }

    // One line per attempt a dropped connection cost, so a provider that cannot be reached is told
    // apart from one that answered an empty catalogue.
    [Fact]
    public async Task ADroppedConnectionEmitsOneLinePerAttempt()
    {
        var log = new CapturingLogger<ThePornDbCatalogueTests>();
        var (catalogue, handler) = CatalogueOver(
            BodyRecordingHandler.AnsweringWithABodyThatStopsPartWay(), log);

        await catalogue.ReadCatalogueSizeAsync(TagPage(), TestCt);

        Assert.Equal(2, handler.Requests.Count);
        Assert.Equal([2140, 2140], log.Entries.Select(entry => entry.EventId));
    }

    [Fact]
    public async Task AnAnswerThatIsNotJsonEmitsOneLinePerAttempt()
    {
        var log = new CapturingLogger<ThePornDbCatalogueTests>();
        var (catalogue, handler) = CatalogueOver(
            BodyRecordingHandler.Answering(HttpStatusCode.OK, "not json"), log);

        await catalogue.ReadCatalogueSizeAsync(TagPage(), TestCt);

        Assert.Equal(2, handler.Requests.Count);
        Assert.Equal([2141, 2141], log.Entries.Select(entry => entry.EventId));
    }

    [Fact]
    public async Task ASizeReadOverAnAnswerPastTheReadBoundAnswersNoSize()
    {
        var (catalogue, _) = CatalogueOver(BodyRecordingHandler.AnsweringPastTheReadBound());

        Assert.Null(await catalogue.ReadCatalogueSizeAsync(TagPage(), TestCt));
    }

    // The catalogue is read from the API address while ownership is matched on the configured
    // spelling. Keyed on the API address, an ownership match would find no stored row and every
    // scene in the library would read as missing. The registrable-domain comparison does not
    // separate the two addresses, so the assertion is on the value the identity carries.
    [Fact]
    public async Task TheApiAddressNeverStandsInForTheIdentitySpelling()
    {
        var (catalogue, handler) = CatalogueOver(Recorded(PageFixture));
        var identity = new ProviderEndpointPort(Configured())
            .Resolve(MetadataSource.ThePornDb, new MetadataProviderEndpoints())!;

        await catalogue.ReadCatalogueSizeAsync(TagPage(), TestCt);

        Assert.Equal(ConfiguredSpelling, identity.IdentityEndpoint);
        Assert.NotEqual(ProviderApiBase.ThePornDb, identity.IdentityEndpoint);
        Assert.True(
            EndpointMatchGuard.SameSource(ProviderApiBase.ThePornDb, identity.IdentityEndpoint));
        Assert.StartsWith("/scenes", handler.Targets[0], StringComparison.Ordinal);
    }

    // A query string reaches a proxy log and a browser history. A header does not.
    [Fact]
    public async Task TheCredentialTravelsInTheHeaderAndNeverInTheAddress()
    {
        var (catalogue, handler) = CatalogueOver(Recorded(PageFixture));

        await catalogue.ReadCatalogueSizeAsync(TagPage(), TestCt);

        Assert.DoesNotContain(SomeKey, handler.Targets[0], StringComparison.Ordinal);
        Assert.DoesNotContain("api_key=", handler.Targets[0], StringComparison.OrdinalIgnoreCase);
    }

    // A tag has no route with an identifier segment, so its number travels in the parameter key.
    [Fact]
    public async Task ATagCatalogueCarriesTheProvidersNumericIdentifier()
    {
        var (catalogue, handler) = CatalogueOver(Recorded(CeilingFixture));

        await catalogue.ReadCatalogueSizeAsync(TagPage(), TestCt);

        Assert.Single(handler.Targets);
        Assert.Contains("tags%5B70%5D=70", handler.Targets[0], StringComparison.Ordinal);
    }

    // The fragment reaches the provider's own search parameter, so a value the menu never carried
    // is still found.
    [Fact]
    public async Task ATagFragmentReachesTheProvidersOwnSearchParameter()
    {
        var (catalogue, handler) = CatalogueOver(BoundedTagsMenuAnswer);

        var answer = await catalogue.SearchFacetValuesAsync(
            WhisparrEntityKind.Studio, "92", ThePornDbCatalogue.TagFacetKey, "ana", TestCt);

        Assert.True(answer.IsSearchable);
        Assert.Equal(["70", "71"], answer.Values?.Select(value => value.Value));
        Assert.Equal(400, answer.ReportedValueCount);
        Assert.StartsWith("/tags", handler.Targets[0], StringComparison.Ordinal);
        Assert.Contains("q=ana", handler.Targets[0], StringComparison.Ordinal);

        // The route serves thirty rows a page and declares no page size, so none is named.
        Assert.DoesNotContain("per_page=", handler.Targets[0], StringComparison.Ordinal);
    }

    // Reported as the same answer, a failed read would state that a value does not exist.
    [Fact]
    public async Task AMatchOfNothingAndAReadThatAnsweredNothingAreDifferentAnswers()
    {
        var (matched, _) = CatalogueOver("""{"data":[],"meta":{"total":0}}""");
        var (refused, _) = CatalogueOver(HttpStatusCode.InternalServerError, "{}");

        var none = await matched.SearchFacetValuesAsync(
            WhisparrEntityKind.Studio, "92", ThePornDbCatalogue.TagFacetKey, "zz", TestCt);
        var unread = await refused.SearchFacetValuesAsync(
            WhisparrEntityKind.Studio, "92", ThePornDbCatalogue.TagFacetKey, "zz", TestCt);

        Assert.Empty(none.Values!);
        Assert.Null(unread.Values);
        Assert.True(unread.IsSearchable);
    }

    // A year is a parameter the provider takes, not a value list it serves.
    [Fact]
    public async Task AYearAnswersThatItCannotBeSearched()
    {
        var (catalogue, handler) = CatalogueOver(TagsMenuAnswer);

        var answer = await catalogue.SearchFacetValuesAsync(
            WhisparrEntityKind.Studio, "92", ThePornDbCatalogue.YearKey, "201", TestCt);

        Assert.False(answer.IsSearchable);
        Assert.Null(answer.Values);
        Assert.Empty(handler.Requests);
    }

    [Fact]
    public async Task ASearchCarriesAtMostOneBoundedSetOfValues()
    {
        var rows = string.Join(
            ',',
            Enumerable.Range(1, ThePornDbCatalogue.FacetPageSize + 5)
                .Select(at => $"{{\"id\":{at},\"name\":\"Tag {at}\"}}"));
        var (catalogue, _) = CatalogueOver(
            $"{{\"data\":[{rows}],\"meta\":{{\"total\":34}}}}");

        var answer = await catalogue.SearchFacetValuesAsync(
            WhisparrEntityKind.Studio, "92", ThePornDbCatalogue.TagFacetKey, "tag", TestCt);

        Assert.Equal(ThePornDbCatalogue.FacetPageSize, answer.Values?.Count);
        Assert.Equal(34, answer.ReportedValueCount);
    }

    [Fact]
    public async Task TheYearReachesTheProvidersOwnParameter()
    {
        var (catalogue, handler) = CatalogueOver(Recorded(CeilingFixture));

        await catalogue.ReadCatalogueSizeAsync(
            TagPage(
                filters: new Dictionary<string, string> { [ThePornDbCatalogue.YearKey] = "2015" }),
            TestCt);

        Assert.Contains("year=2015", handler.Targets[0], StringComparison.Ordinal);

        var (without, plain) = CatalogueOver(Recorded(CeilingFixture));
        await without.ReadCatalogueSizeAsync(TagPage(), TestCt);
        Assert.DoesNotContain("year=", plain.Targets[0], StringComparison.Ordinal);
    }

    // A second registration would be shadowed rather than failing, leaving dead wiring a reader
    // takes for the live path.
    [Fact]
    public void TheSeamIsRegisteredExactlyOnce()
    {
        var services = new ServiceCollection();

        services.AddMissingProviders();

        Assert.Single(
            services,
            registration => registration.ServiceType == typeof(ProviderCatalogueSource));
    }

    // Every other case answers from a recording, so this is the only one that reports a parameter
    // the provider stopped accepting. It is skipped where no credential is present.
    [Fact]
    public async Task ALiveStudioCatalogueIsSizedWhereACredentialIsPresent()
    {
        var key = Environment.GetEnvironmentVariable("THEPORNDB_API_KEY");
        Assert.SkipWhen(
            string.IsNullOrWhiteSpace(key), "no ThePornDB credential is present on this machine");

        var catalogue = new ThePornDbCatalogue(
            new HttpClient { Timeout = WhisparrTransport.RequestTimeout },
            new ProviderEndpointPort(Configured(key!)),
            new OptionsStore(new FakeStore()),
            new ProviderPacer(),
            NullLogger.Instance);

        Assert.True(await catalogue.ReadCatalogueSizeAsync(StudioPage(), TestCt) > 0);
    }

    private const string TagsMenuAnswer = """{"data":[{"id":70,"name":"Anal"}],"meta":{"total":1}}""";

    // A tags page the provider reports far more values for than it served.
    private const string BoundedTagsMenuAnswer =
        """{"data":[{"id":70,"name":"Anal"},{"id":71,"name":"Solo"}],"meta":{"total":400}}""";

    private static JsonObject Response(string fixture)
        => JsonNode.Parse(ProbeFixtures.Read(fixture))!["response"]!.DeepClone().AsObject();

    private static string Recorded(string fixture) => Response(fixture).ToJsonString();

    private static string RecordedSite()
        => JsonNode.Parse(ProbeFixtures.Read(LookupFixture))!["cases"]!["siteByUuid"]!["response"]!
            .DeepClone()
            .ToJsonString();

    private static ProviderCatalogueRequest TagPage(
        int perPage = 40, IReadOnlyDictionary<string, string>? filters = null)
        => new(
            WhisparrEntityKind.Tag,
            "70",
            1,
            perPage,
            null,
            null,
            filters ?? new Dictionary<string, string>());

    private static ProviderCatalogueRequest StudioPage(string providerEntityId = StudioUuid)
        => new(
            WhisparrEntityKind.Studio,
            providerEntityId,
            1,
            40,
            null,
            null,
            new Dictionary<string, string>());

    private static CoveConfiguration Configured(string key = SomeKey)
    {
        var config = new CoveConfiguration();
        config.Scraping.MetadataServers.Add(
            new MetadataServerInstance
            {
                Endpoint = ConfiguredSpelling,
                ApiKey = key,
                Name = "ThePornDB",

                // Zero paces nothing, so no case waits on the limiter.
                MaxRequestsPerMinute = 0,
            });

        return config;
    }

    // The picture fields and the status are the whole subject of these, so the answers are written
    // here rather than taken from a recording of one scene that happens to carry every field.
    // `background` is 16:9 and `poster` is 2:3, and the card's tile is 16:9, so the poster loses
    // most of its height to the crop.
    [Fact]
    public async Task ASceneCarryingEveryPictureIsCoveredByTheWidescreenOne()
    {
        var (catalogue, _) = CatalogueOver(
            HttpStatusCode.OK,
            """
            {"data":{"poster":"https://a.source.invalid/poster.jpg",
            "image":"https://a.source.invalid/image.jpg",
            "background":{"medium":"https://a.source.invalid/background.jpg"}}}
            """);

        Assert.Equal(
            "https://a.source.invalid/background.jpg",
            await catalogue.ReadSceneCoverAsync(SceneUuid, TestCt));
    }

    // The widest variant a card can use. A larger one costs a reader bytes the tile cannot show.
    [Fact]
    public async Task TheWidescreenPictureIsTakenAtTheSizeNearestTheCard()
    {
        var (catalogue, _) = CatalogueOver(
            HttpStatusCode.OK,
            """
            {"data":{"background":{"small":"https://a.source.invalid/s.jpg",
            "medium":"https://a.source.invalid/m.jpg",
            "large":"https://a.source.invalid/l.jpg",
            "full":"https://a.source.invalid/f.jpg"}}}
            """);

        Assert.Equal(
            "https://a.source.invalid/m.jpg",
            await catalogue.ReadSceneCoverAsync(SceneUuid, TestCt));
    }

    // The studio's own address, which some studios refuse, so it is never preferred to the poster.
    [Fact]
    public async Task ASceneCarryingNoWidescreenPictureFallsBackToItsPoster()
    {
        var (catalogue, _) = CatalogueOver(
            HttpStatusCode.OK,
            """
            {"data":{"poster":"https://a.source.invalid/poster.jpg",
            "image":"https://a.source.invalid/image.jpg"}}
            """);

        Assert.Equal(
            "https://a.source.invalid/poster.jpg",
            await catalogue.ReadSceneCoverAsync(SceneUuid, TestCt));
    }

    [Fact]
    public async Task ACoverIsReadOffTheSceneRouteAddressedByTheStoredIdentifier()
    {
        var (catalogue, handler) = CatalogueOver(
            HttpStatusCode.OK, """{"data":{"poster":"https://a.source.invalid/poster.jpg"}}""");

        await catalogue.ReadSceneCoverAsync(SceneUuid, TestCt);

        Assert.EndsWith($"/scenes/{SceneUuid}", handler.Targets[0], StringComparison.Ordinal);
    }

    [Fact]
    public async Task ASceneTheProviderRefusedToServeIsCoveredByNothing()
    {
        var (catalogue, _) = CatalogueOver(
            HttpStatusCode.NotFound,
            """{"data":{"poster":"https://a.source.invalid/poster.jpg"}}""");

        Assert.Null(await catalogue.ReadSceneCoverAsync(SceneUuid, TestCt));
    }

    // A signed-in reader following this path is shown the scene. The whole site is behind a
    // sign-in, so a signed-out one is sent to the sign-in page instead.
    [Fact]
    public void ASceneIsAddressedOnTheSiteRatherThanWhereTheCatalogueIsRead()
    {
        var (catalogue, _) = CatalogueOver(HttpStatusCode.OK, "{}");

        Assert.Equal(
            "https://theporndb.net/movies/2846feb8-f7da-4312-a3a7-a32d32d3b865",
            catalogue.SceneAddress("2846feb8-f7da-4312-a3a7-a32d32d3b865"));
    }

    [Fact]
    public void AnIdentifierCannotWidenThePathItIsPlacedIn()
    {
        var (catalogue, _) = CatalogueOver(HttpStatusCode.OK, "{}");

        Assert.Equal("https://theporndb.net/movies/..%2Fusers", catalogue.SceneAddress("../users"));
    }

    [Fact]
    public void ABlankIdentifierIsGivenNoAddress()
    {
        var (catalogue, _) = CatalogueOver(HttpStatusCode.OK, "{}");

        Assert.Null(catalogue.SceneAddress("   "));
    }

    private static (ThePornDbCatalogue Catalogue, BodyRecordingHandler Handler) CatalogueOver(
        params string[] answers)
        => CatalogueOver(
            BodyRecordingHandler.AnsweringInTurn(
                [.. answers.Select(answer => (HttpStatusCode.OK, answer))]));

    private static (ThePornDbCatalogue Catalogue, BodyRecordingHandler Handler) CatalogueOver(
        HttpStatusCode status, string answer)
        => CatalogueOver(BodyRecordingHandler.Answering(status, answer));

    private static (ThePornDbCatalogue Catalogue, BodyRecordingHandler Handler) CatalogueOver(
        BodyRecordingHandler handler, ILogger? log = null)
    {
        var catalogue = new ThePornDbCatalogue(
            new HttpClient(handler),
            new ProviderEndpointPort(Configured()),
            new OptionsStore(new FakeStore()),
            new ProviderPacer(),
            log ?? NullLogger.Instance);

        return (catalogue, handler);
    }
}
