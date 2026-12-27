using System.Net;
using System.Text.Json.Nodes;
using WhisparrSync.Contracts;
using WhisparrSync.Tests.TestSupport;
using WhisparrSync.Whisparr;

namespace WhisparrSync.Tests.Whisparr;

// Where Whisparr records a held scene is changed so that it finds Cove's link there. Whether Whisparr
// then moves the files themselves is decided by what the request carries.
public sealed class EntityFolderMoveTests
{
    private const string BuiltFolder = WhisparrDouble.RootFolder + "/.wsync/" + ExampleLibrary.OwnedScene;

    // Whisparr writes the scene's file record anew under the new folder and the old name, which is a
    // path nothing holds. Reading the folder again puts that right.
    [Fact]
    public async Task ASceneWithAFileIsReadAndUpdatedAndItsFolderIsReadAgain()
    {
        await using var host = await StartAsync(hasFile: true);
        var id = IdOf(host);

        await LinkAsync(host);

        Assert.Equal(
            [
                $"GET movie/{id} ",
                $"PUT movie/{id} ",
                $"POST command {{\"movieId\":{id},\"name\":\"RescanMovie\"}}",
            ],
            Move(host).Select(sent => $"{sent} {(sent.Method == HttpMethod.Post ? sent.Body : null)}"));
    }

    // The attach that follows would import the file a second time after a read of the folder.
    [Fact]
    public async Task ASceneWithNoFileIsNotReadAgainSoTheAttachIsItsOnlyImport()
    {
        await using var host = await StartAsync(hasFile: false);

        await LinkAsync(host);

        Assert.Equal([HttpMethod.Get, HttpMethod.Put], Move(host).Select(sent => sent.Method));
        Assert.Single(host.Whisparr.SceneFiles);
    }

    // The path is what moves the scene: Whisparr accepts a root folder alone and moves nothing. The
    // rest is sent back as it was read, or Whisparr would drop the tags and the profile. With no word
    // about files the bytes stay where they are, which was measured on a real Whisparr.
    [Fact]
    public async Task TheUpdateIsWhatWasReadWithTheFolderChangedAndNoWordAboutMovingFiles()
    {
        await using var host = await StartAsync(hasFile: true);
        var held = host.Whisparr.Scenes[0];
        held["tags"] = new JsonArray(4, 9);
        var expected = held.DeepClone();
        expected["path"] = BuiltFolder;
        expected["rootFolderPath"] = WhisparrDouble.RootFolder;

        await LinkAsync(host);

        var update = Move(host).Single(sent => sent.Method == HttpMethod.Put);
        Assert.Equal(expected.ToJsonString(), update.Json!.ToJsonString());
        Assert.Empty(update.Address.Query);
    }

    // "null" and a path that is no text are successes, so taken as they stand they would count as a move
    // that happened.
    [Theory]
    [InlineData("GET", HttpStatusCode.NotFound, "{}")]
    [InlineData("GET", HttpStatusCode.OK, "null")]
    [InlineData("GET", HttpStatusCode.OK, """{"path":7}""")]
    [InlineData("PUT", HttpStatusCode.BadRequest, "[]")]
    public async Task AMoveWhisparrDidNotMakeStopsThereAndNothingIsImported(
        string method, HttpStatusCode status, string answer)
    {
        await using var host = await StartAsync(hasFile: true);
        host.Whisparr.Answering = sent => sent.Is(new HttpMethod(method), $"movie/{IdOf(host)}")
            ? WhisparrDouble.Json(status, answer)
            : null;

        var said = await LinkAsync(host);

        Assert.Equal(method, Move(host)[^1].Method.Method);
        Assert.EndsWith(", 0 imported by Whisparr, 1 scene not confirmed by Whisparr.", said, StringComparison.Ordinal);
    }

    // Cove's own paths have forward slashes, and a Whisparr on Windows does not find a path that mixes
    // the two. The folder this product built is sent as it is, because its last part names the scene.
    [Theory]
    [InlineData("/library/rootA/Tushy", "/library/rootB", null, "/library/rootB/Tushy", "/library/rootB")]
    [InlineData("/library/rootA/Tushy/", "/library/rootB/", null, "/library/rootB/Tushy", "/library/rootB")]
    [InlineData(
        "/library/rootA/Tushy", "/library/rootB", "/library/rootB/.tree/4628",
        "/library/rootB/.tree/4628", "/library/rootB")]
    [InlineData(@"D:\MediaA\Tushy", "D:/MediaB", null, @"D:\MediaB\Tushy", @"D:\MediaB")]
    [InlineData(@"D:\MediaA\Tushy", "D:/MediaB", "D:/MediaB/.tree/4628", @"D:\MediaB\.tree\4628", @"D:\MediaB")]
    public void TheNewFolderIsSpelledAsWhisparrSpellsTheOldOne(
        string held, string root, string? built, string path, string rootSent)
        => Assert.Equal((path, rootSent), MovedEntityFolder.Composed(held, root, built));

    private static async Task<WhisparrSyncHost> StartAsync(bool hasFile)
    {
        var host = await ExampleLibrary.StartAsync(held: true);
        if (hasFile)
        {
            var scene = host.Whisparr.Scenes[0];
            host.Whisparr.HoldsFile(scene, scene["path"]!.GetValue<string>() + "/other.mp4", 41);
        }

        host.Whisparr.Forget();
        return host;
    }

    private static async Task<string> LinkAsync(WhisparrSyncHost host)
    {
        await host.PostAsync<SceneLinkEnqueued>("scene/1/link-file");
        return (await host.RunJobsAsync()).Summaries[^1];
    }

    // What the move itself sent. A command after it imports the link.
    private static List<SentRequest> Move(WhisparrSyncHost host)
        => [.. host.Whisparr.Requests.Where(sent => sent.Route == $"movie/{IdOf(host)}"
            || (sent.Route == "command" && sent.Json!["name"]!.GetValue<string>() != "ManualImport"))];

    private static int IdOf(WhisparrSyncHost host) => host.Whisparr.Scenes[0]["id"]!.GetValue<int>();
}
