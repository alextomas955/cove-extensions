using System.Globalization;
using System.Net;
using System.Net.Http.Json;
using System.Text;
using Cove.Extensions.Shared;
using WhisparrSync.Contracts;
using WhisparrSync.Tests.TestSupport;

namespace WhisparrSync.Tests.Monitoring;

public sealed class SceneCountTests
{
    private const string First = "44444444-4444-4444-8444-444444444441";
    private const string Second = "44444444-4444-4444-8444-444444444442";
    private const string ThePornDb = "theporndb.net/graphql";

    [Theory]
    [InlineData("tag", """{"entityIds":[1]}""", "UNSUPPORTED_ENTITY_TYPE")]
    [InlineData("studio", "{}", "MISSING_ENTITY_IDS")]
    [InlineData("studio", """{"entityIds":[]}""", "NOTHING_SELECTED")]
    [InlineData("studio", """{"entityIds":[MANY]}""", "TOO_MANY_IDS")]
    public async Task ARequestThatNamesNothingToCountIsRefused(string kind, string body, string code)
    {
        await using var host = await WhisparrSyncHost.StartAsync();
        var many = string.Join(',', Enumerable.Range(1, 1001).Select(id => id.ToString(CultureInfo.InvariantCulture)));
        using var sent = new StringContent(
            body.Replace("MANY", many, StringComparison.Ordinal), Encoding.UTF8, "application/json");

        using var answered = await host.Http.PostAsync(host.Route($"entity/{kind}/scene-count"), sent, Ct);

        Assert.Equal(HttpStatusCode.BadRequest, answered.StatusCode);
        Assert.Equal(code, (await answered.Content.ReadFromJsonAsync<ExtensionProblemDetails>(Ct))!.Code);
        Assert.Empty(host.Whisparr.Requests);
    }

    // One request for the whole selection, because StashDB then counts a scene of two performers once.
    // The first id is on two of the entities, which Cove allows.
    [Theory]
    [InlineData("studio", "studios")]
    [InlineData("performer", "performers")]
    public async Task StashDbCountsAWholeSelectionInOneRequest(string kind, string scope)
    {
        await using var host = await WhisparrSyncHost.StartAsync();
        host.Whisparr.ProviderSceneCount = 8214;
        int[] ids =
        [
            await host.Library.AddAsync(kind, First),
            await host.Library.AddAsync(kind, Second),
            await host.Library.AddAsync(kind, First),
            await host.Library.AddAsync(kind, null),
            await host.Library.AddAsync(kind, Second, ThePornDb),
        ];

        var view = await CountAsync(host, kind, ids);

        Assert.Equal(new SceneCountView(8214, NotCounted: 2, MetadataSource.StashDb), view);
        var asked = Assert.Single(host.Whisparr.Requests, sent => sent.Address.Host == "stashdb.org");
        Assert.Equal(
            $$$"""{"page":1,"per_page":1,"sort":"DATE","direction":"DESC","{{{scope}}}":{"value":["{{{First}}}","{{{Second}}}"],"modifier":"INCLUDES"}}""",
            asked.Json!["variables"]!["input"]!.ToJsonString());
    }

    [Fact]
    public async Task AStudioWithTwoIdsOfTheSourceIsNotCounted()
    {
        await using var host = await WhisparrSyncHost.StartAsync();
        var studio = await host.Library.StudioAsync(First);
        await host.LinkStudioAsync(studio, Second, "https://stashdb.org/graphql");

        Assert.Equal(
            new SceneCountView(null, NotCounted: 1, MetadataSource.StashDb), await CountAsync(host, "studio", studio));
        Assert.DoesNotContain(host.Whisparr.Requests, sent => sent.Address.Host == "stashdb.org");
    }

