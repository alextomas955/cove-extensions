using System.Net;
using Microsoft.EntityFrameworkCore;
using WhisparrSync.Contracts;
using WhisparrSync.Tests.TestSupport;

namespace WhisparrSync.Tests.Missing;

// The page lists the scenes Whisparr holds for a studio or a performer, less the ones Cove holds and
// the ones the reader excluded in Whisparr. The figure beside the tab counts the same list.
public sealed class MissingPageTests
{
    [Theory]
    [InlineData("studio", ExampleLibrary.Studio)]
    [InlineData("performer", ExampleLibrary.Performer)]
    public async Task ThePageAndTheFigureLeaveOutWhatCoveHoldsAndAskWhisparrOnce(string kind, string id)
    {
        await using var host = await ExampleLibrary.StartAsync(held: true);
        host.Whisparr.ProviderSceneCount = 1205;

        var count = await CountAsync(host, kind);
        var page = await host.MissingPageAsync(kind);

        Assert.Equal(1, count);
        Assert.Equal([ExampleLibrary.OtherScene], IdsOn(page));
        Assert.Equal(
            (MissingRefusalKind.None, 1, 2, 1205),
            (page.Refusal, page.CatalogueSize, page.InstanceCatalogueCount, page.ProviderCatalogueCount));
        Assert.Equal($"GET {kind}/{id}/works", Assert.Single(host.Whisparr.Requests, AsksForWorks).ToString());
    }

    [Theory]
    [InlineData(WhisparrEntityKind.Studio)]
    [InlineData(WhisparrEntityKind.Performer)]
    public async Task AnEntityWithNoIdentifierIsFoundByItsName(WhisparrEntityKind kind)
    {
        await using var host = await StartAsync(identified: false);
        await host.Library.PerformerAsync();
        host.Whisparr.HoldsPerformer(ExampleLibrary.Performer);
        host.Whisparr.Holds(host.Whisparr.Knows("a", ExampleLibrary.Studio, [ExampleLibrary.Performer]));
        host.Whisparr.ProvidersKnow(WhisparrEntityKind.Studio, "Studio 1", ExampleLibrary.Studio);
        host.Whisparr.ProvidersKnow(WhisparrEntityKind.Performer, "Performer 2", ExampleLibrary.Performer);

        Assert.Equal(["a"], IdsOn(await host.MissingPageAsync(kind == WhisparrEntityKind.Studio ? "studio" : "performer")));
    }

    // The name would settle on one of the two, and the reader has to say which is right.
    [Theory]
    [InlineData("studio")]
    [InlineData("performer")]
    public async Task AnEntityWithTwoIdentifiersIsRefusedForThemAndNotFoundByItsName(string kind)
    {
        await using var host = await ExampleLibrary.StartAsync(held: true);
        host.Whisparr.ProvidersKnow(WhisparrEntityKind.Studio, "Studio 1", ExampleLibrary.Studio);
        host.Whisparr.ProvidersKnow(WhisparrEntityKind.Performer, "Performer 2", ExampleLibrary.Performer);
        const string endpoint = "https://stashdb.org/graphql";
        const string second = "11111111-1111-4111-8111-111111111112";
        await using (var db = host.NewContext())
        {
            (await db.Studios.Include(studio => studio.RemoteIds).SingleAsync(TestContext.Current.CancellationToken))
                .RemoteIds.Add(new() { Endpoint = endpoint, RemoteId = second });
            (await db.Performers.Include(performer => performer.RemoteIds).SingleAsync(TestContext.Current.CancellationToken))
                .RemoteIds.Add(new() { Endpoint = endpoint, RemoteId = second });
            await db.SaveChangesAsync(TestContext.Current.CancellationToken);
        }

        var page = await host.MissingPageAsync(kind);

        Assert.Equal((MissingRefusalKind.SeveralProviderIdsForEntity, "StashDB"), (page.Refusal, page.ProviderName));
        Assert.Null(await CountAsync(host, kind));
        Assert.DoesNotContain(host.Whisparr.Requests, AsksForWorks);
    }

