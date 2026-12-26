using System.Collections.Concurrent;
using System.Diagnostics;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Diagnostics;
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

        Assert.Equal(held ? 0 : 1, (await PageAsync(host, "studio")).Cards.Count);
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
        await using var db = host.NewContext();
        using var queries = new IdentifierQueries(db.Database.GetConnectionString()!);

        Assert.Equal(499, (await PageAsync(host, "studio")).CatalogueSize);

        Assert.Equal([500, 1], queries.Asked);
    }

    // A studio and a performer have their videos through different tables. A video that has an
    // identifier from the other provider alone cannot be matched either.
    [Theory]
    [InlineData("studio")]
    [InlineData("performer")]
    public async Task ThePageSaysHowManyVideosOfTheEntityCannotBeMatched(string kind)
    {
        await using var host = await StartAsync(ExampleLibrary.OtherScene);
        await host.Library.SceneAsync("a", 1, 1, "https://stashdb.org/graphql/");
        await host.Library.SceneAsync("b", 1, 1);
        await host.Library.SceneAsync("c", 1, 1, ThePornDb);
        await host.Library.SceneAsync(null, 1, 1);
        await host.Library.SceneAsync();

        Assert.Equal(new MissingUnmatchedVideos(2, 4, "stashdb.org"), (await PageAsync(host, kind)).UnmatchedVideos);
    }

    [Fact]
    public async Task ThePageSaysNothingOfThemWhereEveryVideoIsMatchedOrNothingIsMissing()
    {
        await using var host = await StartAsync(ExampleLibrary.OtherScene);
        await host.Library.SceneAsync("a", 1);
        Assert.Null((await PageAsync(host, "studio")).UnmatchedVideos);

        await host.Library.SceneAsync(null, 1);
        await host.Library.SceneAsync(ExampleLibrary.OtherScene, 1);
        Assert.Null((await PageAsync(host, "studio")).UnmatchedVideos);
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

    private static Task<MissingPageView> PageAsync(WhisparrSyncHost host, string kind)
        => host.GetAsync<MissingPageView>($"entity/{kind}/1/missing");

    // The entity framework tells the whole process of every query. The ones kept are those sent to the
    // database of this case that look for identifiers.
    private sealed class IdentifierQueries : IObserver<DiagnosticListener>, IObserver<KeyValuePair<string, object?>>, IDisposable
    {
        private readonly string _database;
        private readonly List<IDisposable> _subscriptions = [];
        private readonly ConcurrentQueue<int> _asked = new();

        public IdentifierQueries(string database)
        {
            _database = database;
            _subscriptions.Add(DiagnosticListener.AllListeners.Subscribe(this));
        }

        /// <summary>How many identifiers each query named, in the order they were sent.</summary>
        public IReadOnlyList<int> Asked => [.. _asked];

        public void OnNext(DiagnosticListener value)
        {
            if (value.Name == DbLoggerCategory.Name)
            {
                _subscriptions.Add(value.Subscribe(this));
            }
        }

        public void OnNext(KeyValuePair<string, object?> value)
        {
            if (value.Value is CommandExecutedEventData { Command: var command, Context: { } context }
                && context.Database.GetConnectionString() == _database
                && command.CommandText.Contains("\"v\".\"RemoteId\"", StringComparison.Ordinal))
            {
                _asked.Enqueue(command.Parameters.Count);
            }
        }

        public void OnCompleted()
        {
        }

        public void OnError(Exception error)
        {
        }

        public void Dispose() => _subscriptions.ForEach(subscription => subscription.Dispose());
    }
}
