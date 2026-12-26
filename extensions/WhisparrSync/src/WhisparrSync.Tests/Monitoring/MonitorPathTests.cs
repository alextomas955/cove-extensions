using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using System.Text.Json.Nodes;
using WhisparrSync.Contracts;
using WhisparrSync.Tests.TestSupport;
using WhisparrSync.Whisparr;

namespace WhisparrSync.Tests.Monitoring;

// The whole studio monitor path, driven through the mapped route so the route pattern, the kind
// parse, the body binding and the declared gate are the shipped ones. Every case runs against the
// double that records every outbound request's arguments, and each emptiness assertion is paired
// with a send through the same double. What the instance received is read off a stub message
// handler under a real client, because the double stands in above the point the body is composed.
public sealed class MonitorPathTests
{
    [Fact]
    public async Task OneStoredIdentityRowMonitorsTheStudioAndStartsNoSearch()
    {
        await using var host = await MonitorHost.CreateAsync();
        var studioId = await host.SeedStudioAsync(MonitorHost.StoredEndpoint, MonitorHost.StudioRemoteIdValue);

        var view = await host.MonitorAsync(studioId);

        Assert.Equal(MonitorRefusalKind.None, view.Refusal);
        Assert.True(view.Monitored);
        Assert.Equal(WhisparrEntityKind.Studio, view.Kind);

        // The entity is read first, because an entity the instance already holds keeps its own
        // defaults and reading them would only invite sending them.
        Assert.Equal(
            [
                nameof(IWhisparrClient.ReadMetadataSourceAsync),
                nameof(IWhisparrClient.ReadStudioAsync),
                nameof(IWhisparrClient.ReadQualityProfilesAsync),
                nameof(IWhisparrClient.ReadRootFoldersAsync),
                nameof(IWhisparrClient.AddMonitoredStudioAsync),
                nameof(IWhisparrClient.RefreshCatalogueAsync),
                nameof(IWhisparrClient.ReadStudioAsync),
            ],
            host.Client.Verbs);

        // Checked at every position rather than only at the last: a grab issued before the add would
        // be just as acquiring, and an assertion on the final entry would not see it.
        Assert.DoesNotContain(
            host.Client.Verbs,
            verb => OutboundSeam.VerbClassByMember[verb] == WhisparrVerbClass.Grab);

        var add = host.Client.Acting.Single(
            call => call.Verb == nameof(IWhisparrClient.AddMonitoredStudioAsync));
        Assert.Equal(MonitorHost.StudioRemoteIdValue, add.ForeignId);
        Assert.Equal(MonitorScope.FutureScenes, add.Scope);
        Assert.Equal(4, add.Defaults?.QualityProfileId);
        Assert.Equal("/config/library", add.Defaults?.RootFolderPath);
    }

    // Presence is asserted separately from value. An absent member and a false one read the same
    // off a deserialized object, and the instance's own default for the absent case is what
    // this product must never depend on.
    [Fact]
    public async Task TheAddTheInstanceReceivesCarriesTheSuppressionFlagItsResourceDeclares()
    {
        var handler = BodyRecordingHandler.Answering(HttpStatusCode.Created, MonitorHost.AddedStudio);
        using var http = new HttpClient(handler);

        await (TestWhisparrClient.Over(http, handler)).AddMonitoredStudioAsync(MonitorHost.StudioRemoteIdValue,
            MonitorScope.FutureScenes,
            new AddDefaults(4, "/config/library"),
            TestCt);

        var request = Assert.Single(handler.Requests);
        Assert.Equal(HttpMethod.Post, request.Method);
        Assert.Equal("/api/v5/studio", request.Path);

        var body = Assert.IsType<JsonObject>(JsonNode.Parse(request.Body));
        Assert.True(body.ContainsKey("searchOnAdd"));
        Assert.False(body["searchOnAdd"]!.GetValue<bool>());

        // The studio resource declares no add-options member, so one on the wire would be a member
        // the instance discards and this product would be reading a suppression it never applied.
        Assert.False(body.ContainsKey("addOptions"));

        // Both NOT NULL columns with no rule set in front of them: a missing one is answered with a
        // raw database message rather than a validation failure.
        Assert.Equal("/config/library", body["rootFolderPath"]!.GetValue<string>());
        Assert.Empty(Assert.IsType<JsonArray>(body["tags"]));

        Assert.True(body.ContainsKey("afterDate"));
        Assert.True(body["monitored"]!.GetValue<bool>());
        Assert.False(body["moviesMonitored"]!.GetValue<bool>());
        Assert.Equal(4, body["qualityProfileId"]!.GetValue<int>());
    }

    // Presence of the date gate is the whole assertion, because its absence is how the wider
    // scope is expressed. The instance ignores an empty value, so omission is the statement.
    [Theory]
    [InlineData(MonitorScope.AllScenes, false)]
    [InlineData(MonitorScope.FutureScenes, true)]
    public async Task AMonitorNamingNoScopeIsCarriedOutAtTheStoredDefault(
        MonitorScope stored, bool carriesTheDateGate)
    {
        var handler = BodyRecordingHandler.AnsweringInTurn(
            (HttpStatusCode.NotFound, ""),
            (HttpStatusCode.OK, MonitorHost.UnsortedProfiles),
            (HttpStatusCode.OK, MonitorHost.OneRootFolder),
            (HttpStatusCode.Created, MonitorHost.AddedStudio));
        await using var host = await MonitorHost.CreateAsync(bytes: handler, defaultScope: stored);
        var studioId = await host.SeedStudioAsync(
            MonitorHost.StoredEndpoint, MonitorHost.StudioRemoteIdValue);

        await host.MonitorRawAsync(studioId, "{}");

        var add = Assert.Single(handler.Requests, request => request.Path == "/api/v5/studio");
        var body = Assert.IsType<JsonObject>(JsonNode.Parse(add.Body));
        Assert.Equal(carriesTheDateGate, body.ContainsKey("afterDate"));
    }