    // Each cause sends the reader somewhere else, and none of them is an empty list.
    [Theory]
    [InlineData(MissingRefusalKind.NoInstanceConnected, null)]
    [InlineData(MissingRefusalKind.NoMetadataProviderConfigured, "StashDB")]
    [InlineData(MissingRefusalKind.NoProviderIdForEntity, "StashDB")]
    [InlineData(MissingRefusalKind.ProviderUnreachable, "StashDB")]
    [InlineData(MissingRefusalKind.ProviderRefusedKey, "StashDB")]
    [InlineData(MissingRefusalKind.EntityNotInWhisparr, "StashDB")]
    [InlineData(MissingRefusalKind.WhisparrCatalogueNotRead, "StashDB")]
    public async Task AListThatCannotBeMadeSaysWhyAndIsNotCounted(MissingRefusalKind refusal, string? provider)
    {
        await using var host = await StartAsync(
            connected: refusal != MissingRefusalKind.NoInstanceConnected,
            identified: refusal is not (MissingRefusalKind.NoProviderIdForEntity
                or MissingRefusalKind.ProviderUnreachable
                or MissingRefusalKind.ProviderRefusedKey),
            "a");
        switch (refusal)
        {
            case MissingRefusalKind.NoMetadataProviderConfigured:
                host.Configuration.Scraping.MetadataServers.Clear();
                break;
            case MissingRefusalKind.ProviderUnreachable:
                host.Whisparr.Answering = sent => sent.Address.Host == "stashdb.org" ? WhisparrDouble.Lost() : null;
                break;
            case MissingRefusalKind.ProviderRefusedKey:
                host.Configuration.Scraping.MetadataServers.Single().ApiKey = "a-key-it-refuses";
                break;
            case MissingRefusalKind.EntityNotInWhisparr:
                host.Whisparr.Studios.Clear();
                break;
            case MissingRefusalKind.WhisparrCatalogueNotRead:
                host.Whisparr.Answering = sent
                    => AsksForWorks(sent) ? WhisparrDouble.Lost() : null;
                break;
        }

        var page = await host.MissingPageAsync();

        Assert.Equal((refusal, provider, 0), (page.Refusal, page.ProviderName, page.CatalogueSize));
        Assert.Empty(page.Cards);
        Assert.Null(await CountAsync(host));
        Assert.Equal(
            refusal is MissingRefusalKind.EntityNotInWhisparr or MissingRefusalKind.WhisparrCatalogueNotRead,
            host.Whisparr.Requests.Any(AsksForWorks));
    }

    // Without its source no identifier can be read, so no provider is named either.
    [Fact]
    public async Task AWhisparrThatDoesNotSayWhichSourceItReadsIsNotAskedForAList()
    {
        await using var host = await StartAsync("a");
        host.Whisparr.Answering = sent => sent.Is(HttpMethod.Get, "config/metadatasource")
            ? WhisparrDouble.Error()
            : null;

        var page = await host.MissingPageAsync();

        Assert.Equal((MissingRefusalKind.WhisparrCatalogueNotRead, null), (page.Refusal, page.ProviderName));
        Assert.DoesNotContain(host.Whisparr.Requests, AsksForWorks);
    }

    [Fact]
    public async Task AnEntityWithNoSceneIsCountedAsNoneAndNotRefused()
    {
        await using var host = await StartAsync();

        var page = await host.MissingPageAsync();

        Assert.Equal((MissingRefusalKind.None, 0), (page.Refusal, page.CatalogueSize));
        Assert.Equal(0, await CountAsync(host));
    }

    // Zero is a provider that lists nothing, and no figure is one that did not answer.
    [Theory]
    [InlineData(true, 0)]
    [InlineData(false, null)]
    public async Task TheFigureOfTheProviderIsNotNeededForAPage(bool answers, int? counted)
    {
        await using var host = await StartAsync("a");
        host.Whisparr.Answering = sent => !answers && sent.Address.Host == "stashdb.org"
            ? WhisparrDouble.Error()
            : null;

        var page = await host.MissingPageAsync();

        Assert.Equal((MissingRefusalKind.None, counted), (page.Refusal, page.ProviderCatalogueCount));
        Assert.Single(page.Cards);
    }

