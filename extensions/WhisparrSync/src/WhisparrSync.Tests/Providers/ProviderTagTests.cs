using System.Net;
using System.Text.Json.Nodes;
using WhisparrSync.Contracts;
using WhisparrSync.Tests.TestSupport;

namespace WhisparrSync.Tests.Providers;

// Cove holds no identifier for a tag, so a tag is always found by its name. No page asks for one, so
// each catalogue is asked directly, and answers from a recording.
public sealed class ProviderTagTests
{
    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    // The plain query of StashDB answers null for a word that is an alias of a tag.
    [Fact]
    public async Task StashDbIsAskedThroughTheQueryThatKnowsAliases()
    {
        var recorded = Recorded("stashdb-2026-09-name-lookups.json")["cases"]!["findTagOrAlias"]!["response"]!;
        var handler = BodyRecordingHandler.Answering(HttpStatusCode.OK, recorded.ToJsonString());
        var catalogue = TestProviderCatalogues.StashDbCatalogueOver(
            new HttpClient(handler), "https://stashdb.org/graphql");

        var found = await catalogue.LookUpByNameAsync(WhisparrEntityKind.Tag, "Anal", [], Ct);

        Assert.Equal(recorded["data"]!["findTagOrAlias"]!["id"]!.GetValue<string>(), found.ProviderEntityId);
        Assert.Contains("findTagOrAlias(", Assert.Single(handler.Requests).Body, StringComparison.Ordinal);
    }

    // The number is what the scene route takes, inside the name of the parameter.
    [Fact]
    public async Task ThePornDbFindsATagByItsNumberAndCountsUnderIt()
    {
        var lookup = Recorded("theporndb-2026-09-name-lookups.json")["cases"]!["tagsExactOnFirstPage"]!["response"]!;
        var scenes = Recorded("theporndb-2026-09-scenes-at-ceiling.json")["response"]!;
        var handler = BodyRecordingHandler.AnsweringInTurn(
            (HttpStatusCode.OK, lookup.ToJsonString()), (HttpStatusCode.OK, scenes.ToJsonString()));
        var catalogue = TestProviderCatalogues.ThePornDbCatalogueOver(
            new HttpClient(handler), "https://theporndb.net/graphql");

        var found = await catalogue.LookUpByNameAsync(WhisparrEntityKind.Tag, "Anal", [], Ct);
        var size = await catalogue.ReadCatalogueSizeAsync(new(WhisparrEntityKind.Tag, found.ProviderEntityId!), Ct);

        Assert.Equal("70", found.ProviderEntityId);
        Assert.Equal(scenes["meta"]!["total"]!.GetValue<int>(), size);
        Assert.Equal(2, handler.Targets.Count);
        Assert.Contains("tags%5B70%5D=70", handler.Targets[1], StringComparison.Ordinal);
    }

    private static JsonNode Recorded(string fixture) => JsonNode.Parse(ProbeFixtures.Read(fixture))!;
}
