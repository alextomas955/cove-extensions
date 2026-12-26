using System.Net;
using System.Text.Json.Nodes;
using WhisparrSync.Contracts;
using WhisparrSync.Tests.TestSupport;

namespace WhisparrSync.Tests.Whisparr;

// One request of each kind, as it reaches Whisparr. A body that names the wrong id member is answered
// as created and does nothing, so an answer does not show that the right request was sent.
public sealed class WhisparrInstanceRequestTests
{
    // Whisparr accepts stashIds and foreignId here too, and ignores both: it answers every scene it has.
    [Fact]
    public async Task ASceneIsAskedForByItsStashIdAndByNothingElse()
    {
        await using var host = await StartAsync(held: true);

        await host.GetAsync<SceneDetailView>("scene/1");

        Assert.Equal(
            "/api/v5/movie?stashId=" + ExampleLibrary.OwnedScene,
            Sent(host, HttpMethod.Get, "movie").Address.PathAndQuery);
    }

    // The performer was added by somebody else after Whisparr was read, and Whisparr answers a conflict.
    [Fact]
    public async Task AnAddWhisparrAnswersWithAConflictIsARefusal()
    {
        await using var host = await StartAsync(held: false);
        host.Whisparr.Arriving = sent =>
        {
            if (sent.Is(HttpMethod.Post, "performer"))
            {
                host.Whisparr.HoldsPerformer(ExampleLibrary.Performer);
            }

            return Task.CompletedTask;
        };

        var view = await host.PostAsync<EntityMonitoringView>("entity/performer/1/monitor", new { scope = "allScenes" });

        Assert.Equal(MonitorRefusalKind.InstanceRefused, view.Refusal);
    }

    // Without the slash at its end Whisparr reads the folder as a part of a name, and lists its parent.
    [Fact]
    public async Task AFolderIsAskedForWithASlashAtItsEndAndWithItsFiles()
    {
        await using var host = await WhisparrSyncHost.StartAsync();
        await host.AddFileAsync(host.AddLibraryFolder() + "/Blue Harbor/scene.mp4");

        await host.GetAsync<SetupCheckView>("setup");

        Assert.StartsWith(
            "/api/v5/filesystem?path=%2Fconfig%2Flibrary%2FBlue%20Harbor%2F&includeFiles=true&",
            host.Whisparr.Requests.First(sent => sent.Is(HttpMethod.Get, "filesystem")).Address.PathAndQuery,
            StringComparison.Ordinal);
    }

    [Fact]
    public async Task ASceneTheLibraryHoldsIsAddedAloneAndUnmonitored()
    {
        await using var host = await StartAsync(held: false);

        await host.PostAsync<SceneActionResult>("scene/1/add");

        var body = Sent(host, HttpMethod.Post, "movie").Json!;
        Assert.Equal(ExampleLibrary.OwnedScene, body["foreignId"]!.GetValue<string>());
        Assert.False(body["monitored"]!.GetValue<bool>());
        Assert.Equal("sceneOnly", body["addOptions"]!["monitor"]!.GetValue<string>());
    }

    // Whisparr takes whisparrMonitorNewItems as true where an add leaves it out, and would then want
    // every scene it reads in.
    [Theory]
    [InlineData("studio")]
    [InlineData("performer")]
    public async Task TrackingAnEntityWhisparrDoesNotHoldAddsItAndWantsNoSceneOfIt(string kind)
    {
        await using var host = await StartAsync(held: false);

        await host.PostAsync<MissingTrackResult>($"entity/{kind}/1/missing/track", new { mode = "trackOnly" });

        var body = Sent(host, HttpMethod.Post, kind).Json!;
        Assert.True(body["monitored"]!.GetValue<bool>());
        Assert.False(body["whisparrMonitorNewItems"]!.GetValue<bool>());
        Assert.False(body["searchOnAdd"]!.GetValue<bool>());
    }

    [Theory]
    [InlineData(
        "studio",
        """{"studioIds":[ID],"monitored":true,"whisparrMonitorNewItems":false,"searchOnAdd":false,"afterDate":""}""",
        """{"studioIds":[ID],"name":"RefreshStudios"}""")]
    [InlineData(
        "performer",
        """{"performerIds":[ID],"monitored":true,"whisparrMonitorNewItems":false}""",
        """{"performerIds":[ID],"name":"RefreshPerformers"}""")]
    public async Task TrackingAHeldEntityNamesItOnceForTheEditAndOnceForTheRefresh(
        string kind, string edit, string refresh)
    {
        await using var host = await StartAsync(held: true, monitored: false);
        var row = (kind == "studio" ? host.Whisparr.Studios : host.Whisparr.Performers)[0];

        await host.PostAsync<MissingTrackResult>($"entity/{kind}/1/missing/track", new { mode = "trackOnly" });

        Assert.Equal(
            [Naming(edit, row), Naming(refresh, row)], host.Whisparr.Writes.Select(sent => sent.Body));
    }