    [Fact]
    public async Task AnExcludedSceneIsInNeitherThePageNorTheFigure()
    {
        await using var host = await StartAsync("a", "b", "c");
        host.Whisparr.Excludes("b");

        var page = await host.MissingPageAsync();

        Assert.Equal(["a", "c"], IdsOn(page));
        Assert.Equal((2, 1), (page.CatalogueSize, page.ExcludedCount));
        Assert.Equal(2, await CountAsync(host));
    }

    // The excluded scenes are back in the list, so the page says that they could not be read.
    [Fact]
    public async Task AListWhoseExclusionsWereNotReadIsShownUnderItsOwnRefusal()
    {
        await using var host = await StartAsync("a", "b");
        host.Whisparr.Excludes("b");
        host.Whisparr.Answering = sent => sent.Is(HttpMethod.Get, "exclusions")
            ? WhisparrDouble.Json(HttpStatusCode.InternalServerError, "[]")
            : null;

        var page = await host.MissingPageAsync();

        Assert.Equal(MissingRefusalKind.WhisparrExclusionsNotRead, page.Refusal);
        Assert.Equal(["a", "b"], IdsOn(page));
        Assert.Equal(2, await CountAsync(host));
    }

    // Whisparr holds only some scenes of an entity it does not monitor. The figure beside the tab reads
    // as the whole answer, so it is left out where the provider counts more or gives no count.
    [Theory]
    [InlineData("studio", true, 154, 1)]
    [InlineData("studio", false, 154, null)]
    [InlineData("performer", false, 154, null)]
    [InlineData("studio", false, null, null)]
    [InlineData("studio", false, 2, 1)]
    [InlineData("performer", false, 2, 1)]
    public async Task AListThatWhisparrIsNotFillingIsCountedOnlyWhereItIsComplete(
        string kind, bool monitored, int? provider, int? expected)
    {
        await using var host = await ExampleLibrary.StartAsync(held: true, monitored);
        host.Whisparr.ProviderSceneCount = provider ?? 0;
        host.Whisparr.Answering = sent => provider is null && sent.Address.Host == "stashdb.org"
            ? WhisparrDouble.Error()
            : null;

        Assert.Equal(expected, await CountAsync(host, kind));
    }

    // The tab shows no figure and no reason, so the log is the one place that says what went wrong.
    [Theory]
    [InlineData("/works")]
    [InlineData("stashdb.org")]
    public async Task ACountThatCannotBeReadIsLogged(string lost)
    {
        await using var host = await ExampleLibrary.StartAsync(held: true, monitored: false);
        var before = host.Log.Lines.Count;
        host.Whisparr.Answering = sent => sent.Address.ToString().Contains(lost, StringComparison.Ordinal)
            ? WhisparrDouble.Lost()
            : null;

        Assert.Null(await CountAsync(host));

        Assert.Contains(
            host.Log.Lines.Skip(before),
            line => line.Message.Contains(nameof(HttpRequestException), StringComparison.Ordinal));
    }

    private static Task<WhisparrSyncHost> StartAsync(params string[] scenes)
        => StartAsync(connected: true, identified: true, scenes);

    // One studio, and the scenes named, newest first. Cove holds none of them.
    private static async Task<WhisparrSyncHost> StartAsync(
        bool connected = true, bool identified = true, params string[] scenes)
    {
        var host = await WhisparrSyncHost.StartAsync(connected);
        await host.Library.StudioAsync(identified ? ExampleLibrary.Studio : null);
        host.Whisparr.HoldsStudio(ExampleLibrary.Studio);
        foreach (var (id, at) in scenes.Select((id, at) => (id, at)))
        {
            host.Whisparr.Holds(host.Whisparr.Knows(id, ExampleLibrary.Studio, date: $"2020-01-{28 - at:00}"));
        }

        return host;
    }

    private static async Task<int?> CountAsync(WhisparrSyncHost host, string kind = "studio")
        => (await host.GetAsync<MissingCountView>($"entity/{kind}/1/missing/count")).Count;

    private static IEnumerable<string> IdsOn(MissingPageView page) => page.Cards.Select(card => card.ProviderSceneId);

    private static bool AsksForWorks(SentRequest sent) => sent.Route.EndsWith("/works", StringComparison.Ordinal);
}