    [Fact]
    public async Task AScopeTheRequestNamesWinsOverTheStoredDefault()
    {
        var handler = BodyRecordingHandler.AnsweringInTurn(
            (HttpStatusCode.NotFound, ""),
            (HttpStatusCode.OK, MonitorHost.UnsortedProfiles),
            (HttpStatusCode.OK, MonitorHost.OneRootFolder),
            (HttpStatusCode.Created, MonitorHost.AddedStudio));
        await using var host = await MonitorHost.CreateAsync(
            bytes: handler, defaultScope: MonitorScope.AllScenes);
        var studioId = await host.SeedStudioAsync(
            MonitorHost.StoredEndpoint, MonitorHost.StudioRemoteIdValue);

        await host.MonitorRawAsync(studioId, """{"scope":"futureScenes"}""");

        var add = Assert.Single(handler.Requests, request => request.Path == "/api/v5/studio");
        Assert.True(Assert.IsType<JsonObject>(JsonNode.Parse(add.Body)).ContainsKey("afterDate"));
    }

    // The bulk path's per-entity step reads the same stored default, so a selection cannot behave
    // differently from a click.
    [Theory]
    [InlineData(MonitorScope.AllScenes, false)]
    [InlineData(MonitorScope.FutureScenes, true)]
    public async Task ABulkMonitorNamingNoScopeIsCarriedOutAtTheStoredDefault(
        MonitorScope stored, bool carriesTheDateGate)
    {
        var handler = BodyRecordingHandler.AnsweringInTurn(
            (HttpStatusCode.NotFound, ""),
            (HttpStatusCode.OK, MonitorHost.UnsortedProfiles),
            (HttpStatusCode.OK, MonitorHost.OneRootFolder),
            (HttpStatusCode.Created, MonitorHost.AddedStudio));
        await using var host = await MonitorHost.CreateAsync(bytes: handler, defaultScope: stored);
        var studioId = await host.SeedStudioAsync(
            MonitorHost.StoredEndpoint, MonitorHost.StudioRemoteIdValue);

        var enqueued = await host.PostBulkAsync(
            $$"""{"entityType":"studios","verb":"monitor","entityIds":[{{studioId}}]}""");
        enqueued.EnsureSuccessStatusCode();

        // The repeated answer does not read back as a monitored studio, so the one studio fails and the
        // job with it.
        await Assert.ThrowsAsync<InvalidOperationException>(
            () => host.RunEnqueuedBatchAsync(new RecordingJobProgress()));

        var add = Assert.Single(handler.Requests, request => request.Path == "/api/v5/studio");
        var body = Assert.IsType<JsonObject>(JsonNode.Parse(add.Body));
        Assert.Equal(carriesTheDateGate, body.ContainsKey("afterDate"));
    }

    // Every other site answering the not-held kind reads before anything is sent, so its sentence
    // says there was nothing to act on. Here the add left and was accepted, so that sentence would
    // tell a reader nothing happened when the entity may now exist. Driven through the mounted
    // route because the function that chooses the refusal is private to the API.
    [Fact]
    public async Task AnAcceptedAddWhoseReadBackFindsNothingSaysTheChangeWasNotReported()
    {
        await using var host = await MonitorHost.CreateAsync();
        host.Client.Answering(
            nameof(IWhisparrClient.ReadStudioAsync), RecordingWhisparrClient.Json(404, string.Empty));
        var studio = await host.SeedStudioAsync(
            MonitorHost.StoredEndpoint, MonitorHost.StudioRemoteIdValue);

        var view = await host.MonitorAsync(studio);

        Assert.Equal(MonitorRefusalKind.InstanceDidNotReportTheChange, view.Refusal);
        Assert.False(view.Monitored);
        Assert.Contains(nameof(IWhisparrClient.AddMonitoredStudioAsync), host.Client.Verbs);
    }

    // An answer past this product's own read bound names this product as the party that stopped,
    // and that stays true after an accepted write. Collapsing every read-back disagreement into
    // one kind would lose it.
    [Fact]
    public async Task AnAcceptedAddWhoseReadBackIsPastTheReadBoundKeepsThatReason()
    {
        await using var host = await MonitorHost.CreateAsync();
        host.Client.Answering(
            nameof(IWhisparrClient.ReadStudioAsync),
            RecordingWhisparrClient.Json(404, string.Empty),
            new WhisparrResponse(200, "application/json", string.Empty)
            {
                Refusal = MonitorRefusalKind.AnswerTooLargeToRead,
            });
        var studio = await host.SeedStudioAsync(
            MonitorHost.StoredEndpoint, MonitorHost.StudioRemoteIdValue);

        var view = await host.MonitorAsync(studio);

        Assert.Equal(MonitorRefusalKind.AnswerTooLargeToRead, view.Refusal);
    }

