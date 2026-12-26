using WhisparrSync.Contracts;
using WhisparrSync.Tests.TestSupport;

namespace WhisparrSync.Tests.Providers;

// The number of scenes a provider lists for an entity, as the page of missing scenes states it.
public sealed class ProviderCountTests
{
    [Theory]
    [InlineData(WhisparrEntityKind.Studio, "studios", ExampleLibrary.Studio)]
    [InlineData(WhisparrEntityKind.Performer, "performers", ExampleLibrary.Performer)]
    public async Task StashDbIsAskedForTheScenesOfTheEntityCoveNames(
        WhisparrEntityKind kind, string scope, string id)
    {
        await using var host = await ExampleLibrary.StartAsync(held: true);
        host.Whisparr.ProviderSceneCount = 3941;

        var page = await ReadAsync(host, kind);

        Assert.Equal(("StashDB", 3941), (page.ProviderName, page.ProviderCatalogueCount));
        var asked = Assert.Single(host.Whisparr.Requests, sent => sent.Address.Host == "stashdb.org");
        Assert.Equal(id, asked.Json!["variables"]!["input"]![scope]!["value"]![0]!.GetValue<string>());
    }

    // ThePornDB counts by a number, and Cove stores the other identifier.
    [Theory]
    [InlineData(WhisparrEntityKind.Studio, "sites", "site_id")]
    [InlineData(WhisparrEntityKind.Performer, "performers", "performer_id")]
    public async Task ThePornDbIsAskedForTheScenesUnderItsOwnNumber(
        WhisparrEntityKind kind, string route, string scope)
    {
        const string Id = "44444444-4444-4444-8444-444444444444";
        await using var host = await WhisparrSyncHost.StartAsync();
        host.TakeScenesFromThePornDb();
        host.Whisparr.ProvidersKnow(kind, "Example", Id);
        host.Whisparr.ProviderSceneCount = 272;
        await AddAsync(host, kind, Id, "theporndb.net/graphql");
        Hold(host, kind, Id);

        var page = await ReadAsync(host, kind);

        Assert.Equal(("ThePornDB", 272), (page.ProviderName, page.ProviderCatalogueCount));
        var asked = host.Whisparr.Requests.Where(sent => sent.Address.Host == "api.theporndb.net").ToList();
        Assert.Equal([$"GET /{route}/{Id}", "GET /scenes"], asked.Select(sent => sent.ToString()));
        Assert.Equal("900000", asked[1].Query(scope));
    }

    // An entity Cove holds no identifier for is looked up by its name.
    [Theory]
    [InlineData(WhisparrEntityKind.Studio, false, "StashDB")]
    [InlineData(WhisparrEntityKind.Performer, false, "StashDB")]
    [InlineData(WhisparrEntityKind.Studio, true, "ThePornDB")]
    [InlineData(WhisparrEntityKind.Performer, true, "ThePornDB")]
    public async Task AnEntityWithNoIdentifierIsFoundByItsWholeName(
        WhisparrEntityKind kind, bool fromThePornDb, string provider)
    {
        const string Id = "44444444-4444-4444-8444-444444444444";
        await using var host = await WhisparrSyncHost.StartAsync();
        if (fromThePornDb)
        {
            host.TakeScenesFromThePornDb();
        }

        await AddAsync(host, kind);
        host.Whisparr.ProvidersKnow(kind, kind + " 1 Extra", "55555555-5555-4555-8555-555555555555");
        host.Whisparr.ProvidersKnow(kind, kind + " 1", Id);
        host.Whisparr.ProviderSceneCount = 7;
        Hold(host, kind, Id);

        var page = await ReadAsync(host, kind);

        Assert.Equal((provider, 7), (page.ProviderName, page.ProviderCatalogueCount));
    }

    [Theory]
    [InlineData(false, "stashdb.org/graphql")]
    [InlineData(true, "theporndb.net/graphql")]
    public async Task AProviderThatRefusesTheKeyStatesNoCount(bool fromThePornDb, string endpoint)
    {
        await using var host = await WhisparrSyncHost.StartAsync();
        if (fromThePornDb)
        {
            host.TakeScenesFromThePornDb();
        }

        host.Configuration.Scraping.MetadataServers.Single().ApiKey = "another-key";
        host.Whisparr.ProviderSceneCount = 7;
        await AddAsync(host, WhisparrEntityKind.Studio, ExampleLibrary.Studio, endpoint);
        Hold(host, WhisparrEntityKind.Studio, ExampleLibrary.Studio);

        Assert.Null((await ReadAsync(host, WhisparrEntityKind.Studio)).ProviderCatalogueCount);
        Assert.Contains(host.Whisparr.Requests, sent => sent.ApiKey == "another-key");
    }

    private static Task<int> AddAsync(
        WhisparrSyncHost host, WhisparrEntityKind kind, string? id = null, string endpoint = LibrarySeed.StashDb)
        => kind == WhisparrEntityKind.Studio
            ? host.Library.StudioAsync(id, endpoint)
            : host.Library.PerformerAsync(id, endpoint);

    private static void Hold(WhisparrSyncHost host, WhisparrEntityKind kind, string id)
        => _ = kind == WhisparrEntityKind.Studio
            ? host.Whisparr.HoldsStudio(id)
            : host.Whisparr.HoldsPerformer(id);

    private static Task<MissingPageView> ReadAsync(WhisparrSyncHost host, WhisparrEntityKind kind)
        => host.GetAsync<MissingPageView>($"entity/{kind.ToString().ToLowerInvariant()}/1/missing");
}
