using System.Net;
using System.Text.Json.Nodes;
using WhisparrSync.Contracts;
using WhisparrSync.Tests.TestSupport;
using WhisparrSync.Whisparr;

namespace WhisparrSync.Tests.Missing;

// Whisparr's list of a studio is held for a short time, so that a page turn does not read it again.
public sealed class HeldCatalogueTests
{
    [Theory]
    [InlineData("", 59, 1)]
    [InlineData("", 61, 2)]
    [InlineData("?fresh=true", 0, 2)]
    public async Task TheListIsReadAgainAfterAMinuteOrWhereTheReaderAsksForIt(string query, int seconds, int reads)
    {
        var clock = new MovableClock(DateTimeOffset.UnixEpoch);
        await using var host = await StartAsync(clock);

        await host.MissingPageAsync();
        clock.Advance(TimeSpan.FromSeconds(seconds));
        await host.MissingPageAsync(query: query);

        Assert.Equal(reads, ReadsOf(host).Count());
    }

    // The tab reads its page again while a scene downloads, and ThePornDB takes few requests.
    [Theory]
    [InlineData("", 59, 1)]
    [InlineData("", 61, 2)]
    [InlineData("?fresh=true", 0, 2)]
    public async Task WhatThePornDbSaysOfTheListIsHeldAsLongAsTheList(string query, int seconds, int reads)
    {
        var clock = new MovableClock(DateTimeOffset.UnixEpoch);
        await using var host = await WhisparrSyncHost.StartAsync(clock: clock);
        host.TakeScenesFromThePornDb();
        host.Whisparr.ProvidersKnow(WhisparrEntityKind.Studio, "Example", ExampleLibrary.Studio);
        await host.Library.StudioAsync(ExampleLibrary.Studio, "theporndb.net/graphql");
        host.Whisparr.HoldsStudio(ExampleLibrary.Studio);
        host.Whisparr.Holds(host.Whisparr.Knows("pictured", ExampleLibrary.Studio));
        host.Whisparr.Holds(host.Whisparr.Knows("bare", ExampleLibrary.Studio));
        host.Whisparr.ThePornDbScenes["pictured"] = new JsonObject { ["poster"] = "https://pictures.example/one" };
        host.Whisparr.ProviderScenes.AddRange(["pictured", "bare", "left-out"]);
        host.Whisparr.ProviderSceneCount = 3;
        host.Whisparr.Excludes("left-out");

        var first = await host.MissingPageAsync();
        clock.Advance(TimeSpan.FromSeconds(seconds));
        var again = await host.MissingPageAsync(query: query);

        Assert.Equal((3, true), (again.ProviderCatalogueCount, again.OnlyExcludedAreUnlisted));
        Assert.Equal(["https://pictures.example/one"], again.Cards.Select(card => card.CoverUrl).OfType<string>());
        Assert.Equal(first.Cards.Select(card => card.CoverUrl), again.Cards.Select(card => card.CoverUrl));
        Assert.Equal(
            [reads, reads, reads, reads],
            new[] { "/scenes/pictured?", "/scenes/bare?", "/scenes?page=1&per_page=1&", "/scenes?page=1&per_page=100&" }.Select(asked
                => host.Whisparr.Requests.Count(
                    sent => $"{sent.Address.AbsolutePath}?{sent.Address.Query.TrimStart('?')}".StartsWith(asked, StringComparison.Ordinal))));
    }

    // ThePornDB lists scenes by an identifier of its own. The count and the list each ask for it once,
    // however many pages the list has.
    [Fact]
    public async Task EveryPageOfTheThePornDbListIsReadWithOneConversionOfTheStudiosId()
    {
        await using var host = await WhisparrSyncHost.StartAsync();
        host.TakeScenesFromThePornDb();
        host.Whisparr.ProvidersKnow(WhisparrEntityKind.Studio, "Example", ExampleLibrary.Studio);
        await host.Library.StudioAsync(ExampleLibrary.Studio, "theporndb.net/graphql");
        host.Whisparr.HoldsStudio(ExampleLibrary.Studio);
        host.Whisparr.Holds(host.Whisparr.Knows("listed", ExampleLibrary.Studio));
        host.Whisparr.ProviderScenes.Add("listed");
        for (var scene = 0; scene < 200; scene++)
        {
            host.Whisparr.ProviderScenes.Add($"left-out-{scene}");
            host.Whisparr.Excludes($"left-out-{scene}");
        }

        host.Whisparr.ProviderSceneCount = host.Whisparr.ProviderScenes.Count;

        Assert.True((await host.MissingPageAsync()).OnlyExcludedAreUnlisted);

        var asked = host.Whisparr.Requests.Select(sent => sent.Address)
            .Where(address => address.Host == "api.theporndb.net").ToList();
        Assert.Equal(3, asked.Count(address => address.Query.Contains("per_page=100&", StringComparison.Ordinal)));
        Assert.Equal(2, asked.Count(address => address.AbsolutePath == $"/sites/{ExampleLibrary.Studio}"));
    }

