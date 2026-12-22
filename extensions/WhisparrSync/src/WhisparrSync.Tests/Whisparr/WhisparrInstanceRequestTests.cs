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

        await client.AddSceneAsync(SceneForeignId, monitored: false, Defaults, TestCt);
        await client.RefreshCatalogueAsync(WhisparrEntityKind.Studio, 11, TestCt);

        Assert.Equal(2, handler.Requests.Count);
        Assert.Equal(HttpMethod.Post, handler.Requests[0].Method);
        Assert.Equal("/api/v5/movie", handler.Requests[0].Path);
        Assert.Equal("/api/v5/command", handler.Requests[1].Path);

        var add = Assert.IsType<JsonObject>(JsonNode.Parse(handler.Requests[0].Body));
        Assert.Equal(
            "sceneOnly",
            Assert.IsType<JsonObject>(add["addOptions"])["monitor"]!.GetValue<string>());
        Assert.False(add["monitored"]!.GetValue<bool>());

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

    [Fact]
    public async Task TrackingAHeldEntityNamesItAndWantsNoSceneTheSyncBringsIn()
    {
        var handler = BodyRecordingHandler.Answering(HttpStatusCode.Accepted, "[]");
        using var http = new HttpClient(handler);
        var client = TestWhisparrClient.Over(http, handler);

        await client.TrackHeldStudioAsync(4, TestCt);
        await client.TrackHeldPerformerAsync(11, TestCt);

        Assert.Equal(
            ["/api/v5/studio/editor", "/api/v5/performer/editor"],
            handler.Requests.Select(request => request.Path));
        Assert.Equal(
            [
                """{"studioIds":[4],"monitored":true,"whisparrMonitorNewItems":false,"searchOnAdd":false,"afterDate":""}""",
                """{"performerIds":[11],"monitored":true,"whisparrMonitorNewItems":false}""",
            ],
            handler.Requests.Select(request => request.Body));
    }

    // A tracked studio's card agrees with its monitor button.
    [Fact]
    public async Task ATrackedStudioRowIsAHeldCardThatIsNotMonitored()
    {
        const string Tracked = "44e8ac11-9ed4-42e5-a9f4-bc2c138a5a6e";
        const string Monitored = "9f0d6f27-1f3a-4a5f-8b21-6b2d3a5f9c10";
        var handler = BodyRecordingHandler.Answering(HttpStatusCode.OK, $$"""
            [{"foreignId":"{{Tracked}}","monitored":true,"whisparrMonitorNewItems":false},
             {"foreignId":"{{Monitored}}","monitored":true,"whisparrMonitorNewItems":true}]
            """);
        using var http = new HttpClient(handler);
        var client = TestWhisparrClient.Over(http, handler);

        var cards = await client.ReadHeldEntitiesAsync(
            WhisparrEntityKind.Studio, [Tracked, Monitored], TestCt);

        Assert.False(cards[Tracked].Monitored);
        Assert.True(cards[Monitored].Monitored);
    }

    [Fact]
    public async Task TheReflectOwnedReadAndTheAttachReachTheirOwnRoutes()
    {
        var handler = BodyRecordingHandler.Answering(HttpStatusCode.OK, "[]");
        using var http = new HttpClient(handler);
        var client = TestWhisparrClient.Over(http, handler);

        await client.ReadHardlinkSettingAsync(TestCt);
        await client.AttachOwnedFilesAsync(new JsonArray(new JsonObject { ["path"] = "/config/library/a.mp4" }), TestCt);

        Assert.Equal("/api/v5/config/mediamanagement", handler.Requests[0].Path);
        Assert.Equal(HttpMethod.Get, handler.Requests[0].Method);

        Assert.Equal("/api/v5/command", handler.Requests[1].Path);
        Assert.Equal(HttpMethod.Post, handler.Requests[1].Method);
        var attach = Assert.IsType<JsonObject>(JsonNode.Parse(handler.Requests[1].Body));
        Assert.Equal("ManualImport", attach["name"]!.GetValue<string>());
        Assert.Equal("copy", attach["importMode"]!.GetValue<string>());
    }

    [Fact]
    public async Task TheCatalogueReadCheckOnlyReadsTheCommandList()
    {
        var handler = BodyRecordingHandler.Answering(HttpStatusCode.OK, "[]");
        using var http = new HttpClient(handler);
        var client = TestWhisparrClient.Over(http, handler);

        Assert.False(await client.IsCatalogueReadPendingAsync(WhisparrEntityKind.Studio, 44, TestCt));

        var request = Assert.Single(handler.Requests);
        Assert.Equal(HttpMethod.Get, request.Method);
        Assert.Equal("/api/v5/command", request.Path);
    }

    // The row is the shape a live instance answered on its command list, with the name, the status
    // and the body's ids set by each case. The status is the instance's lowercase enum name, and the
    // body carries the ids under the command's own member.
    [Theory]
    [InlineData("RefreshStudios", "started", "studioIds", 44, WhisparrEntityKind.Studio, true)]
    [InlineData("RefreshStudios", "queued", "studioIds", 44, WhisparrEntityKind.Studio, true)]
    [InlineData("RefreshStudios", "completed", "studioIds", 44, WhisparrEntityKind.Studio, false)]
    [InlineData("RefreshStudios", "started", "studioIds", 45, WhisparrEntityKind.Studio, false)]
    [InlineData("RefreshPerformers", "started", "performerIds", 44, WhisparrEntityKind.Studio, false)]
    [InlineData("RefreshPerformers", "started", "performerIds", 44, WhisparrEntityKind.Performer, true)]
    [InlineData("RefreshMovie", "started", "movieIds", 44, WhisparrEntityKind.Studio, false)]
    public async Task OnlyAQueuedOrRunningReadNamingTheEntityIsPending(
        string name, string status, string idsMember, int named, WhisparrEntityKind kind, bool pending)
    {
        var handler = BodyRecordingHandler.Answering(
            HttpStatusCode.OK, "[" + CommandRow("RefreshMonitoredDownloads", "completed", "studioIds", 44)
                + "," + CommandRow(name, status, idsMember, named) + "]");
        using var http = new HttpClient(handler);
        var client = TestWhisparrClient.Over(http, handler);

        Assert.Equal(pending, await client.IsCatalogueReadPendingAsync(kind, 44, TestCt));
    }

    [Theory]
    [InlineData(HttpStatusCode.InternalServerError, "[]")]
    [InlineData(HttpStatusCode.OK, "not json")]
    public async Task ACommandListThatCannotBeReadClaimsNothing(HttpStatusCode status, string answer)
    {
        var handler = BodyRecordingHandler.Answering(status, answer);
        using var http = new HttpClient(handler);
        var client = TestWhisparrClient.Over(http, handler);

        Assert.Null(await client.IsCatalogueReadPendingAsync(WhisparrEntityKind.Studio, 44, TestCt));
    }

    private static string CommandRow(string name, string status, string idsMember, int id)
        => $$"""
            {"name":"{{name}}","commandName":"Refresh","body":{"{{idsMember}}":[{{id}}],
             "sendUpdatesToClient":true,"updateScheduledTask":false,"requiresDiskAccess":false,
             "isExclusive":false,"isTypeExclusive":false,"isLongRunning":false,"name":"{{name}}",
             "trigger":"manual","suppressMessages":false},
             "priority":"normal","status":"{{status}}","result":"unknown",
             "queued":"2026-12-09T22:54:10Z","trigger":"manual","sendUpdatesToClient":true,
             "updateScheduledTask":false,"id":7600}
            """;

    // The editor applies only the members a body carries, so a body naming a monitored flag would
    // change what the instance wants.
    [Fact]
    public async Task ListingPerformersSendsTheIdsAndTheVisibilityAloneThenRefreshesThem()
    {
        var handler = BodyRecordingHandler.Answering(HttpStatusCode.Accepted, "[]");
        using var http = new HttpClient(handler);
        var client = TestWhisparrClient.Over(http, handler);

        await client.ListPerformersAsync([11, 12], TestCt);
        await client.RefreshPerformersAsync([11, 12], TestCt);

        Assert.Equal(HttpMethod.Put, handler.Requests[0].Method);
        Assert.Equal("/api/v5/performer/editor", handler.Requests[0].Path);
        Assert.True(JsonNode.DeepEquals(
            JsonNode.Parse("""{"performerIds":[11,12],"visibility":"visible"}"""),
            JsonNode.Parse(handler.Requests[0].Body)));

        Assert.Equal(HttpMethod.Post, handler.Requests[1].Method);
        Assert.Equal("/api/v5/command", handler.Requests[1].Path);
        var refresh = Assert.IsType<JsonObject>(JsonNode.Parse(handler.Requests[1].Body));
        Assert.Equal("RefreshPerformers", refresh["name"]!.GetValue<string>());
        Assert.True(JsonNode.DeepEquals(JsonNode.Parse("[11,12]"), refresh["performerIds"]));
    }

    // The rows are the shape the performer list route answers, cut to the members read.
    [Fact]
    public async Task APerformerListRowSaysWhetherThePerformerIsHidden()
    {
        var handler = BodyRecordingHandler.Answering(
            HttpStatusCode.OK,
            """
            [{"id":11,"foreignId":"performer-a","monitored":false,"visibility":"hidden"},
             {"id":12,"foreignId":"performer-b","monitored":false,"visibility":"visible"}]
            """);
        using var http = new HttpClient(handler);
        var client = TestWhisparrClient.Over(http, handler);

        var held = await client.ReadHeldEntitiesAsync(
            WhisparrEntityKind.Performer, ["performer-a", "performer-b"], TestCt);

        Assert.Equal("/api/v5/performer/list", Assert.Single(handler.Requests).Path);
        Assert.Equal((11, true), (held["performer-a"].InstanceId, held["performer-a"].Hidden));
        Assert.Equal((12, false), (held["performer-b"].InstanceId, held["performer-b"].Hidden));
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