    [Fact]
    public async Task AProfileIdOfZeroIsRefusedRatherThanSent()
    {
        await using var host = await MonitorHost.CreateAsync();
        host.Client.Answering(
            nameof(IWhisparrClient.ReadQualityProfilesAsync), RecordingWhisparrClient.Json(200, """[{"id":0,"name":"Any"}]"""));
        var studioId = await host.SeedStudioAsync(MonitorHost.StoredEndpoint, MonitorHost.StudioRemoteIdValue);

        var view = await host.MonitorAsync(studioId);

        Assert.Equal(MonitorRefusalKind.NoQualityProfile, view.Refusal);
        Assert.DoesNotContain(nameof(IWhisparrClient.AddMonitoredStudioAsync), host.Client.Verbs);
    }

    [Fact]
    public async Task AStudioTheInstanceAlreadyHoldsIsNotReadForDefaultsAndIsNotAddedAgain()
    {
        await using var host = await MonitorHost.CreateAsync();
        host.Client.Answering(nameof(IWhisparrClient.ReadStudioAsync), RecordingWhisparrClient.Json(200, MonitorHost.AddedStudio));
        var studioId = await host.SeedStudioAsync(MonitorHost.StoredEndpoint, MonitorHost.StudioRemoteIdValue);

        var view = await host.MonitorAsync(studioId);

        Assert.Equal(MonitorRefusalKind.None, view.Refusal);
        Assert.True(view.Monitored);
        Assert.Equal(
            [nameof(IWhisparrClient.ReadMetadataSourceAsync), nameof(IWhisparrClient.ReadStudioAsync)],
            host.Client.Verbs);
    }

    // A studio the instance holds keeps the date gate it was created with, so monitoring it writes
    // the requested scope beside the flag. Each read-back carries the scope the write set: the view
    // reports what that read says, and the read alone is what tells the write took.
    [Theory]
    [InlineData(
        """{"id":1,"monitored":false}""",
        "futureScenes",
        """{"id":1,"monitored":true,"afterDate":"2026-09-03"}""",
        MonitorScope.FutureScenes)]
    [InlineData(
        """{"id":1,"monitored":false,"afterDate":"2026-09-03"}""",
        "allScenes",
        """{"id":1,"monitored":true}""",
        MonitorScope.AllScenes)]
    public async Task AHeldUnmonitoredStudioIsMonitoredAtTheRequestedScopeInOneWrite(
        string held, string requested, string readBack, MonitorScope scope)
    {
        await using var host = await MonitorHost.CreateAsync();
        host.Client
            .Answering(
                nameof(IWhisparrClient.ReadStudioAsync),
                RecordingWhisparrClient.Json(200, held),
                RecordingWhisparrClient.Json(200, readBack))
            .Answering(nameof(IWhisparrClient.MonitorStudioAtAsync), RecordingWhisparrClient.Json(202, "{}"))
            .Answering(nameof(IWhisparrClient.RefreshCatalogueAsync), RecordingWhisparrClient.Json(201, "{}"));
        var studioId = await host.SeedStudioAsync(MonitorHost.StoredEndpoint, MonitorHost.StudioRemoteIdValue);

        var view = await host.MonitorRawAsync(studioId, $$"""{"scope":"{{requested}}"}""");

        Assert.Equal(MonitorRefusalKind.None, view.Refusal);
        Assert.True(view.Monitored);
        Assert.Equal(scope, view.Scope);
        Assert.Equal(
            [
                nameof(IWhisparrClient.ReadMetadataSourceAsync),
                nameof(IWhisparrClient.ReadStudioAsync),
                nameof(IWhisparrClient.MonitorStudioAtAsync),
                nameof(IWhisparrClient.ReadStudioAsync),
                nameof(IWhisparrClient.RefreshCatalogueAsync),
            ],
            host.Client.Verbs);
        var write = Assert.Single(
            host.Client.Acting, call => call.Verb == nameof(IWhisparrClient.MonitorStudioAtAsync));
        Assert.Equal((1, scope), (write.EntityId, write.Scope));
        var refresh = Assert.Single(
            host.Client.Acting, call => call.Verb == nameof(IWhisparrClient.RefreshCatalogueAsync));
        Assert.Equal((WhisparrEntityKind.Studio, 1), (refresh.Kind, refresh.EntityId));
    }

    // A gate already at the requested scope is kept rather than moved to the moment of the press.
    [Fact]
    public async Task AHeldUnmonitoredStudioAlreadyAtTheRequestedScopeKeepsItsGate()
    {
        const string Gated = """{"id":1,"monitored":false,"afterDate":"2026-09-03"}""";
        await using var host = await MonitorHost.CreateAsync();
        host.Client
            .Answering(
                nameof(IWhisparrClient.ReadStudioAsync),
                RecordingWhisparrClient.Json(200, Gated),
                RecordingWhisparrClient.Json(200, MonitorHost.AddedStudio))
            .Answering(nameof(IWhisparrClient.SetStudioMonitoredAsync), RecordingWhisparrClient.Json(202, "{}"))
            .Answering(nameof(IWhisparrClient.RefreshCatalogueAsync), RecordingWhisparrClient.Json(201, "{}"));
        var studioId = await host.SeedStudioAsync(MonitorHost.StoredEndpoint, MonitorHost.StudioRemoteIdValue);

        var view = await host.MonitorAsync(studioId);

        Assert.Equal(MonitorScope.FutureScenes, view.Scope);
        Assert.Equal(
            [
                nameof(IWhisparrClient.ReadMetadataSourceAsync),
                nameof(IWhisparrClient.ReadStudioAsync),
                nameof(IWhisparrClient.SetStudioMonitoredAsync),
                nameof(IWhisparrClient.ReadStudioAsync),
                nameof(IWhisparrClient.RefreshCatalogueAsync),
            ],
            host.Client.Verbs);
    }