    // The list has the row numbers of one Whisparr, and a card action sends one of them. Behind one
    // reverse proxy two of them differ in the path alone.
    [Fact]
    public async Task AnotherWhisparrIsAskedForItsOwnList()
    {
        await using var host = await StartAsync();
        host.Whisparr.AnswersBelowAnyPath();

        foreach (var path in new[] { "/one", "/two" })
        {
            await host.MoveConnectionAsync(WhisparrDouble.Address + path);
            Assert.Single((await host.MissingPageAsync()).Cards);
        }

        Assert.Equal(["/one", "/two"], ReadsOf(host).Select(sent => sent.Address.AbsolutePath[..4]));
    }

    // The page was reading the list when the user stopped monitoring a scene in it. Held, that list
    // would show the scene as monitored for another minute.
    [Theory]
    [InlineData(false, 1)]
    [InlineData(true, 2)]
    public async Task AListReadBeforeAChangeIsNotHeldAfterIt(bool changed, int reads)
    {
        await using var host = await StartAsync();
        await host.FinishSetupAsync();
        var works = host.Whisparr.HoldBack(HttpMethod.Get, $"studio/{ExampleLibrary.Studio}/works");

        var drawn = host.MissingPageAsync();
        await works.Asked;
        if (changed)
        {
            var said = await host.PostAsync<MissingSceneActionResult>(
                $"entity/studio/1/missing/{ExampleLibrary.OtherScene}/unmonitor");
            Assert.Equal(WhisparrEntityState.Unmonitored, said.State);
        }

        host.Whisparr.Forget();
        works.Release();
        await drawn;
        var again = await host.MissingPageAsync();

        Assert.Equal(reads - 1, ReadsOf(host).Count());
        Assert.Equal(
            changed ? WhisparrEntityState.Unmonitored : WhisparrEntityState.Monitored,
            Assert.Single(again.Cards).State);
    }

    // Asked again, Whisparr would send the same list, and Cove would read all of it to refuse it.
    [Fact]
    public async Task AListThatIsTooLongIsRefusedAndNotAskedForAgain()
    {
        await using var host = await StartAsync();
        var rows = string.Join(',', Enumerable.Range(0, WhisparrInstance.MaxCatalogueScenes + 1)
            .Select(at => $$"""{"foreignId":"s{{at}}"}"""));
        host.Whisparr.Answering = sent => IsRead(sent) ? WhisparrDouble.Json(HttpStatusCode.OK, $"[{rows}]") : null;

        foreach (var page in new[] { await host.MissingPageAsync(), await host.MissingPageAsync() })
        {
            Assert.Equal(MissingRefusalKind.WhisparrCatalogueTooLarge, page.Refusal);
            Assert.Empty(page.Cards);
        }

        Assert.Single(ReadsOf(host));
    }

    private static async Task<WhisparrSyncHost> StartAsync(TimeProvider? clock = null)
    {
        var host = await WhisparrSyncHost.StartAsync(clock: clock);
        await host.Library.StudioAsync(ExampleLibrary.Studio);
        host.Whisparr.HoldsStudio(ExampleLibrary.Studio);
        host.Whisparr.Holds(host.Whisparr.Knows(ExampleLibrary.OtherScene, ExampleLibrary.Studio));
        return host;
    }

    private static IEnumerable<SentRequest> ReadsOf(WhisparrSyncHost host) => host.Whisparr.Requests.Where(IsRead);

    private static bool IsRead(SentRequest sent) => sent.Address.AbsolutePath.EndsWith("/works", StringComparison.Ordinal);
}
