using System.Net;
using Microsoft.EntityFrameworkCore;
using WhisparrSync.Contracts;
using WhisparrSync.Tests.TestSupport;

namespace WhisparrSync.Tests.Missing;

// The page lists the scenes Whisparr holds for a studio or a performer, less the ones Cove holds
// and the ones the user excluded in Whisparr. The figure beside the tab counts the same list.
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

    // The name would settle on one of the two, and the user has to say which is right.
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

    // Each cause sends the user somewhere else, and none of them is an empty list.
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

    // Whisparr never adds a scene on its exclusion list, so its count stays below the one of the source.
    [Theory]
    [InlineData(false, true, "x", "y")]
    [InlineData(true, true, "x", "y")]
    [InlineData(false, false, "x", "of-another-studio")]
    [InlineData(true, false, "x", "of-another-studio")]
    [InlineData(false, false, "a", "x")]
    public async Task AListThatLacksOnlyExcludedScenesIsComplete(
        bool fromThePornDb, bool complete, params string[] excluded)
    {
        await using var host = await StartWithSourceAsync(fromThePornDb, listed: 2, "a", "b", "x", "y");
        foreach (var scene in excluded)
        {
            host.Whisparr.Excludes(scene);
        }

        var page = await host.MissingPageAsync();

        Assert.Equal((2, 4, complete), (page.InstanceCatalogueCount, page.ProviderCatalogueCount, page.OnlyExcludedAreUnlisted));
        Assert.Equal(excluded.Contains("a") ? 1 : 2, host.Whisparr.Requests.Count(AsksForExclusions));
        Assert.Equal(complete ? 2 : null, await CountAsync(host));
    }

    // Whisparr can list a scene that its source has no more, so the counts alone do not say how many
    // scenes it leaves out.
    [Theory]
    [InlineData(false, "x")]
    [InlineData(true, "x", "y")]
    public async Task AListWithASceneTheSourceDroppedIsCompleteOnlyWhereEveryUnlistedOneIsExcluded(
        bool complete, params string[] excluded)
    {
        await using var host = await StartWithSourceAsync(fromThePornDb: false, listed: 3, "dropped", "a", "b", "x", "y");
        host.Whisparr.ProviderScenes.Remove("dropped");
        host.Whisparr.ProviderSceneCount = 4;
        foreach (var scene in excluded)
        {
            host.Whisparr.Excludes(scene);
        }

        Assert.Equal(complete, (await host.MissingPageAsync()).OnlyExcludedAreUnlisted);
    }

    // Whisparr keeps a scene that its source deleted, and marks it. Counted, it would stand in for one
    // that Whisparr does not have.
    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task ASceneWhisparrMarksAsDeletedAtTheSourceDoesNotHideAnotherThatIsAbsent(bool excluded)
    {
        await using var host = await StartWithSourceAsync(fromThePornDb: false, listed: 3, "dropped", "a", "b", "y");
        host.Whisparr.SceneRow("dropped")["status"] = "deleted";
        host.Whisparr.ProviderScenes.Remove("dropped");
        host.Whisparr.ProviderSceneCount = 3;
        if (excluded)
        {
            host.Whisparr.Excludes("y");
        }

        var page = await host.MissingPageAsync();

        Assert.Equal(["dropped", "a", "b"], IdsOn(page));
        Assert.Equal(
            (2, 3, excluded), (page.InstanceCatalogueCount, page.ProviderCatalogueCount, page.OnlyExcludedAreUnlisted));
        Assert.Equal(excluded ? 3 : null, await CountAsync(host));
    }

    [Fact]
    public async Task AListWhoseEverySceneIsOwnedIsCompleteWhereTheOthersAreExcluded()
    {
        await using var host = await StartWithSourceAsync(fromThePornDb: false, listed: 1, "a", "x");
        await host.Library.SceneAsync("a");
        host.Whisparr.Excludes("x");

        var page = await host.MissingPageAsync();

        Assert.Equal((0, true), (page.CatalogueSize, page.OnlyExcludedAreUnlisted));
    }

    [Theory]
    [InlineData(false, 250)]
    [InlineData(true, 60)]
    public async Task EveryPageOfTheSourceIsReadToTellWhetherOnlyExcludedScenesAreLeftOut(
        bool fromThePornDb, int scenes)
    {
        await using var host = await StartWithSourceAsync(fromThePornDb, listed: 1, Numbered(scenes));
        foreach (var scene in Numbered(scenes).Skip(1))
        {
            host.Whisparr.Excludes(scene);
        }

        Assert.True((await host.MissingPageAsync()).OnlyExcludedAreUnlisted);
        Assert.Equal(3, host.Whisparr.Requests.Count(AsksForIds));

        var lost = 0;
        host.Whisparr.Answering = sent => AsksForIds(sent) && Interlocked.Increment(ref lost) == 2
            ? WhisparrDouble.Json(HttpStatusCode.Forbidden, "{}")
            : null;
        Assert.False((await host.MissingPageAsync(query: "?fresh=true")).OnlyExcludedAreUnlisted);
    }

    // Each page is a request the user waits for, and ThePornDB takes few in a short time.
    [Theory]
    [InlineData(false, 4, 2)]
    [InlineData(false, 501, 500)]
    [InlineData(true, 126, 125)]
    public async Task TheSourceIsNotAskedForItsScenesWhereThatCannotAnswerOrIsTooMuch(
        bool fromThePornDb, int scenes, int excluded)
    {
        await using var host = await StartWithSourceAsync(fromThePornDb, listed: 1, Numbered(scenes));
        foreach (var scene in Numbered(scenes).Skip(1).Take(excluded))
        {
            host.Whisparr.Excludes(scene);
        }

        Assert.False((await host.MissingPageAsync()).OnlyExcludedAreUnlisted);
        Assert.Equal(
            fromThePornDb ? [$"/sites/{ExampleLibrary.Studio}", "/scenes"] : ["/graphql"],
            host.Whisparr.Requests
                .Where(sent => sent.Address.Host is "stashdb.org" or "api.theporndb.net")
                .Select(sent => sent.Address.AbsolutePath)
                .Where(path => !path.StartsWith("/scenes/", StringComparison.Ordinal)));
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

    // A studio Whisparr has and does not monitor, with the first of the scenes its source lists.
    private static async Task<WhisparrSyncHost> StartWithSourceAsync(
        bool fromThePornDb, int listed, params string[] scenes)
    {
        var host = await WhisparrSyncHost.StartAsync();
        if (fromThePornDb)
        {
            host.TakeScenesFromThePornDb();
        }

        host.Whisparr.ProvidersKnow(WhisparrEntityKind.Studio, "Example", ExampleLibrary.Studio);
        await host.Library.StudioAsync(
            ExampleLibrary.Studio, fromThePornDb ? "theporndb.net/graphql" : LibrarySeed.StashDb);
        host.Whisparr.HoldsStudio(ExampleLibrary.Studio)["monitored"] = false;
        foreach (var scene in scenes.Take(listed))
        {
            host.Whisparr.Holds(host.Whisparr.Knows(scene, ExampleLibrary.Studio));
        }

        host.Whisparr.ProviderScenes.AddRange(scenes);
        host.Whisparr.ProviderSceneCount = scenes.Length;
        return host;
    }

    private static string[] Numbered(int count) => [.. Enumerable.Range(1, count).Select(at => $"s-{at}")];

    private static bool AsksForIds(SentRequest sent)
        => sent.Query("per_page") == "25"
            || (sent.Address.Host == "stashdb.org" && sent.Json!["query"]!.GetValue<string>().Contains("scenes { id }", StringComparison.Ordinal));

    private static bool AsksForExclusions(SentRequest sent) => sent.Is(HttpMethod.Get, "exclusions");

    private static async Task<int?> CountAsync(WhisparrSyncHost host, string kind = "studio")
        => (await host.GetAsync<MissingCountView>($"entity/{kind}/1/missing/count")).Count;

    private static IEnumerable<string> IdsOn(MissingPageView page) => page.Cards.Select(card => card.ProviderSceneId);

    private static bool AsksForWorks(SentRequest sent) => sent.Route.EndsWith("/works", StringComparison.Ordinal);
}