    // A performer the instance created itself, when one of its scenes was added, is held and not
    // monitored. Its catalogue is read only once something asks.
    [Fact]
    public async Task AHeldUnmonitoredPerformerIsMonitoredAndItsCatalogueIsAskedFor()
    {
        await using var host = await MonitorHost.CreateAsync();
        host.Client
            .Answering(
                nameof(IWhisparrClient.ReadPerformerAsync),
                RecordingWhisparrClient.Json(200, """{"id":2,"monitored":false}"""),
                RecordingWhisparrClient.Json(200, """{"id":2,"monitored":true}"""))
            .Answering(nameof(IWhisparrClient.SetPerformerMonitoredAsync), RecordingWhisparrClient.Json(202, "{}"))
            .Answering(nameof(IWhisparrClient.RefreshCatalogueAsync), RecordingWhisparrClient.Json(201, "{}"));
        var performerId = await host.SeedPerformerAsync(
            MonitorHost.StoredEndpoint, MonitorHost.PerformerRemoteIdValue);

        var view = await host.MonitorAsync("performer", performerId);

        Assert.Equal(MonitorRefusalKind.None, view.Refusal);
        Assert.True(view.Monitored);
        Assert.Equal(
            [
                nameof(IWhisparrClient.ReadMetadataSourceAsync),
                nameof(IWhisparrClient.ReadPerformerAsync),
                nameof(IWhisparrClient.SetPerformerMonitoredAsync),
                nameof(IWhisparrClient.ReadPerformerAsync),
                nameof(IWhisparrClient.RefreshCatalogueAsync),
            ],
            host.Client.Verbs);
        var refresh = Assert.Single(
            host.Client.Acting, call => call.Verb == nameof(IWhisparrClient.RefreshCatalogueAsync));
        Assert.Equal((WhisparrEntityKind.Performer, 2), (refresh.Kind, refresh.EntityId));
    }

    [Fact]
    public async Task ARefusedMonitorOfAHeldStudioIsReportedAndNothingMoreIsSent()
    {
        await using var host = await MonitorHost.CreateAsync();
        host.Client
            .Answering(
                nameof(IWhisparrClient.ReadStudioAsync),
                RecordingWhisparrClient.Json(200, """{"id":1,"monitored":false}"""))
            .Answering(nameof(IWhisparrClient.MonitorStudioAtAsync), RecordingWhisparrClient.Json(500, "{}"));
        var studioId = await host.SeedStudioAsync(MonitorHost.StoredEndpoint, MonitorHost.StudioRemoteIdValue);

        var view = await host.MonitorAsync(studioId);

        Assert.Equal(MonitorRefusalKind.InstanceRefused, view.Refusal);
        Assert.Equal(
            [
                nameof(IWhisparrClient.ReadMetadataSourceAsync),
                nameof(IWhisparrClient.ReadStudioAsync),
                nameof(IWhisparrClient.MonitorStudioAtAsync),
            ],
            host.Client.Verbs);
    }

    // The monitor is what was asked, and the instance reads the catalogue on its daily refresh anyway,
    // so a refresh whose answer did not arrive does not undo the reported state.
    [Fact]
    public async Task AnUnreachableRefreshStillReportsTheEntityMonitored()
    {
        await using var host = await MonitorHost.CreateAsync();
        host.Client
            .Answering(
                nameof(IWhisparrClient.ReadStudioAsync),
                RecordingWhisparrClient.Json(200, """{"id":1,"monitored":false,"afterDate":"2026-09-03"}"""),
                RecordingWhisparrClient.Json(200, MonitorHost.AddedStudio))
            .Answering(nameof(IWhisparrClient.SetStudioMonitoredAsync), RecordingWhisparrClient.Json(202, "{}"));
        host.Client.Unreachable.Add(nameof(IWhisparrClient.RefreshCatalogueAsync));
        var studioId = await host.SeedStudioAsync(MonitorHost.StoredEndpoint, MonitorHost.StudioRemoteIdValue);

        var view = await host.MonitorAsync(studioId);

        Assert.Equal(MonitorRefusalKind.None, view.Refusal);
        Assert.True(view.Monitored);
        Assert.Contains(nameof(IWhisparrClient.RefreshCatalogueAsync), host.Client.Verbs);
    }

    [Fact]
    public async Task TheMountReadAnswersTheLiveState()
    {
        await using var host = await MonitorHost.CreateAsync();
        host.Client.Answering(nameof(IWhisparrClient.ReadStudioAsync), RecordingWhisparrClient.Json(200, MonitorHost.AddedStudio));
        var studioId = await host.SeedStudioAsync(MonitorHost.StoredEndpoint, MonitorHost.StudioRemoteIdValue);

        var view = await host.ReadMonitoringAsync(studioId);

        Assert.True(view.Monitored);
        Assert.Equal(MonitorRefusalKind.None, view.Refusal);
        Assert.Equal(
            [nameof(IWhisparrClient.ReadMetadataSourceAsync), nameof(IWhisparrClient.ReadStudioAsync)],
            host.Client.Verbs);
    }