    // Whisparr takes a search that names no scene, and searches for nothing.
    [Theory]
    [InlineData("scene/1/search", """{"movieIds":[ID],"name":"MoviesSearch"}""")]
    [InlineData("entity/studio/1/search-all-monitored", """{"studioIds":[ID],"name":"StudiosSearch"}""")]
    [InlineData("entity/performer/1/search-all-monitored", """{"performerIds":[ID],"name":"PerformersSearch"}""")]
    public async Task ASearchNamesWhatItSearchesFor(string below, string search)
    {
        await using var host = await StartAsync(held: true);
        var searched = below.Split('/')[^3] switch
        {
            "studio" => host.Whisparr.Studios,
            "performer" => host.Whisparr.Performers,
            _ => host.Whisparr.Scenes,
        };

        (await host.Http.PostAsync(host.Route(below), null, TestContext.Current.CancellationToken))
            .EnsureSuccessStatusCode();

        Assert.Equal(Naming(search, searched[0]), Sent(host, HttpMethod.Post, "command").Body);
    }

    // The editor applies each member a body has, so one that names the monitored flag would change what
    // Whisparr wants.
    [Fact]
    public async Task AHiddenPerformerIsMadeVisibleWithNothingElseChangedAndIsThenRefreshed()
    {
        await using var host = await StartAsync(held: true);
        var hidden = host.Whisparr.Performers.Single(row => row["visibility"]!.GetValue<string>() == "hidden");

        await host.LinkEntityAsync("studio");

        Assert.Equal(
            Naming("""{"performerIds":[ID],"visibility":"visible"}""", hidden),
            Sent(host, HttpMethod.Put, "performer/editor").Body);
        Assert.Contains(
            Naming("""{"performerIds":[ID],"name":"RefreshPerformers"}""", hidden),
            host.Whisparr.Writes.Select(sent => sent.Body));
    }

    [Fact]
    public async Task ALinkedFileIsHandedOverAsACopySoWhisparrDoesNotMoveIt()
    {
        await using var host = await StartAsync(held: true);

        await host.LinkEntityAsync("studio");

        var import = Assert.Single(
            host.Whisparr.Writes, sent => sent.Json?["name"]?.GetValue<string>() == "ManualImport").Json!;
        Assert.Equal("copy", import["importMode"]!.GetValue<string>());
        Assert.Equal(
            host.Whisparr.Scenes[0]["id"]!.GetValue<int>(), import["files"]![0]!["movieId"]!.GetValue<int>());
    }

    // The link job waits while Whisparr still reads the scenes of the entity it links. The case ends
    // the command when it is asked about a second time.
    [Theory]
    [InlineData("RefreshStudios", "started", "studioIds", 0, "studio", true)]
    [InlineData("RefreshStudios", "queued", "studioIds", 0, "studio", true)]
    [InlineData("RefreshStudios", "completed", "studioIds", 0, "studio", false)]
    [InlineData("RefreshStudios", "started", "studioIds", 99, "studio", false)]
    [InlineData("RefreshPerformers", "started", "performerIds", 0, "studio", false)]
    [InlineData("RefreshPerformers", "started", "performerIds", 0, "performer", true)]
    [InlineData("RefreshMovie", "started", "movieIds", 0, "studio", false)]
    public async Task OnlyAQueuedOrRunningReadThatNamesTheEntityIsWaitedFor(
        string name, string status, string ids, int otherBy, string kind, bool waits)
    {
        await using var host = await StartAsync(held: true, clock: new WakesAtOnce());
        var entity = (kind == "studio" ? host.Whisparr.Studios : host.Whisparr.Performers)[0];
        var command = host.Whisparr.HoldsCommand(name, ids, entity["id"]!.GetValue<int>() + otherBy, status);
        var asked = 0;
        host.Whisparr.Answering = sent =>
        {
            if (sent.Is(HttpMethod.Get, "command") && ++asked == 2)
            {
                command["status"] = "completed";
            }

            return null;
        };

        await host.LinkEntityAsync(kind);

        Assert.Equal(waits ? 2 : 1, asked);
        Assert.Single(host.Whisparr.SceneFiles);
    }

