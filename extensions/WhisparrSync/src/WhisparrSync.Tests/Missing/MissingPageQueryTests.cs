using System.Net;
using System.Text.Json.Nodes;
using WhisparrSync.Contracts;
using WhisparrSync.Missing;
using WhisparrSync.Tests.TestSupport;

namespace WhisparrSync.Tests.Missing;

// The query of the page is what a shared link carries. Each case sends it as a browser writes it, and
// reads the scenes that come back.
public sealed class MissingPageQueryTests
{
    // An undated scene is never first, whichever way the dates run.
    [Theory]
    [InlineData("", "newer", "older", "undated")]
    [InlineData("?sort=release-asc", "older", "newer", "undated")]
    [InlineData("?sort=title-asc", "older", "undated", "newer")]
    [InlineData("?sort=title-desc", "newer", "undated", "older")]
    public async Task TheScenesComeInTheOrderAskedFor(string query, params string[] order)
    {
        await using var host = await StartAsync();
        Hold(host, "older", "Alpha", "2021-01-01");
        Hold(host, "newer", "Gamma", "2024-06-01");
        Hold(host, "undated", "Beta")["releaseDate"] = null;

        Assert.Equal(order, IdsOn(await PageAsync(host, query)));
    }

    // The tab works out its last page from the size, also where it asked for one past the end.
    [Theory]
    [InlineData(1, "a", "b")]
    [InlineData(2, "c", "d")]
    [InlineData(3, "e")]
    [InlineData(9)]
    public async Task EachPageGoesOnWhereTheOneBeforeItEnded(int page, params string[] shown)
    {
        await using var host = await StartAsync();
        foreach (var id in new[] { "e", "c", "a", "d", "b" })
        {
            Hold(host, id, "Scene " + id);
        }

        var view = await PageAsync(host, $"?sort=title-asc&perPage=2&page={page}");

        Assert.Equal(shown, IdsOn(view));
        Assert.Equal(5, view.CatalogueSize);
    }

    // What is narrowed is the whole list and not the page of it, so the size is of what is left.
    [Theory]
    [InlineData("?q=pool", 1, "a")]
    [InlineData("?filters=performer:p-1", 2, "a", "b")]
    [InlineData("?filters=performer:nobody", 0)]
    [InlineData("?filters=tag:Drama%252C%20with%20music", 1, "b")]
    [InlineData("?filters=status:monitored", 1, "a")]
    [InlineData("?filters=status:unmonitored&perPage=1", 2, "b")]
    [InlineData("?filters=performer:p-1,status:unmonitored", 1, "b")]
    public async Task ASearchAndAFilterNarrowTheWholeList(string query, int size, params string[] shown)
    {
        await using var host = await StartMixedAsync();

        var view = await PageAsync(host, query);

        Assert.Equal(shown, IdsOn(view));
        Assert.Equal(size, view.CatalogueSize);
    }

    [Fact]
    public async Task TheMenusOfferWhatTheWholeListHasAndAreLeftOutWhereTheBrowserHasThem()
    {
        await using var host = await StartMixedAsync();

        var menus = (await PageAsync(host, "?q=pool&perPage=1")).Facets;

        Assert.Equal(
            [
                ("status", "monitored,unmonitored", "Monitored,Unmonitored"),
                ("performer", "p-1,p-2", "Ada Byron,Mia"),
                ("tag", "Comedy,Drama, with music", "Comedy,Drama, with music"),
            ],
            menus.Select(menu => (
                menu.Key,
                string.Join(',', menu.Values.Select(value => value.Value)),
                string.Join(',', menu.Values.Select(value => value.Label)))));
        Assert.Empty((await PageAsync(host, "?menusHeld=true")).Facets);
    }

    // A filter that every scene passes, or that none has a value for, narrows nothing.
    [Fact]
    public async Task AMenuThatNarrowsNothingIsNotOffered()
    {
        await using var host = await StartAsync();
        Hold(host, "a", "Scene a");
        Hold(host, "b", "Scene b");

        Assert.Empty((await PageAsync(host)).Facets);
    }

    // A size above the limit is refused and not lowered: the reader would take the shorter page for
    // the one that was asked for.
    [Theory]
    [InlineData("?perPage=100", HttpStatusCode.OK)]
    [InlineData("?perPage=101", HttpStatusCode.BadRequest)]
    [InlineData("?perPage=1000", HttpStatusCode.BadRequest)]
    [InlineData("?perPage=0", HttpStatusCode.BadRequest)]
    [InlineData("?page=0", HttpStatusCode.BadRequest)]
    [InlineData("?page=-1", HttpStatusCode.BadRequest)]
    public async Task APageOutsideItsLimitsIsRefusedAndWhisparrIsNotAsked(string query, HttpStatusCode status)
    {
        await using var host = await StartAsync();

        using var answered = await host.Http.GetAsync(
            host.Route("entity/studio/1/missing" + query), TestContext.Current.CancellationToken);

        Assert.Equal(status, answered.StatusCode);
        Assert.Equal(status == HttpStatusCode.OK, host.Whisparr.Requests.Count > 0);
    }

    // Each part is what the browser's encodeURIComponent writes for the key and for the value.
    [Theory]
    [InlineData("year:2024", "year", "2024")]
    [InlineData("studio:a%2Cb", "studio", "a,b")]
    [InlineData("tag:a%3Ab", "tag", "a:b")]
    public void AValueWithASeparatorInItIsReadWhole(string written, string key, string value)
        => Assert.Equal(value, MissingFilterForm.Read(written)[key]);

    private static async Task<WhisparrSyncHost> StartAsync()
    {
        var host = await WhisparrSyncHost.StartAsync();
        await host.Library.StudioAsync(ExampleLibrary.Studio);
        host.Whisparr.HoldsStudio(ExampleLibrary.Studio);
        return host;
    }

    // Three scenes that differ in every way a page can be narrowed by.
    private static async Task<WhisparrSyncHost> StartMixedAsync()
    {
        var host = await StartAsync();
        Describe(Hold(host, "a", "By the Pool", "2024-03-01"), true, "Comedy", ("p-1", "Ada Byron"), ("p-2", "Mia"));
        Describe(Hold(host, "b", "In the Kitchen", "2024-02-01"), false, "Drama, with music", ("p-1", "Ada Byron"));
        Describe(Hold(host, "c", "On the Roof", "2024-01-01"), false, "comedy", ("p-2", "Mia"));
        return host;
    }

    private static void Describe(JsonObject row, bool monitored, string tag, params (string Id, string Name)[] performers)
    {
        row["monitored"] = monitored;
        row["genres"] = new JsonArray(tag);
        row["performerForeignIds"] = new JsonArray([.. performers.Select(performer => (JsonNode)performer.Id)]);
        row["performerNames"] = new JsonArray([.. performers.Select(performer => (JsonNode)performer.Name)]);
    }

    private static JsonObject Hold(WhisparrSyncHost host, string id, string title, string date = "2020-01-01")
        => host.Whisparr.Holds(host.Whisparr.Knows(id, ExampleLibrary.Studio, title: title, date: date));

    private static Task<MissingPageView> PageAsync(WhisparrSyncHost host, string query = "")
        => host.GetAsync<MissingPageView>("entity/studio/1/missing" + query);

    private static IEnumerable<string> IdsOn(MissingPageView page) => page.Cards.Select(card => card.ProviderSceneId);
}