    [Fact]
    public async Task TheMountReadOfAHeldStudioCarriesItsPageInWhisparr()
    {
        await using var host = await MonitorHost.CreateAsync();
        host.Client.Answering(nameof(IWhisparrClient.ReadStudioAsync), RecordingWhisparrClient.Json(200, MonitorHost.AddedStudio));
        var studioId = await host.SeedStudioAsync(MonitorHost.StoredEndpoint, MonitorHost.StudioRemoteIdValue);

        var view = await host.ReadMonitoringAsync(studioId);

        Assert.Equal("http://whisparr:6969/studio/44e8ac11-9ed4-42e5-a9f4-bc2c138a5a6e", view.WhisparrUrl);
    }

    [Fact]
    public async Task TheMountReadOfAHeldPerformerCarriesItsPageInWhisparr()
    {
        await using var host = await MonitorHost.CreateAsync();
        host.Client.Answering(
            nameof(IWhisparrClient.ReadPerformerAsync),
            RecordingWhisparrClient.Json(200, """{"id":2,"monitored":false}"""));
        var performerId = await host.SeedPerformerAsync(
            MonitorHost.StoredEndpoint, MonitorHost.PerformerRemoteIdValue);

        var view = await MonitorHost.ReadViewAsync(
            await host.Http.GetAsync(host.RouteFor("performer", performerId, "monitoring"), TestCt));

        Assert.Equal("http://whisparr:6969/performer/9f0d6f27-1f3a-4a5f-8b21-6b2d3a5f9c10", view.WhisparrUrl);
    }

    [Fact]
    public async Task TheMountReadOfAStudioWhisparrDoesNotHoldCarriesNoPage()
    {
        await using var host = await MonitorHost.CreateAsync();
        host.Client.Answering(nameof(IWhisparrClient.ReadStudioAsync), RecordingWhisparrClient.Json(404, ""));
        var studioId = await host.SeedStudioAsync(MonitorHost.StoredEndpoint, MonitorHost.StudioRemoteIdValue);

        var view = await host.ReadMonitoringAsync(studioId);

        Assert.False(view.Present);
        Assert.Null(view.WhisparrUrl);
    }

    [Fact]
    public async Task AMountReadThatGetsNoAnswerSaysWhisparrWasNotReached()
    {
        await using var host = await MonitorHost.CreateAsync();
        host.Client.TimingOut.Add(nameof(IWhisparrClient.ReadStudioAsync));
        var studioId = await host.SeedStudioAsync(MonitorHost.StoredEndpoint, MonitorHost.StudioRemoteIdValue);

        var view = await host.ReadMonitoringAsync(studioId);

        Assert.Equal(MonitorRefusalKind.DidNotReachWhisparr, view.Refusal);
    }

    [Fact]
    public async Task AMountReadWhoseSourceReadGetsNoAnswerSaysWhisparrWasNotReached()
    {
        await using var host = await MonitorHost.CreateAsync();
        host.Client.TimingOut.Add(nameof(IWhisparrClient.ReadMetadataSourceAsync));
        var studioId = await host.SeedStudioAsync(MonitorHost.StoredEndpoint, MonitorHost.StudioRemoteIdValue);

        var view = await host.ReadMonitoringAsync(studioId);

        Assert.Equal(MonitorRefusalKind.DidNotReachWhisparr, view.Refusal);
    }

    private const string HeldUnmonitored = """{"id":1,"monitored":false}""";

    // Whisparr can go down while a passing setup reading is still held, so a press reaches these.
    [Theory]
    [InlineData("monitor", HeldUnmonitored, nameof(IWhisparrClient.ReadMetadataSourceAsync))]
    [InlineData("monitor", HeldUnmonitored, nameof(IWhisparrClient.ReadStudioAsync))]
    [InlineData("monitor", null, nameof(IWhisparrClient.ReadQualityProfilesAsync))]
    [InlineData("monitor", HeldUnmonitored, nameof(IWhisparrClient.MonitorStudioAtAsync))]
    [InlineData("unmonitor", MonitorHost.AddedStudio, nameof(IWhisparrClient.ReadStudioAsync))]
    [InlineData("unmonitor", MonitorHost.AddedStudio, nameof(IWhisparrClient.SetStudioMonitoredAsync))]
    [InlineData("scope", MonitorHost.AddedStudio, nameof(IWhisparrClient.SetStudioScopeAsync))]
    [InlineData("search-all-monitored", MonitorHost.AddedStudio, nameof(IWhisparrClient.SearchMonitoredAsync))]
    [InlineData("add-all-missing", MonitorHost.AddedStudio, nameof(IWhisparrClient.ReadMetadataSourceAsync))]
    [InlineData("add-all-missing", MonitorHost.AddedStudio, nameof(IWhisparrClient.ReadQualityProfilesAsync))]
    [InlineData("reflect-owned", MonitorHost.AddedStudio, nameof(IWhisparrClient.ReadMetadataSourceAsync))]
    public async Task APressThatGetsNoAnswerSaysWhisparrWasNotReached(
        string verb, string? held, string timingOut)
    {
        await using var host = await MonitorHost.CreateAsync();
        host.Client.TimingOut.Add(timingOut);
        host.Client.Answering(
            nameof(IWhisparrClient.ReadStudioAsync),
            RecordingWhisparrClient.Json(held is null ? 404 : 200, held ?? string.Empty));
        var studioId = await host.SeedStudioAsync(MonitorHost.StoredEndpoint, MonitorHost.StudioRemoteIdValue);

        using var answered = await host.PostRawAsync(
            "studio", studioId, verb, """{"scope":"futureScenes"}""");

        answered.EnsureSuccessStatusCode();
        var body = JsonNode.Parse(
            await answered.Content.ReadAsStringAsync(TestContext.Current.CancellationToken))!;
        Assert.Equal("didNotReachWhisparr", body["refusal"]!.GetValue<string>());
    }

