using Cove.Core.Entities;
using WhisparrSync.Contracts;
using WhisparrSync.Tests.TestSupport;

namespace WhisparrSync.Tests.Library;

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

    // A movie has no id of a scene, and needs none.
    [Fact]
    public async Task AMovieIsNoVideoThatCannotBeMatched()
    {
        await using var host = await WhisparrSyncHost.StartSetUpAsync();
        var studio = await host.Library.StudioAsync(ExampleLibrary.Studio);
        host.Whisparr.HoldsStudio(ExampleLibrary.Studio);
        host.Whisparr.Holds(host.Whisparr.Knows(ExampleLibrary.OtherScene, ExampleLibrary.Studio));
        await host.Library.SceneAsync(null, studio);
        var movie = await host.TakeMovieAsync(host.Whisparr.HoldsMovie());
        await host.Library.ChangeAsync<Video>(movie, video => video.StudioId = studio);

        Assert.Equal(new MissingUnmatchedVideos(1, 1, "stashdb.org"), (await host.MissingPageAsync()).UnmatchedVideos);
    }

    // The file of the movie is not the file of the scene, so the user still has to get that one.
    [Fact]
    public async Task ASceneWhoseIdOnlyAMovieHasIsMissing()
    {
        await using var host = await WhisparrSyncHost.StartSetUpAsync();
        await host.Library.StudioAsync(ExampleLibrary.Studio);
        host.Whisparr.HoldsStudio(ExampleLibrary.Studio);
        host.Whisparr.Holds(host.Whisparr.Knows(ExampleLibrary.OwnedScene, ExampleLibrary.Studio));
        await host.GiveSceneIdAsync(await host.TakeMovieAsync(host.Whisparr.HoldsMovie()));

        var page = await host.MissingPageAsync();

        Assert.Equal(ExampleLibrary.OwnedScene, Assert.Single(page.Cards).ProviderSceneId);
        Assert.Equal(1, page.CatalogueSize);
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