    // ThePornDB answers for one entity at a time, and does not know the last one.
    [Theory]
    [InlineData("studio")]
    [InlineData("performer")]
    public async Task ThePornDbCountsAreAddedUpForTheEntitiesItAnswersFor(string kind)
    {
        await using var host = await StartWithThePornDbAsync(kind, First, Second);
        host.Whisparr.ProviderSceneCount = 40;
        int[] ids =
        [
            await host.Library.AddAsync(kind, First, ThePornDb),
            await host.Library.AddAsync(kind, Second, ThePornDb),
            await host.Library.AddAsync(kind, "44444444-4444-4444-8444-444444444449", ThePornDb),
        ];

        Assert.Equal(
            new SceneCountView(80, NotCounted: 1, MetadataSource.ThePornDb), await CountAsync(host, kind, ids));
    }

    [Theory]
    [InlineData(5, 200, 1)]
    [InlineData(6, null, 7)]
    public async Task ThePornDbIsNotAskedAboutMoreThanAFew(int identified, int? scenes, int notCounted)
    {
        string[] known = [.. Enumerable.Range(1, identified).Select(at => $"44444444-4444-4444-8444-44444444444{at}")];
        await using var host = await StartWithThePornDbAsync("studio", known);
        host.Whisparr.ProviderSceneCount = 40;
        List<int> ids = [await host.Library.StudioAsync()];
        foreach (var id in known)
        {
            ids.Add(await host.Library.StudioAsync(id, ThePornDb));
        }

        var view = await CountAsync(host, "studio", [.. ids]);

        Assert.Equal(new SceneCountView(scenes, notCounted, MetadataSource.ThePornDb), view);
        Assert.Equal(
            scenes is null ? 0 : 2 * identified,
            host.Whisparr.Requests.Count(sent => sent.Address.Host == "api.theporndb.net"));
    }

    [Fact]
    public async Task ASourceThatRefusesTheKeyGivesNoNumber()
    {
        await using var host = await WhisparrSyncHost.StartAsync();
        host.Configuration.Scraping.MetadataServers.Single().ApiKey = "another-key";
        var studio = await host.Library.StudioAsync(First);

        Assert.Equal(
            new SceneCountView(null, NotCounted: 1, MetadataSource.StashDb), await CountAsync(host, "studio", studio));
    }

    // Whisparr alone says which source it uses, so nothing is asked of either.
    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task WithoutTheSourceOfWhisparrThereIsNoNumber(bool connected)
    {
        await using var host = await WhisparrSyncHost.StartAsync(connected);
        host.Whisparr.Answering = _ => WhisparrDouble.Lost();
        var studio = await host.Library.StudioAsync(First);

        Assert.Equal(new SceneCountView(null, NotCounted: 1, Source: null), await CountAsync(host, "studio", studio));
        Assert.DoesNotContain(host.Whisparr.Requests, sent => sent.Address.Host == "stashdb.org");
    }

    // Without a limit of the route, the request would run into its own and be sent once more.
    [Fact]
    public async Task ASourceThatDoesNotAnswerInTimeGivesNoNumber()
    {
        var clock = new WaitingClock();
        await using var host = await WhisparrSyncHost.StartAsync(clock: clock);
        var studio = await host.Library.StudioAsync(First);
        var held = host.Whisparr.HoldBack(HttpMethod.Post, "/graphql");
        clock.OnWait = () => held.Asked;

        var view = await CountAsync(host, "studio", studio);

        Assert.Equal(new SceneCountView(null, NotCounted: 1, MetadataSource.StashDb), view);
        Assert.Single(host.Whisparr.Requests, sent => sent.Address.Host == "stashdb.org");
    }

    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    private static async Task<WhisparrSyncHost> StartWithThePornDbAsync(string kind, params string[] known)
    {
        var host = await WhisparrSyncHost.StartAsync();
        host.TakeScenesFromThePornDb();
        foreach (var id in known)
        {
            host.Whisparr.ProvidersKnow(
                kind == "studio" ? WhisparrEntityKind.Studio : WhisparrEntityKind.Performer, "Example " + id, id);
        }

        return host;
    }

    private static Task<SceneCountView> CountAsync(WhisparrSyncHost host, string kind, params int[] entityIds)
        => host.PostAsync<SceneCountView>($"entity/{kind}/scene-count", new { entityIds });
}