    // An answer that names a source Cove does not read is no refusal.
    [Theory]
    [InlineData(401, "{}", MonitorRefusalKind.InstanceRefused)]
    [InlineData(200, "{\"sceneMetadataSource\":\"somewhereElse\"}", MonitorRefusalKind.MetadataSourceNotRead)]
    public async Task AMountReadWhoseSourceReadNamesNoSourceSaysWhy(
        int status, string body, MonitorRefusalKind expected)
    {
        await using var host = await MonitorHost.CreateAsync();
        host.Client.Answering(
            nameof(IWhisparrClient.ReadMetadataSourceAsync), RecordingWhisparrClient.Json(status, body));
        var studioId = await host.SeedStudioAsync(MonitorHost.StoredEndpoint, MonitorHost.StudioRemoteIdValue);

        var view = await host.ReadMonitoringAsync(studioId);

        Assert.Equal(expected, view.Refusal);
    }

    [Fact]
    public async Task AMountReadWhileTheHeldSetupReadingSaysWhisparrIsUnreachableSendsNothing()
    {
        await using var host = await MonitorHost.CreateAsync(
            setup: ConnectionFailed(SetupFailureReason.Unreachable));
        var studioId = await host.SeedStudioAsync(MonitorHost.StoredEndpoint, MonitorHost.StudioRemoteIdValue);
        await host.Http.GetAsync(host.SetupRoute, TestContext.Current.CancellationToken);

        var view = await host.ReadMonitoringAsync(studioId);

        Assert.Equal(MonitorRefusalKind.DidNotReachWhisparr, view.Refusal);
        Assert.Empty(host.Client.Verbs);
    }

    // A turned-down key is an instance that answered, so the read is sent and reports what it gets.
    [Fact]
    public async Task AMountReadWhileTheHeldSetupReadingSaysTheKeyWasTurnedDownAsksWhisparr()
    {
        await using var host = await MonitorHost.CreateAsync(
            setup: ConnectionFailed(SetupFailureReason.KeyRejected));
        host.Client.Answering(nameof(IWhisparrClient.ReadStudioAsync), RecordingWhisparrClient.Json(200, MonitorHost.AddedStudio));
        var studioId = await host.SeedStudioAsync(MonitorHost.StoredEndpoint, MonitorHost.StudioRemoteIdValue);
        await host.Http.GetAsync(host.SetupRoute, TestContext.Current.CancellationToken);

        var view = await host.ReadMonitoringAsync(studioId);

        Assert.Equal(MonitorRefusalKind.None, view.Refusal);
        Assert.Equal(
            [nameof(IWhisparrClient.ReadMetadataSourceAsync), nameof(IWhisparrClient.ReadStudioAsync)],
            host.Client.Verbs);
    }

    [Fact]
    public async Task AStudioTheInstanceDoesNotHoldReadsAsNotMonitored()
    {
        await using var host = await MonitorHost.CreateAsync();
        var studioId = await host.SeedStudioAsync(MonitorHost.StoredEndpoint, MonitorHost.StudioRemoteIdValue);

        var view = await host.ReadMonitoringAsync(studioId);

        Assert.False(view.Monitored);
        Assert.Equal(MonitorRefusalKind.None, view.Refusal);
        Assert.Null(view.Scope);
    }

    // Driven through the mapped route rather than through the projection, because the defect this
    // closes was the browser reading a scope the read never carried.
    [Theory]
    [InlineData("""{"id":1,"monitored":true,"afterDate":"2026-09-03"}""", MonitorScope.FutureScenes)]
    [InlineData("""{"id":1,"monitored":true}""", MonitorScope.AllScenes)]
    public async Task TheMountReadCarriesTheScopeTheInstanceReported(string body, MonitorScope scope)
    {
        await using var host = await MonitorHost.CreateAsync();
        host.Client.Answering(nameof(IWhisparrClient.ReadStudioAsync), RecordingWhisparrClient.Json(200, body));
        var studioId = await host.SeedStudioAsync(MonitorHost.StoredEndpoint, MonitorHost.StudioRemoteIdValue);

        var view = await host.ReadMonitoringAsync(studioId);

        Assert.True(view.Monitored);
        Assert.Equal(scope, view.Scope);
    }

    // A Track only add holds the monitored flag with new items unwanted: the instance syncs the
    // catalogue and wants none of it.
    private const string TrackedStudio = """{"id":1,"monitored":true,"whisparrMonitorNewItems":false}""";

    [Fact]
    public async Task ATrackedStudioReadsAsHeldAndNotMonitored()
    {
        await using var host = await MonitorHost.CreateAsync();
        host.Client.Answering(
            nameof(IWhisparrClient.ReadStudioAsync), RecordingWhisparrClient.Json(200, TrackedStudio));
        var studioId = await host.SeedStudioAsync(MonitorHost.StoredEndpoint, MonitorHost.StudioRemoteIdValue);

        var view = await host.ReadMonitoringAsync(studioId);

        Assert.True(view.Present);
        Assert.False(view.Monitored);
        Assert.Null(view.Scope);
    }

