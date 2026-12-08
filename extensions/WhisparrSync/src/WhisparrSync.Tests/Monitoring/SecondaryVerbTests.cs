using System.Net;
using System.Net.Http.Json;
using System.Text.Json.Nodes;
using WhisparrSync.Contracts;
using WhisparrSync.Tests.Invariants;
using WhisparrSync.Tests.TestSupport;
using WhisparrSync.Whisparr;

namespace WhisparrSync.Tests.Monitoring;

// No search is executed here. The fixture instance reports no indexer and no download client, so a
// search that did start could find nothing. The grabbing verb is asserted on the body it composes.
// A command payload naming an id member the command does not declare is accepted and does nothing,
// so the id member each command binds is the subject.
public sealed class SecondaryVerbTests
{
    private const string SceneForeignId = "3c0a6b21-9f7d-4c58-a3e2-71b0d4f5e8a9";

    private static readonly AddDefaults Defaults = new(4, "/config/library");

    private static CancellationToken TestCt => TestContext.Current.CancellationToken;

    // Presence is asserted apart from the value: an absent member and a false one read the same off
    // a value, and the instance's default for the absent case is not this product's to rely on.
    [Fact]
    public void TheSceneAddSuppressesAcquisitionAndNamesTheSceneOnlyMonitorTypeAndTheManualAddMethod()
    {
        var body = ComposedBody.Of(WhisparrBodyProjector.AddScene(SceneForeignId, Defaults));
        var addOptions = Assert.IsType<JsonObject>(body["addOptions"]);

        Assert.True(addOptions.ContainsKey("searchForMovie"));
        Assert.False(addOptions["searchForMovie"]!.GetValue<bool>());

        // The scene resource declares its acquisition flag inside the add-options member and declares
        // no top-level one, so a top-level flag here would be a member the instance discards.
        Assert.False(body.ContainsKey("searchOnAdd"));

        Assert.Equal("sceneOnly", addOptions["monitor"]!.GetValue<string>());
        Assert.Equal("manual", addOptions["addMethod"]!.GetValue<string>());
    }

    [Fact]
    public void EveryComposedSceneAddCarriesTheRootTheTagsAndAUsableProfile()
    {
        var body = ComposedBody.Of(WhisparrBodyProjector.AddScene(SceneForeignId, Defaults));

        Assert.Equal(SceneForeignId, body["foreignId"]!.GetValue<string>());
        Assert.Equal("/config/library", body["rootFolderPath"]!.GetValue<string>());
        Assert.Empty(Assert.IsType<JsonArray>(body["tags"]));
        Assert.Equal(4, body["qualityProfileId"]!.GetValue<int>());
        Assert.True(body["monitored"]!.GetValue<bool>());

        // The instance accepts a zero profile and echoes it back, and the scene then monitors and can
        // never acquire anything.
        Assert.Throws<ArgumentOutOfRangeException>(
            () => ComposedBody.Of(WhisparrBodyProjector.AddScene(SceneForeignId, new AddDefaults(0, "/config/library"))));
    }

    // A payload naming the wrong id member is answered as created and does nothing, so what is
    // asserted is the composed body rather than any status.
    [Fact]
    public void TheRefreshCommandNamesTheIdArrayOfItsKind()
    {
        var studio = WhisparrBodyProjector.RefreshCatalogue(WhisparrEntityKind.Studio, 1);
        var performer = WhisparrBodyProjector.RefreshCatalogue(WhisparrEntityKind.Performer, 1);

        Assert.Equal("RefreshStudios", studio.Name);
        Assert.Equal(
            [1], Assert.IsType<JsonArray>(studio.Payload["studioIds"]).Select(id => id!.GetValue<int>()));
        Assert.Equal("RefreshPerformers", performer.Name);
        Assert.Equal(
            [1],
            Assert.IsType<JsonArray>(performer.Payload["performerIds"]).Select(id => id!.GetValue<int>()));
    }

    // Every index rather than the last: a grab issued before the adds would be just as acquiring.
    // Paired with the acting assertion, so a run that contacted the instance not at all cannot
    // satisfy the emptiness half.
    [Fact]
    public async Task AWholeAddAllMissingRunHoldsNoGrabbingVerbAtAnyPosition()
    {
        var client = Recorder();

        foreach (var scene in new[] { SceneForeignId, "5b1f7c33-0000-4000-8000-0000000000ab" })
        {
            await client.AddSceneAsync(scene, Defaults, TestCt);
        }

        await client.RefreshCatalogueAsync(WhisparrEntityKind.Studio, 1, TestCt);

        Assert.Contains(
            client.Verbs, verb => OutboundSeam.VerbClassByMember[verb] == WhisparrVerbClass.Act);
        Assert.All(
            client.Verbs,
            verb => Assert.NotEqual(WhisparrVerbClass.Grab, OutboundSeam.VerbClassByMember[verb]));

        // One bounded call per scene, driven by the set handed in rather than by anything the library
        // holds, plus the one refresh that makes the registrations visible.
        Assert.Equal(
            2,
            client.Acting.Count(
                call => call.Verb == nameof(IWhisparrClient.AddSceneAsync)));
        Assert.Single(
            client.Acting,
            call => call.Verb == nameof(IWhisparrClient.RefreshCatalogueAsync));
    }