    // Whisparr lists every command there, and a row that cannot be read says nothing of the others.
    [Fact]
    public async Task ACommandThatNamesItsStudioByAWordDoesNotHideTheReadThatIsWaitedFor()
    {
        await using var host = await StartAsync(held: true, clock: new WakesAtOnce());
        var studio = host.Whisparr.Studios[0]["id"]!.GetValue<int>();
        var odd = host.Whisparr.HoldsCommand("RefreshStudios", "studioIds", studio, "started");
        odd["body"]!["studioIds"] = new JsonArray("every");
        var read = host.Whisparr.HoldsCommand("RefreshStudios", "studioIds", studio, "started");
        var asked = 0;
        host.Whisparr.Answering = sent =>
        {
            if (sent.Is(HttpMethod.Get, "command") && ++asked == 2)
            {
                read["status"] = "completed";
            }

            return null;
        };

        await host.LinkEntityAsync("studio");

        Assert.Equal(2, asked);
    }

    [Theory]
    [InlineData(HttpStatusCode.InternalServerError, "[]")]
    [InlineData(HttpStatusCode.OK, "not json")]
    public async Task ACommandListThatCannotBeReadDoesNotHoldTheRun(HttpStatusCode status, string answer)
    {
        await using var host = await StartAsync(held: true);
        host.Whisparr.Answering = sent => sent.Is(HttpMethod.Get, "command")
            ? WhisparrDouble.Json(status, answer)
            : null;

        await host.LinkEntityAsync("studio");

        Assert.Single(host.Whisparr.SceneFiles);
    }

    // The worker walks the history back to where it ended last. In another order, or with the scenes
    // left out, it stops at once or imports nothing.
    [Fact]
    public async Task TheHistoryIsAskedForNewestFirstAndWithItsScenes()
    {
        await using var host = await StartAsync(held: true, clock: new MovableClock(DateTimeOffset.UtcNow));

        await RunningWorker.RunOnePassAsync(host);

        Assert.Equal(
            "/api/v5/history?page=1&pageSize=50&sortKey=date&sortDirection=descending&includeMovie=true",
            Sent(host, HttpMethod.Get, "history").Address.PathAndQuery);
    }

    // A base address with a path is what a reverse proxy gives. The queue is asked by hand and the rest
    // through the generated client, and each puts its address together in its own way.
    [Fact]
    public async Task EveryRequestGoesBelowThePathOfTheSavedAddressWithTheKey()
    {
        await using var host = await StartAsync(held: true);
        var scene = host.Whisparr.Scenes[0].ToJsonString();
        await host.MoveConnectionAsync(WhisparrDouble.Address + "/whisparr");
        host.Whisparr.Answering = sent => sent.Address.AbsolutePath switch
        {
            "/whisparr/api/v5/config/metadatasource" => Ok(host.Whisparr.MetadataSource.ToJsonString()),
            "/whisparr/api/v5/movie" => Ok($"[{scene}]"),
            "/whisparr/api/v5/exclusions" or "/whisparr/api/v5/qualityprofile" => Ok("[]"),
            "/whisparr/api/v5/queue" => Ok("""{"records":[]}"""),
            _ => null,
        };

        var view = await host.GetAsync<SceneDetailView>("scene/1");

        Assert.Equal(SceneRefusalKind.None, view.Refusal);
        Assert.Equal(5, host.Whisparr.Requests.Count);
        Assert.All(host.Whisparr.Requests, sent => Assert.Equal(WhisparrDouble.ApiKey, sent.ApiKey));

        static HttpResponseMessage Ok(string body) => WhisparrDouble.Json(HttpStatusCode.OK, body);
    }

    private static async Task<WhisparrSyncHost> StartAsync(
        bool held, bool monitored = true, TimeProvider? clock = null)
    {
        var host = await ExampleLibrary.StartAsync(held, monitored, clock);
        host.Whisparr.Forget();
        return host;
    }

    private static SentRequest Sent(WhisparrSyncHost host, HttpMethod method, string route)
        => Assert.Single(host.Whisparr.Requests, sent => sent.Is(method, route));

    private static string Naming(string body, JsonObject row)
        => body.Replace("ID", row["id"]!.ToJsonString(), StringComparison.Ordinal);
}
