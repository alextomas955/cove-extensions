using System.Net;
using System.Text.Json.Nodes;
using WhisparrSync.Contracts;
using WhisparrSync.Tests.TestSupport;
using WhisparrSync.Whisparr;

namespace WhisparrSync.Tests.Whisparr;

// Read off a stub below the client rather than off the recording client. A payload naming the wrong
// id member is answered as created and does nothing, so a status says nothing about whether the
// right shape was sent.
public sealed class WhisparrInstanceRequestTests
{
    private const string SceneForeignId = "3c0a6b21-9f7d-4c58-a3e2-71b0d4f5e8a9";

    private static readonly AddDefaults Defaults = new(4, "/config/library");

    private static CancellationToken TestCt => TestContext.Current.CancellationToken;

    [Fact]
    public async Task TheSceneAddAndTheRefreshReachTheirOwnRoutesWithTheComposedBodies()
    {
        var handler = BodyRecordingHandler.Answering(HttpStatusCode.Created, """{"id":11}""");
        using var http = new HttpClient(handler);
        var client = TestWhisparrClient.Over(http, handler);

        await client.AddSceneAsync(SceneForeignId, Defaults, TestCt);
        await client.RefreshCatalogueAsync(WhisparrEntityKind.Studio, 11, TestCt);

        Assert.Equal(2, handler.Requests.Count);
        Assert.Equal(HttpMethod.Post, handler.Requests[0].Method);
        Assert.Equal("/api/v5/movie", handler.Requests[0].Path);
        Assert.Equal("/api/v5/command", handler.Requests[1].Path);

        var add = Assert.IsType<JsonObject>(JsonNode.Parse(handler.Requests[0].Body));
        Assert.Equal(
            "sceneOnly",
            Assert.IsType<JsonObject>(add["addOptions"])["monitor"]!.GetValue<string>());

        var refresh = Assert.IsType<JsonObject>(JsonNode.Parse(handler.Requests[1].Body));
        Assert.Equal("RefreshStudios", refresh["name"]!.GetValue<string>());
        Assert.Equal([11], Assert.IsType<JsonArray>(refresh["studioIds"]).Select(id => id!.GetValue<int>()));
    }

    // The instance defaults whisparrMonitorNewItems to true, so a track add that dropped it would
    // mark every scene of the entity wanted.
    [Fact]
    public async Task TheTrackAddsReachTheirOwnRoutesWantingNoSceneTheSyncBringsIn()
    {
        var handler = BodyRecordingHandler.Answering(HttpStatusCode.Created, """{"id":11}""");
        using var http = new HttpClient(handler);
        var client = TestWhisparrClient.Over(http, handler);

        await client.TrackStudioCatalogueAsync(SceneForeignId, Defaults, TestCt);
        await client.TrackPerformerCatalogueAsync(SceneForeignId, Defaults, TestCt);

        Assert.Equal(
            ["/api/v5/studio", "/api/v5/performer"],
            handler.Requests.Select(request => request.Path));
        Assert.All(
            handler.Requests,
            request =>
            {
                var body = Assert.IsType<JsonObject>(JsonNode.Parse(request.Body));
                Assert.True(body["monitored"]!.GetValue<bool>());
                Assert.False(body["whisparrMonitorNewItems"]!.GetValue<bool>());
                Assert.False(body["searchOnAdd"]!.GetValue<bool>());
            });
    }

    // The folder travels as a query value and never as a route segment, so a folder name cannot
    // change which route is issued.
    [Fact]
    public async Task TheReflectOwnedReadsAndTheAttachReachTheirOwnRoutes()
    {
        var handler = BodyRecordingHandler.Answering(HttpStatusCode.OK, "[]");
        using var http = new HttpClient(handler);
        var client = TestWhisparrClient.Over(http, handler);

        await client.ReadHardlinkSettingAsync(TestCt);
        await client.ListImportableFilesAsync("/config/library/Vixen & Co", TestCt);
        await client.AttachOwnedFilesAsync(new JsonArray(new JsonObject { ["path"] = "/config/library/a.mp4" }), TestCt);

        Assert.Equal("/api/v5/config/mediamanagement", handler.Requests[0].Path);
        Assert.Equal(HttpMethod.Get, handler.Requests[0].Method);

        // The separator, the space and the ampersand are all escaped, so a directory name carrying
        // one names no other route and starts no second query value. The instance was measured
        // resolving this spelling and the percent-encoded-space spelling to the same folder, so the
        // pin is on escaping having happened rather than on which of the two forms it produced.
        Assert.Equal("/api/v5/manualimport", handler.Requests[1].Path);
        Assert.Contains(
            "folder=%2fconfig%2flibrary%2fVixen+%26+Co", handler.Targets[1], StringComparison.Ordinal);

        Assert.Equal("/api/v5/command", handler.Requests[2].Path);
        Assert.Equal(HttpMethod.Post, handler.Requests[2].Method);
        var attach = Assert.IsType<JsonObject>(JsonNode.Parse(handler.Requests[2].Body));
        Assert.Equal("ManualImport", attach["name"]!.GetValue<string>());
        Assert.Equal("copy", attach["importMode"]!.GetValue<string>());
    }

    [Fact]
    public async Task TheSearchBodyIsComposedInsideTheSeam()
    {
        var handler = BodyRecordingHandler.Answering(HttpStatusCode.Created, """{"id":1}""");
        using var http = new HttpClient(handler);
        var grabbing = TestWhisparrClient.Over(http, handler);

        await grabbing.SearchMonitoredAsync(WhisparrEntityKind.Studio, [4], TestCt);

        var request = Assert.Single(handler.Requests);
        Assert.Equal("/api/v5/command", request.Path);
        var studio = Assert.IsType<JsonObject>(JsonNode.Parse(request.Body));
        Assert.Equal("StudiosSearch", studio["name"]!.GetValue<string>());
        Assert.Equal([4], Assert.IsType<JsonArray>(studio["studioIds"]).Select(id => id!.GetValue<int>()));
    }
}