    // Read off a stub below the client rather than off the recording client.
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

    // A per-scene add needs no second shape, and a batch that fails part-way is harder to report
    // honestly than a sequence of per-scene outcomes.
    [Fact]
    public void TheBatchedAddFormIsNotComposableAnywhereInThisProduct()
        => Assert.DoesNotContain(
            "movie/import",
            string.Join('\n', OutboundSeamTypes.DeclaredLiterals()),
            StringComparison.Ordinal);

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

    // Read off a stub below the client. A payload naming the wrong id member is answered as created
    // and does nothing, so a status says nothing about whether the right shape was sent.
    [Fact]
    public async Task TheSearchBodyIsComposedInsideTheSeam()
    {
        var handler = BodyRecordingHandler.Answering(HttpStatusCode.Created, EmptyEntity);
        using var http = new HttpClient(handler);
        var grabbing = TestWhisparrClient.Over(http, handler);

        await grabbing.SearchMonitoredAsync(WhisparrEntityKind.Studio, [4], TestCt);

        var request = Assert.Single(handler.Requests);
        Assert.Equal("/api/v5/command", request.Path);
        var studio = Assert.IsType<JsonObject>(JsonNode.Parse(request.Body));
        Assert.Equal("StudiosSearch", studio["name"]!.GetValue<string>());
        Assert.Equal([4], Assert.IsType<JsonArray>(studio["studioIds"]).Select(id => id!.GetValue<int>()));
    }

    // Driven through the mounted route rather than through a projector: the function stating the
    // rule is private to the API, so a projector call would assert something no user reaches.
    [Fact]
    public async Task ASearchOnAnEntityTheInstanceDoesNotHoldStatesThatRatherThanTheInstanceRefusing()
    {
        await using var host = await AbsentEntityHost();
        var studioId = await host.SeedStudioAsync(
            MonitorHost.StoredEndpoint, MonitorHost.StudioRemoteIdValue);

        var answered = await host.Http.PostAsync(
            host.RouteFor("studio", studioId, "search-all-monitored"), content: null, TestCt);
        answered.EnsureSuccessStatusCode();
        var view = (await answered.Content.ReadFromJsonAsync<EntityMonitoringView>(TestCt))!;

        Assert.Equal(MonitorRefusalKind.InstanceHoldsNoSuchEntity, view.Refusal);
        Assert.DoesNotContain(
            nameof(IWhisparrClient.SearchMonitoredAsync), host.Client.Verbs);
    }

    // The expected kind is written out rather than read off the other route, so the two are pinned
    // separately and a change to one is reported.
    [Fact]
    public async Task AddAllMissingOnAnEntityTheInstanceDoesNotHoldStatesThatRatherThanTheInstanceRefusing()
    {
        await using var host = await AbsentEntityHost();
        var studioId = await host.SeedStudioAsync(
            MonitorHost.StoredEndpoint, MonitorHost.StudioRemoteIdValue);

        var enqueued = await host.AddAllMissingViewAsync("studio", studioId);

        Assert.Equal(MonitorRefusalKind.InstanceHoldsNoSuchEntity, enqueued.Refusal);
        Assert.Null(enqueued.JobId);
    }

    private const string EmptyEntity = """{"id":1}""";

    private static RecordingWhisparrClient Recorder()
        => new RecordingWhisparrClient()
            .Answering(nameof(IWhisparrClient.AddSceneAsync), RecordingWhisparrClient.Json(201, """{"id":11}"""))
            .Answering(nameof(IWhisparrClient.RefreshCatalogueAsync), RecordingWhisparrClient.Json(201, """{"id":11}"""));

    // The instance answers the held read as not holding the entity. The stored 404 is the instance's
    // own answer rather than one this product composed, which is what makes the reading a fact read
    // off the wire.
    private static async Task<MonitorHost> AbsentEntityHost()
    {
        var host = await MonitorHost.CreateAsync();
        host.Client.Answering(
            nameof(IWhisparrClient.ReadStudioAsync), MonitorHost.Json(404, EmptyEntity));
        return host;
    }
}
