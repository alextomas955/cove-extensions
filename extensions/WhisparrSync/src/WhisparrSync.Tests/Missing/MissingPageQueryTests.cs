using System.Net;
using System.Text.Json.Nodes;
using WhisparrSync.Contracts;
using WhisparrSync.Missing;
using WhisparrSync.Tests.TestSupport;

namespace WhisparrSync.Tests.Missing;

// Each query is sent as a browser writes it, because a shared link carries it.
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

        Assert.Equal(order, IdsOn(await host.MissingPageAsync(query: query)));
    }

    // The tab works out its last page from the size, also where it asked for one past the end.
    [Theory]
    [InlineData(1, "a", "b")]
    [InlineData(2, "c", "d")]
    [InlineData(3, "e")]
    [InlineData(9)]
    [InlineData(int.MaxValue)]
    public async Task EachPageGoesOnWhereTheOneBeforeItEnded(int page, params string[] shown)
    {
        await using var host = await StartAsync();
        foreach (var id in new[] { "e", "c", "a", "d", "b" })
        {
            Hold(host, id, "Scene " + id);
        }

        var view = await host.MissingPageAsync(query: $"?sort=title-asc&perPage=2&page={page}");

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
    [InlineData("?filters=year:2024", 2, "a", "b")]
    [InlineData("?filters=year:2024&perPage=1&page=2", 2, "b")]
    [InlineData("?filters=performer:p-2,year:2023", 1, "c")]
    [InlineData("?filters=year:202", 0)]
    public async Task ASearchAndAFilterNarrowTheWholeList(string query, int size, params string[] shown)
    {
        await using var host = await StartMixedAsync();

        var view = await host.MissingPageAsync(query: query);

        Assert.Equal(shown, IdsOn(view));
        Assert.Equal(size, view.CatalogueSize);
    }

    // The tab offers to monitor the whole list, and the page shown can hold no scene that is not
    // monitored.
    [Theory]
    [InlineData("?perPage=1", 3, 1)]
    [InlineData("?q=pool", 1, 1)]
    [InlineData("?filters=status:unmonitored", 2, 0)]
    public async Task TheMonitoredScenesAreCountedOverTheWholeNarrowedList(string query, int size, int monitored)
    {
        await using var host = await StartMixedAsync();

        var view = await host.MissingPageAsync(query: query);

        Assert.Equal((size, monitored), (view.CatalogueSize, view.MonitoredCount));
    }

    [Fact]
    public async Task TheMenusOfferWhatTheWholeListHas()
    {
        await using var host = await StartMixedAsync();

        var menus = (await host.MissingPageAsync(query: "?q=pool&perPage=1")).Facets;

        Assert.Equal(
            [
                ("status", "monitored,unmonitored", "Monitored,Unmonitored"),
                ("performer", "p-1,p-2", "Ada Byron,Mia"),
                ("tag", "Comedy,Drama, with music", "Comedy,Drama, with music"),
                ("year", "2024,2023", "2024,2023"),
            ],
            menus.Select(menu => (
                menu.Key,
                string.Join(',', menu.Values.Select(value => value.Value)),
                string.Join(',', menu.Values.Select(value => value.Label)))));
    }

    // A filter that every scene passes, or that none has a value for, narrows nothing.
    [Fact]
    public async Task AMenuThatNarrowsNothingIsNotOffered()
    {
        await using var host = await StartAsync();
        Hold(host, "a", "Scene a")["releaseDate"] = null;
        Hold(host, "b", "Scene b")["releaseDate"] = null;

        Assert.Empty((await host.MissingPageAsync()).Facets);
    }

    [Theory]
    [InlineData("", "newer", "older", "undated")]
    [InlineData("?filters=year:2024", "newer")]
    [InlineData("?filters=year:2021", "older")]
    public async Task ASceneWithNoReleaseDateIsInNoYear(string query, params string[] shown)
    {
        await using var host = await StartAsync();
        Hold(host, "older", "Alpha", "2021-12-31");
        Hold(host, "newer", "Gamma", "2024-01-01");
        Hold(host, "undated", "Beta")["releaseDate"] = null;

        var view = await host.MissingPageAsync(query: query);

        Assert.Equal(shown, IdsOn(view));
        Assert.Equal(["2024", "2021"], view.Facets.Single(menu => menu.Key == "year").Values.Select(value => value.Value));
    }

    // Two studios with one name are one value of the menu. A link with one id shows that studio alone.
    [Theory]
    [InlineData("studio:north", 2, "a", "b")]
    [InlineData("studio:arbor", 1, "c")]
    [InlineData("studio:other-arbor", 1, "d")]
    [InlineData("studio:north&perPage=1&page=2", 2, "b")]
    [InlineData("studio:north,status:monitored", 1, "a")]
    [InlineData("studio:north&q=scene%20b", 1, "b")]
    [InlineData("studio:arbor%252Cother-arbor", 2, "c", "d")]
    [InlineData("studio:NORTH", 0)]
    [InlineData("studio:unknown", 0)]
    public async Task ThePageOfAPerformerIsNarrowedToTheStudiosOfOneValue(string filters, int size, params string[] shown)
    {
        await using var host = await StartWithSeveralStudiosAsync();

        var view = await host.MissingPageAsync("performer", "?filters=" + filters);

        Assert.Equal(shown, IdsOn(view));
        Assert.Equal(size, view.CatalogueSize);
    }

    [Fact]
    public async Task TheStudioMenuNamesEachStudioNameOfThePerformerOnce()
    {
        await using var host = await StartWithSeveralStudiosAsync();

        var menus = (await host.MissingPageAsync("performer", "?perPage=1")).Facets;

        Assert.Equal(["status", "studio", "performer", "year"], menus.Select(menu => menu.Key));
        Assert.Equal(
            [("arbor,other-arbor", "Arbor Films"), ("nameless", "nameless"), ("north", "North Films")],
            StudiosOffered(menus));
    }

    [Theory]
    [InlineData("north,north", "", null)]
    [InlineData("north,other-north", "", null)]
    [InlineData("other-north,north,", "", "north,other-north")]
    [InlineData("north,", "", "north")]
    [InlineData(",", "", null)]
    [InlineData("north,north", "?filters=studio:north", "north")]
    [InlineData("north,other-north", "?filters=studio:other-north", "north,other-north")]
    [InlineData("north,north", "?filters=studio:unknown", "north")]
    public async Task TheStudioMenuIsOfferedWhereItNarrowsTheListOrIsInUse(
        string studios, string query, string? offered)
    {
        await using var host = await StartOnAPerformerAsync();
        foreach (var (at, studio) in studios.Split(',').Index())
        {
            HoldFrom(host, $"scene-{at}", studio, "North Films");
        }

        var menu = (await host.MissingPageAsync("performer", query)).Facets.SingleOrDefault(menu => menu.Key == "studio");

        Assert.Equal(offered, menu is null ? null : Assert.Single(menu.Values).Value);
    }

    // The filter is still in force then, and the tab shows its name to clear it by.
    [Fact]
    public async Task TheChosenStudioKeepsItsNameAfterItsLastSceneLeftTheList()
    {
        await using var host = await StartWithSeveralStudiosAsync();
        host.Whisparr.Excludes("c");

        var narrowed = await host.MissingPageAsync("performer", "?filters=studio:arbor");
        var whole = await host.MissingPageAsync("performer");
        var excluded = await host.MissingPageAsync("performer", "?filters=status:excluded,studio:arbor");

        Assert.Empty(narrowed.Cards);
        Assert.Equal(["c"], IdsOn(excluded));
        Assert.Contains(("arbor,other-arbor", "Arbor Films"), StudiosOffered(narrowed.Facets));
        Assert.Contains(("arbor,other-arbor", "Arbor Films"), StudiosOffered(whole.Facets));
        Assert.Equal([("arbor,other-arbor", "Arbor Films")], StudiosOffered(excluded.Facets));
    }

    // One of the two studios has only an excluded scene, so no scene of it is in the whole list.
    [Theory]
    [InlineData("", "status:excluded,", "c")]
    [InlineData("?filters=status:excluded,studio:arbor", "", "d")]
    public async Task AStudioNameChosenInOneListFindsItsScenesInTheOther(
        string chosenIn, string otherList, string shown)
    {
        await using var host = await StartWithSeveralStudiosAsync();
        host.Whisparr.Excludes("c");
        var menus = (await host.MissingPageAsync("performer", chosenIn)).Facets;
        var arbor = StudiosOffered(menus).Single(studio => studio.Label == "Arbor Films").Value;

        var other = await host.MissingPageAsync(
            "performer", $"?filters={otherList}studio:{arbor.Replace(",", "%252C", StringComparison.Ordinal)}");

        Assert.Equal([shown], IdsOn(other));
    }

    // The user finds an excluded scene again only through this value, so one is enough to offer it.
    [Theory]
    [InlineData("a", "monitored,unmonitored,excluded")]
    [InlineData("b,c", "excluded")]
    [InlineData("a,b,c", "excluded")]
    public async Task TheStatusMenuOffersTheExcludedScenesWhereThereAreAny(string excluded, string offered)
    {
        await using var host = await StartMixedAsync();
        Hold(host, "d", "Monitored too")["monitored"] = true;
        foreach (var scene in excluded.Split(','))
        {
            host.Whisparr.Excludes(scene);
        }

        var status = (await host.MissingPageAsync()).Facets.Single(menu => menu.Key == "status");

        Assert.Equal(offered, string.Join(',', status.Values.Select(value => value.Value)));
    }

    [Theory]
    [InlineData("", 2, "a", "b")]
    [InlineData("&perPage=1&page=2", 2, "b")]
    [InlineData("&q=kitchen", 1, "b")]
    [InlineData(",performer:p-2", 1, "a")]
    [InlineData(",year:2024", 2, "a", "b")]
    [InlineData(",year:2023", 0)]
    public async Task TheExcludedScenesAreListedByThemselvesAndNarrowedLikeTheOthers(
        string query, int size, params string[] shown)
    {
        await using var host = await StartMixedAsync();
        host.Whisparr.Excludes("a");
        host.Whisparr.Excludes("b");

        var view = await host.MissingPageAsync(query: "?filters=status:excluded" + query);

        Assert.Equal(shown, IdsOn(view));
        Assert.All(view.Cards, card => Assert.Equal(WhisparrEntityState.Excluded, card.State));
        Assert.Equal((size, 2), (view.CatalogueSize, view.ExcludedCount));
        Assert.Equal(
            ["Ada Byron", "Mia"],
            view.Facets.Single(menu => menu.Key == "performer").Values.Select(value => value.Label));
        Assert.Equal(["Comedy", "Drama, with music"], view.Facets.Single(menu => menu.Key == "tag").Values.Select(value => value.Label));
        Assert.Equal(["2024"], view.Facets.Single(menu => menu.Key == "year").Values.Select(value => value.Label));
    }

    // An empty list would say that nothing is excluded.
    [Theory]
    [InlineData("", MissingRefusalKind.WhisparrExclusionsNotRead, 3)]
    [InlineData("?filters=status:excluded", MissingRefusalKind.WhisparrExcludedScenesNotRead, 0)]
    public async Task ExcludedScenesThatCouldNotBeReadAreNotShownAsNone(
        string query, MissingRefusalKind refusal, int cards)
    {
        await using var host = await StartMixedAsync();
        host.Whisparr.Excludes("a");
        host.Whisparr.Answering = sent => sent.Is(HttpMethod.Get, "exclusions") ? WhisparrDouble.Error() : null;

        var view = await host.MissingPageAsync(query: query);

        Assert.Equal((refusal, cards), (view.Refusal, view.Cards.Count));
    }

    // A size above the limit is refused and not lowered: the user would take the shorter page for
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

    private static async Task<WhisparrSyncHost> StartOnAPerformerAsync()
    {
        var host = await WhisparrSyncHost.StartAsync();
        await host.Library.PerformerAsync(ExampleLibrary.Performer);
        host.Whisparr.HoldsPerformer(ExampleLibrary.Performer);
        return host;
    }

    private static async Task<WhisparrSyncHost> StartWithSeveralStudiosAsync()
    {
        var host = await StartOnAPerformerAsync();
        HoldFrom(host, "a", "north", "North Films")["monitored"] = true;
        HoldFrom(host, "b", "north", "North Films");
        HoldFrom(host, "c", "arbor", "Arbor Films");
        HoldFrom(host, "d", "other-arbor", "Arbor Films");
        HoldFrom(host, "e", "nameless", "");
        HoldFrom(host, "f", "", "North Films");
        return host;
    }

    // Whisparr leaves out the id of a studio where its metadata source has none, and still names it.
    private static JsonObject HoldFrom(WhisparrSyncHost host, string id, string studioId, string studioName)
    {
        var row = host.Whisparr.Holds(
            host.Whisparr.Knows(
                id, studioId.Length == 0 ? null : studioId, [ExampleLibrary.Performer], "Scene " + id),
            monitored: false);
        row["studioTitle"] = studioName;
        return row;
    }

    private static IEnumerable<(string Value, string Label)> StudiosOffered(IReadOnlyList<MissingFacetMenu> menus)
        => menus.Single(menu => menu.Key == "studio").Values.Select(value => (value.Value, value.Label));

    // Three scenes that differ in every way a page can be narrowed by.
    private static async Task<WhisparrSyncHost> StartMixedAsync()
    {
        var host = await StartAsync();
        Describe(Hold(host, "a", "By the Pool", "2024-03-01"), true, "Comedy", ("p-1", "Ada Byron"), ("p-2", "Mia"));
        Describe(Hold(host, "b", "In the Kitchen", "2024-02-01"), false, "Drama, with music", ("p-1", "Ada Byron"));
        Describe(Hold(host, "c", "On the Roof", "2023-01-01"), false, "comedy", ("p-2", "Mia"));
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

    private static IEnumerable<string> IdsOn(MissingPageView page) => page.Cards.Select(card => card.ProviderSceneId);
}
