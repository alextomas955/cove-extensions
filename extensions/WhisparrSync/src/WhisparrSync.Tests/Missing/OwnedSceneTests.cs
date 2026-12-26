using WhisparrSync.Contracts;
using WhisparrSync.Tests.TestSupport;

namespace WhisparrSync.Tests.Missing;

// Which scenes of a list Cove already holds, read by the identifier Whisparr's own provider gave them.
public sealed class OwnedSceneTests
{
    private const string ThePornDb = "https://theporndb.net/graphql";

    // Cove can store one provider under several spellings of its address.
    [Theory]
    [InlineData("https://stashdb.org/graphql", true)]
    [InlineData("https://stashdb.org/graphql/", true)]
    [InlineData("stashdb.org", true)]
    [InlineData(ThePornDb, false)]
    public async Task ASceneIsHeldWhereItsIdentifierIsFromTheProviderOfWhisparr(string endpoint, bool held)
    {
        await using var host = await StartAsync(ExampleLibrary.OwnedScene);
        await host.Library.SceneAsync(ExampleLibrary.OwnedScene, endpoint: endpoint);

        Assert.Equal(held ? 0 : 1, (await host.MissingPageAsync()).Cards.Count);
    }

    // The library is asked by the identifiers of the list, a part of it at a time, so what a page costs
    // does not grow with the library.
    [Fact]
    public async Task TheLibraryIsAskedForTheScenesOfTheListInParts()
    {
        await using var host = await StartAsync([.. Enumerable.Range(0, 501).Select(at => $"scene-{at:000}")]);
        await host.Library.SceneAsync("scene-000");
        await host.Library.SceneAsync("scene-500");
        await host.Library.SceneAsync("another");
        using var queries = new WatchedQueries(host, "\"v\".\"RemoteId\"");

        Assert.Equal(499, (await host.MissingPageAsync()).CatalogueSize);

        Assert.Equal([500, 1], queries.Asked);
    }

    // A studio and a performer have their videos through different tables. A video that has an
    // identifier from the other provider alone, or a blank one, cannot be matched either.
    [Theory]
    [InlineData("studio")]
    [InlineData("performer")]
    public async Task ThePageSaysHowManyVideosOfTheEntityCannotBeMatched(string kind)
    {
        await using var host = await StartAsync(ExampleLibrary.OtherScene);
        await host.Library.SceneAsync("a", 1, 1, "https://stashdb.org/graphql/");
        await host.Library.SceneAsync("b", 1, 1);
        await host.Library.SceneAsync("c", 1, 1, ThePornDb);
        await host.Library.SceneAsync(" ", 1, 1);
        await host.Library.SceneAsync(null, 1, 1);
        await host.Library.SceneAsync("of another");

        Assert.Equal(new MissingUnmatchedVideos(3, 5, "stashdb.org"), (await host.MissingPageAsync(kind)).UnmatchedVideos);
    }

    [Fact]
    public async Task ThePageSaysNothingOfThemWhereEveryVideoIsMatchedOrNothingIsMissing()
    {
        await using var host = await StartAsync(ExampleLibrary.OtherScene);
        await host.Library.SceneAsync("a", 1);
        Assert.Null((await host.MissingPageAsync()).UnmatchedVideos);

        await host.Library.SceneAsync(null, 1);
        await host.Library.SceneAsync(ExampleLibrary.OtherScene, 1);
        Assert.Null((await host.MissingPageAsync()).UnmatchedVideos);
    }

    private static async Task<WhisparrSyncHost> StartAsync(params string[] scenes)
    {
        var host = await WhisparrSyncHost.StartAsync();
        await host.Library.StudioAsync(ExampleLibrary.Studio);
        await host.Library.PerformerAsync(ExampleLibrary.Performer);
        host.Whisparr.HoldsStudio(ExampleLibrary.Studio);
        host.Whisparr.HoldsPerformer(ExampleLibrary.Performer);
        foreach (var id in scenes)
        {
            host.Whisparr.Holds(host.Whisparr.Knows(id, ExampleLibrary.Studio, [ExampleLibrary.Performer]));
        }

        return host;
    }
}
