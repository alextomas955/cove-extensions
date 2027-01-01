using System.Text.Json.Nodes;
using Cove.Core.Entities;
using Cove.Core.Interfaces;
using WhisparrSync.Contracts;
using WhisparrSync.Identity;
using WhisparrSync.Tests.TestSupport;

namespace WhisparrSync.Tests.Syncing;

// The order is read off the lookups that reach Whisparr, one for each scene.
public sealed class LibrarySceneWalkTests
{
    private const string StashDbInFull = "https://stashdb.org/graphql";

    // The two other folders come first by name, and one of them is the first library path in Cove, in
    // another letter case. No folder is at either path, and Whisparr has no root folder there.
    [Fact]
    public async Task TheScenesInALibraryFolderWhisparrReachesAreOfferedFirstAndNoSceneIsLeftOut()
    {
        await using var host = await WhisparrSyncHost.StartSetUpAsync();
        var library = LibraryOf(host);
        var before = library.Insert(library.LastIndexOf('/') + 1, "0-");
        host.Configuration.CovePaths.Insert(0, new CovePath { Path = before.ToUpperInvariant() + "AWAY" });
        await AddSceneAsync(host, "under-no-library-path", before + "away too/a");
        await AddSceneAsync(host, "out-of-reach", before + "away/a");
        await AddSceneAsync(host, "with-no-file");
        await AddSceneAsync(host, "in-reach", library + "/a");
        await AddSceneAsync(host, "at-its-top", library);

        await SyncAsync(host);

        Assert.Equal(
            ["with-no-file", "at-its-top", "in-reach", "out-of-reach", "under-no-library-path"],
            Offered(host));
        Assert.Equal(["with-no-file", "in-reach"], Added(host));
    }

    // Cove takes one library path inside another, and either spelling of it.
    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task ASceneInALibraryFolderInsideAnotherIsOfferedOnce(bool innerFirst)
    {
        await using var host = await WhisparrSyncHost.StartSetUpAsync();
        var inner = LibraryOf(host).ToUpperInvariant() + "/MEDIA/";
        host.Configuration.CovePaths.Insert(innerFirst ? 0 : 1, new CovePath { Path = inner });
        await AddSceneAsync(host, "inside-both", LibraryOf(host) + "/media/a");

        await SyncAsync(host);

        Assert.Equal(["inside-both"], Offered(host));
    }

    [Fact]
    public async Task ALibraryFolderInsideAnEarlierOneIsReachedInTheOrderOfItsName()
    {
        await using var host = await WhisparrSyncHost.StartSetUpAsync();
        var library = LibraryOf(host);
        host.Configuration.CovePaths.Add(new CovePath { Path = library + "/media" });
        await AddSceneAsync(host, "beside-it", library + "/a");
        await AddSceneAsync(host, "inside-both", library + "/media/a");

        await SyncAsync(host);

        Assert.Equal(["beside-it", "inside-both"], Offered(host));
    }

    // One of the two folders has the other's name at the start of its own, and one has no scene that can be
    // matched. The last scene has a file in both of the others.
    [Fact]
    public async Task EachSceneIsOfferedOnceWhateverTheNamesOfTheFoldersAre()
    {
        await using var host = await WhisparrSyncHost.StartSetUpAsync();
        var library = LibraryOf(host);
        await AddSceneAsync(host, "first", library + "/a");
        await AddSceneAsync(host, "second", library + "/a");
        await AddSceneAsync(host, "third", library + "/a b");
        await host.Library.FileAsync(library + "/a a/unmatched.mp4", await host.Library.SceneAsync());
        var twice = await AddSceneAsync(host, "twice", library + "/a b");
        await host.AddFileAsync(library + "/a/twice.mp4", twice);

        var said = await SyncAsync(host);

        Assert.Equal(["first", "second", "twice", "third"], Added(host));
        Assert.StartsWith("4 scenes added. ", said, StringComparison.Ordinal);
    }

    [Fact]
    public async Task MoreLibraryPathsAskTheLibraryNoMoreOftenForTheIdsOfItsScenes()
    {
        Assert.Equal(await AskedWithAsync(morePaths: 0), await AskedWithAsync(morePaths: 5));

        static async Task<int> AskedWithAsync(int morePaths)
        {
            await using var host = await WhisparrSyncHost.StartSetUpAsync();
            await AddSceneAsync(host, "the-scene", LibraryOf(host) + "/a");
            for (var path = 0; path < morePaths; path++)
            {
                host.Configuration.CovePaths.Add(new CovePath { Path = $"/library-{path}" });
            }

            using var queries = new WatchedQueries(host, "\"video_remote_ids\"");
            await SyncAsync(host);
            return queries.Asked.Count;
        }
    }

