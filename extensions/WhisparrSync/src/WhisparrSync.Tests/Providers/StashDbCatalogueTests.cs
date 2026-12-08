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

    // No size rather than zero, which reads as a catalogue that lists nothing. A refusal is the
    // provider's own answer, so a second attempt collects the same one.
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
    // spelling answers nothing. The count is the studio's own.
    [Fact]
    public async Task AStudioIsCountedUnderTheDirectSpelling()
    {
        var scope = await SentScopeAsync();

        Assert.Null(scope["parentStudio"]);
        Assert.Equal("a-studio", scope["studios"]!["value"]![0]!.GetValue<string>());
        Assert.Equal("INCLUDES", scope["studios"]!["modifier"]!.GetValue<string>());
        Assert.Equal(1, scope["per_page"]!.GetValue<int>());
    }

    // Both are non-null on the provider's own input type, so both are always sent.
    [Fact]
    public async Task TheSortAndTheDirectionAreAlwaysSent()
    {
        var scope = await SentScopeAsync();

        Assert.Equal("DATE", scope["sort"]!.GetValue<string>());
        Assert.Equal("DESC", scope["direction"]!.GetValue<string>());
    }

    // The query input as the size read sent it.
    private static async Task<JsonNode> SentScopeAsync()
    {
        var (catalogue, handler) = CatalogueOver(RecordedPage());

        await catalogue.ReadCatalogueSizeAsync(StudioPage(), TestCt);

        return JsonNode.Parse(Assert.Single(handler.Requests).Body)!["variables"]!["input"]!;
    }

    // The fixture wraps the response with its own provenance, so the client is answered the
    // response half alone.
    private static string RecordedPage()
    {
        var response = JsonNode.Parse(ProbeFixtures.Read(FixtureName))!["response"]!;
        return new JsonObject { ["data"] = response.DeepClone() }.ToJsonString();
    }

    private static ProviderCatalogueRequest StudioPage() => new(WhisparrEntityKind.Studio, "a-studio");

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