    [Fact]
    public async Task MonitoringATrackedStudioFlipsItAndReadsItBackMonitored()
    {
        await using var host = await MonitorHost.CreateAsync();
        host.Client
            .Answering(
                nameof(IWhisparrClient.ReadStudioAsync),
                RecordingWhisparrClient.Json(200, TrackedStudio),
                RecordingWhisparrClient.Json(
                    200, """{"id":1,"monitored":true,"whisparrMonitorNewItems":true}"""))
            .Answering(nameof(IWhisparrClient.SetStudioMonitoredAsync), RecordingWhisparrClient.Json(202, "{}"))
            .Answering(nameof(IWhisparrClient.RefreshCatalogueAsync), RecordingWhisparrClient.Json(201, "{}"));
        var studioId = await host.SeedStudioAsync(MonitorHost.StoredEndpoint, MonitorHost.StudioRemoteIdValue);

        var view = await host.MonitorRawAsync(studioId, """{"scope":"allScenes"}""");

        Assert.Equal(MonitorRefusalKind.None, view.Refusal);
        Assert.True(view.Monitored);
        Assert.Equal(MonitorScope.AllScenes, view.Scope);
        Assert.Equal(
            [
                nameof(IWhisparrClient.ReadMetadataSourceAsync),
                nameof(IWhisparrClient.ReadStudioAsync),
                nameof(IWhisparrClient.SetStudioMonitoredAsync),
                nameof(IWhisparrClient.ReadStudioAsync),
                nameof(IWhisparrClient.RefreshCatalogueAsync),
            ],
            host.Client.Verbs);
    }

    // A selection's Unmonitor reaches a tracked studio too. Sending the flag false would stop the
    // catalogue sync Track only started.
    [Fact]
    public async Task UnmonitoringATrackedStudioSendsNothing()
    {
        await using var host = await MonitorHost.CreateAsync();
        host.Client.Answering(
            nameof(IWhisparrClient.ReadStudioAsync), RecordingWhisparrClient.Json(200, TrackedStudio));
        var studioId = await host.SeedStudioAsync(MonitorHost.StoredEndpoint, MonitorHost.StudioRemoteIdValue);

        var view = await host.UnmonitorAsync("studio", studioId);

        Assert.Equal(MonitorRefusalKind.None, view.Refusal);
        Assert.False(view.Monitored);
        Assert.Equal(
            [nameof(IWhisparrClient.ReadMetadataSourceAsync), nameof(IWhisparrClient.ReadStudioAsync)],
            host.Client.Verbs);
    }

    [Fact]
    public async Task AnUnmonitoredStudioReadCarriesNoScope()
    {
        await using var host = await MonitorHost.CreateAsync();
        host.Client.Answering(
            nameof(IWhisparrClient.ReadStudioAsync),
            RecordingWhisparrClient.Json(200, """{"id":1,"monitored":false,"afterDate":"2026-09-03"}"""));
        var studioId = await host.SeedStudioAsync(MonitorHost.StoredEndpoint, MonitorHost.StudioRemoteIdValue);

        var view = await host.ReadMonitoringAsync(studioId);

        Assert.False(view.Monitored);
        Assert.Null(view.Scope);
    }

    // A performer expresses no scope.
    [Fact]
    public async Task APerformerReadCarriesNoScope()
    {
        await using var host = await MonitorHost.CreateAsync();
        host.Client.Answering(
            nameof(IWhisparrClient.ReadPerformerAsync),
            RecordingWhisparrClient.Json(200, """{"id":2,"monitored":true,"afterDate":"2026-09-03"}"""));
        var performerId = await host.SeedPerformerAsync(
            MonitorHost.StoredEndpoint, MonitorHost.PerformerRemoteIdValue);

        var answered = await host.Http.GetAsync(
            host.RouteFor("performer", performerId, "monitoring"), TestContext.Current.CancellationToken);
        answered.EnsureSuccessStatusCode();
        var view = (await answered.Content.ReadFromJsonAsync<EntityMonitoringView>(
            TestContext.Current.CancellationToken))!;

        Assert.True(view.Monitored);
        Assert.Null(view.Scope);
    }

    // The instance answers a failed add with a body carrying a full stack trace under
    // "description". Nothing here reads that member, so nothing it holds can reach a user.
    [Fact]
    public async Task AnInstanceRefusingTheAddIsReportedAsAKindAndNotAsItsOwnWords()
    {
        await using var host = await MonitorHost.CreateAsync();
        host.Client.Answering(
            nameof(IWhisparrClient.AddMonitoredStudioAsync),
            RecordingWhisparrClient.Json(409, """{"message":"constraint failed","description":"at Whisparr.Api.V5 ... "}"""));
        var studioId = await host.SeedStudioAsync(MonitorHost.StoredEndpoint, MonitorHost.StudioRemoteIdValue);

        var view = await host.MonitorAsync(studioId);

        Assert.Equal(MonitorRefusalKind.InstanceRefused, view.Refusal);
        Assert.False(view.Monitored);
        Assert.DoesNotContain("Whisparr.Api.V5", JsonSerializer.Serialize(view));
    }