    // The two read the library in different ways, and a user compares them.
    [Fact]
    public async Task ARunOffersTheScenesTheCountSaidItWould()
    {
        await using var host = await WhisparrSyncHost.StartSetUpAsync();
        await AddSceneAsync(host, "in-a-folder", LibraryOf(host) + "/a");
        await AddSceneAsync(host, "with-no-file");
        await AddSceneAsync(host, "spelled-in-full", LibraryOf(host) + "/a", StashDbInFull);
        var twice = await AddSceneAsync(host, "spelled-twice", LibraryOf(host) + "/b");
        await using (var db = host.NewContext())
        {
            db.Add(new VideoRemoteId { VideoId = twice, Endpoint = StashDbInFull, RemoteId = "of-the-same-scene" });
            await db.SaveChangesAsync(Ct);
        }

        await AddSceneAsync(host, "of-the-other-source", LibraryOf(host) + "/a", IdentityEndpoint.ThePornDb);
        await host.Library.SceneAsync();
        await host.Library.SceneAsync(" ");
        host.Whisparr.Knows("of-the-same-scene");

        await host.PostAsync<SyncEnqueued>("sync/preview");
        await host.RunJobsAsync();
        var counted = (await host.GetAsync<SyncPreviewRead>("sync/preview")).View!;
        await SyncAsync(host);

        string[] offered = ["in-a-folder", "of-the-same-scene", "spelled-in-full", "spelled-twice", "with-no-file"];
        Assert.Equal(offered, Added(host).Order(StringComparer.Ordinal));
        Assert.Equal(offered.Length, counted.NotYetThere);
        Assert.Equal(3, counted.Skipped);
    }

    [Theory]
    [InlineData("studio")]
    [InlineData("performer")]
    public async Task ARunForOneStudioOrPerformerLinksOnlyTheFilesOfItsOwnScenes(string kind)
    {
        await using var host = await WhisparrSyncHost.StartSetUpAsync();
        var library = LibraryOf(host);
        host.Whisparr.HoldsStudio("the-studio");
        host.Whisparr.HoldsPerformer("the-performer");
        var studio = await host.Library.StudioAsync("the-studio");
        var performer = await host.Library.PerformerAsync("the-performer");
        var own = await host.Library.SceneAsync(
            "own", kind == "studio" ? studio : null, kind == "performer" ? performer : null);
        var other = await host.Library.SceneAsync(
            "other", kind == "studio" ? null : studio, kind == "performer" ? null : performer);
        host.Whisparr.Holds(host.Whisparr.Knows("own", "the-studio", ["the-performer"]));
        host.Whisparr.Holds(host.Whisparr.Knows("other", "the-studio", ["the-performer"]));
        await host.AddFileAsync(library + "/shared/own.mp4", own);
        await host.AddFileAsync(library + "/shared/other.mp4", other);

        await host.LinkEntityAsync(kind);

        Assert.Equal(
            WhisparrDouble.RootFolder + "/shared/own.mp4",
            Assert.Single(host.Whisparr.SceneFiles)["path"]!.GetValue<string>());
    }

    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    // The folder Whisparr reaches, wherever a case has put it in Cove's list.
    private static string LibraryOf(WhisparrSyncHost host)
        => host.Configuration.CovePaths.Select(path => path.Path).Single(Directory.Exists);

    // Records the scene, and a file in the folder where one is named. The file is there where the folder is in
    // the library folder of this disk.
    private static async Task<int> AddSceneAsync(
        WhisparrSyncHost host, string remoteId, string? folder = null, string endpoint = LibrarySeed.StashDb)
    {
        host.Whisparr.Knows(remoteId);
        var scene = await host.Library.SceneAsync(remoteId, endpoint: endpoint);
        if (folder is not null)
        {
            if (folder.StartsWith(LibraryOf(host), StringComparison.Ordinal))
            {
                await host.AddFileAsync($"{folder}/{remoteId}.mp4", scene);
            }
            else
            {
                await host.Library.FileAsync($"{folder}/{remoteId}.mp4", scene);
            }
        }

        return scene;
    }

    private static async Task<string> SyncAsync(WhisparrSyncHost host)
        => (await host.SyncLibraryAsync()).Summaries[^1];

    private static List<string> Added(WhisparrSyncHost host)
        => [.. host.Whisparr.Writes
            .Where(sent => sent.Is(HttpMethod.Post, "movie"))
            .Select(sent => sent.Json!["foreignId"]!.GetValue<string>())];

    private static List<string> Offered(WhisparrSyncHost host)
        => [.. host.Whisparr.Requests
            .Where(sent => sent.Is(HttpMethod.Post, "movie/list"))
            .Select(sent => JsonNode.Parse(sent.Body!)!.AsArray())
            .Where(ids => ids.Count == 1)
            .Select(ids => ids[0]!.GetValue<string>())
            .Distinct()];
}