    // A studio is seeded beside the performer, in the same namespace, under a different stored
    // identifier and carrying the same cove id: the two kinds number their rows independently. A
    // path reading the wrong identity table would find a row and send that studio's identifier.
    [Fact]
    public async Task TheKindOnTheRouteSelectsThePerformerTableAndThePerformerAdd()
    {
        await using var host = await MonitorHost.CreateAsync();
        var studioId = await host.SeedStudioAsync(MonitorHost.StoredEndpoint, MonitorHost.StudioRemoteIdValue);
        var performerId = await host.SeedPerformerAsync(MonitorHost.StoredEndpoint, MonitorHost.PerformerRemoteIdValue);
        Assert.Equal(studioId, performerId);

        var view = await host.MonitorAsync("performer", performerId);

        Assert.Equal(MonitorRefusalKind.None, view.Refusal);
        Assert.True(view.Monitored);
        Assert.Equal(WhisparrEntityKind.Performer, view.Kind);

        Assert.Equal(
            [
                nameof(IWhisparrClient.ReadMetadataSourceAsync),
                nameof(IWhisparrClient.ReadPerformerAsync),
                nameof(IWhisparrClient.ReadQualityProfilesAsync),
                nameof(IWhisparrClient.ReadRootFoldersAsync),
                nameof(IWhisparrClient.AddMonitoredPerformerAsync),
                nameof(IWhisparrClient.RefreshCatalogueAsync),
                nameof(IWhisparrClient.ReadPerformerAsync),
            ],
            host.Client.Verbs);
        Assert.DoesNotContain(nameof(IWhisparrClient.AddMonitoredStudioAsync), host.Client.Verbs);
        Assert.DoesNotContain(
            host.Client.Verbs,
            verb => OutboundSeam.VerbClassByMember[verb] == WhisparrVerbClass.Grab);

        var add = host.Client.Acting.Single(
            call => call.Verb == nameof(IWhisparrClient.AddMonitoredPerformerAsync));
        Assert.Equal(MonitorHost.PerformerRemoteIdValue, add.ForeignId);

        // No scope reaches the performer add, because the member declares none to reach.
        Assert.Null(add.Scope);
    }

    // Paired with a send through the same double, so the empty log is evidence.
    [Fact]
    public async Task APerformerWithNoStoredRowRefusesHavingReadOnlyTheSource()
    {
        await using var host = await MonitorHost.CreateAsync();
        var unidentified = await host.SeedPerformerAsync(endpoint: null, remoteId: null);

        var view = await host.MonitorAsync("performer", unidentified);

        Assert.Equal(MonitorRefusalKind.NoIdentityInThisNamespace, view.Refusal);
        Assert.Equal(WhisparrEntityKind.Performer, view.Kind);
        Assert.Equal([nameof(IWhisparrClient.ReadMetadataSourceAsync)], host.Client.Verbs);

        var identified = await host.SeedPerformerAsync(MonitorHost.StoredEndpoint, MonitorHost.PerformerRemoteIdValue);
        Assert.Equal(MonitorRefusalKind.None, (await host.MonitorAsync("performer", identified)).Refusal);
        Assert.NotEmpty(host.Client.Verbs);
    }

    [Fact]
    public async Task NeitherMonitoringRouteAnswersACallerWithoutItsTier()
    {
        await using var host = await MonitorHost.CreateAsync(
            principal: FakePrincipalAccessor.None());
        var studioId = await host.SeedStudioAsync(MonitorHost.StoredEndpoint, MonitorHost.StudioRemoteIdValue);

        var monitor = await host.Http.PostAsJsonAsync(
            host.RouteFor("studio", studioId, "monitor"),
            new MonitorEntityRequest(MonitorScope.FutureScenes),
            TestCt);
        var read = await host.Http.GetAsync(host.RouteFor("studio", studioId, "monitoring"), TestCt);

        Assert.Equal(HttpStatusCode.Forbidden, monitor.StatusCode);
        Assert.Equal(HttpStatusCode.Forbidden, read.StatusCode);
        Assert.Empty(host.Client.Verbs);
    }

    [Fact]
    public async Task AnUnconfiguredConnectionRefusesBeforeAnythingIsSent()
    {
        await using var host = await MonitorHost.CreateAsync(apiKey: null);
        var studioId = await host.SeedStudioAsync(MonitorHost.StoredEndpoint, MonitorHost.StudioRemoteIdValue);

        var view = await host.MonitorAsync(studioId);

        Assert.Equal(MonitorRefusalKind.NotConfigured, view.Refusal);
        Assert.Empty(host.Client.Verbs);
    }

    // The instant is supplied rather than read inside the projector, so the spelling under test is
    // the one the instance was measured accepting rather than whatever today produces.
    [Fact]
    public void TheAddTimeGateIsPresentForFutureScenesAndAbsentForAllScenes()
    {
        var now = new DateTimeOffset(2026, 9, 2, 0, 0, 0, TimeSpan.Zero);
        var defaults = new AddDefaults(4, "/config/library");

        Assert.Equal(
            "2026-09-02T00:00:00Z",
            ComposedBody.Of(WhisparrBodyProjector.AddStudio(MonitorHost.StudioRemoteIdValue, MonitorScope.FutureScenes, defaults, now))["afterDate"]
                ?.GetValue<string>());
        Assert.False(
            ComposedBody.Of(WhisparrBodyProjector.AddStudio(MonitorHost.StudioRemoteIdValue, MonitorScope.AllScenes, defaults, now))
                .ContainsKey("afterDate"));
        Assert.Throws<ArgumentOutOfRangeException>(
            () => ComposedBody.Of(WhisparrBodyProjector.AddStudio(MonitorHost.StudioRemoteIdValue, (MonitorScope)(-1), defaults, now)));
    }

    private static CancellationToken TestCt => TestContext.Current.CancellationToken;

    private static SetupCheckView ConnectionFailed(SetupFailureReason reason)
        => new(
            false,
            DateTimeOffset.UnixEpoch,
            [new SetupCheckItem(SetupCheckKind.Connection, SetupCheckState.Failed, null, reason, null)],
            MonitorHost.NoRenaming,
            1000,
            100);
}
