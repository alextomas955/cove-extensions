using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using System.Text.Json.Nodes;
using WhisparrSync.Contracts;
using WhisparrSync.Tests.Invariants;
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
                nameof(IWhisparrClient.ReadStudioAsync),
            ],
            host.Client.Verbs);

        // Checked at every position rather than only at the last: a grab issued before the add would
        // be just as acquiring, and an assertion on the final entry would not see it.
        Assert.DoesNotContain(
            host.Client.Verbs,
            verb => OutboundSeam.VerbClassByMember.GetValueOrDefault(verb) == WhisparrVerbClass.Grab);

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
        await host.RunEnqueuedBatchAsync(new RecordingJobProgress());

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
            nameof(IWhisparrClient.ReadStudioAsync), MonitorHost.Json(404, string.Empty));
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
            MonitorHost.Json(404, string.Empty),
            new WhisparrResponse(200, "application/json", string.Empty)
            {
                Refusal = MonitorRefusalKind.AnswerTooLargeToRead,
            });
        var studio = await host.SeedStudioAsync(
            MonitorHost.StoredEndpoint, MonitorHost.StudioRemoteIdValue);

        var view = await host.MonitorAsync(studio);

        Assert.Equal(MonitorRefusalKind.AnswerTooLargeToRead, view.Refusal);
    }

    // The request shape declares no identifier field at all, so this drives the wire rather than
    // the record: a member the model drops is exactly what a caller would try.
    [Fact]
    public async Task AnIdentifierInTheRequestBodyIsIgnoredAndTheStoredRowIsWhatIsSent()
    {
        await using var host = await MonitorHost.CreateAsync();
        var studioId = await host.SeedStudioAsync(MonitorHost.StoredEndpoint, MonitorHost.StudioRemoteIdValue);

        var view = await host.MonitorRawAsync(
            studioId,
            """
            {"scope":"futureScenes","foreignId":"00000000-0000-4000-8000-000000000000",
             "remoteId":"00000000-0000-4000-8000-000000000000","studioId":9999}
            """);

        Assert.Equal(MonitorRefusalKind.None, view.Refusal);

        var add = host.Client.Acting.Single(
            call => call.Verb == nameof(IWhisparrClient.AddMonitoredStudioAsync));
        Assert.Equal(MonitorHost.StudioRemoteIdValue, add.ForeignId);
    }

    [Fact]
    public async Task AStudioWithNoStoredRowRefusesHavingReadOnlyTheSource()
    {
        await using var host = await MonitorHost.CreateAsync();
        var unidentified = await host.SeedStudioAsync(endpoint: null, remoteId: null);

        var view = await host.MonitorAsync(unidentified);

        Assert.Equal(MonitorRefusalKind.NoIdentityInThisNamespace, view.Refusal);
        Assert.False(view.Monitored);
        Assert.Equal([nameof(IWhisparrClient.ReadMetadataSourceAsync)], host.Client.Verbs);

        // The same double, driven down a path that does send.
        var identified = await host.SeedStudioAsync(MonitorHost.StoredEndpoint, MonitorHost.StudioRemoteIdValue);
        Assert.Equal(MonitorRefusalKind.None, (await host.MonitorAsync(identified)).Refusal);
        Assert.NotEmpty(host.Client.Verbs);
    }

    [Fact]
    public async Task AStudioIdentifiedOnlyInTheOtherNamespaceRefusesHavingReadOnlyTheSource()
    {
        await using var host = await MonitorHost.CreateAsync();
        var studioId = await host.SeedStudioAsync("theporndb.net/graphql", MonitorHost.StudioRemoteIdValue);

        var view = await host.MonitorAsync(studioId);

        Assert.Equal(MonitorRefusalKind.NoIdentityInThisNamespace, view.Refusal);
        Assert.Equal([nameof(IWhisparrClient.ReadMetadataSourceAsync)], host.Client.Verbs);
    }

    // The stop is the only guard: the instance accepts a zero profile id, echoes it back,
    // and the studio then monitors and can never acquire anything.
    [Fact]
    public async Task AnInstanceOfferingNoProfileRefusesWithTheAddNeverSent()
    {
        await using var host = await MonitorHost.CreateAsync();
        host.Client.Answering(nameof(IWhisparrClient.ReadQualityProfilesAsync), Json(200, "[]"));
        var studioId = await host.SeedStudioAsync(MonitorHost.StoredEndpoint, MonitorHost.StudioRemoteIdValue);

        var view = await host.MonitorAsync(studioId);

        Assert.Equal(MonitorRefusalKind.NoQualityProfile, view.Refusal);
        Assert.False(view.Monitored);
        Assert.DoesNotContain(nameof(IWhisparrClient.AddMonitoredStudioAsync), host.Client.Verbs);
        Assert.DoesNotContain(
            host.Client.Acting,
            call => call.Verb == nameof(IWhisparrClient.AddMonitoredStudioAsync));
    }

    [Fact]
    public async Task AProfileIdOfZeroIsRefusedRatherThanSent()
    {
        await using var host = await MonitorHost.CreateAsync();
        host.Client.Answering(
            nameof(IWhisparrClient.ReadQualityProfilesAsync), Json(200, """[{"id":0,"name":"Any"}]"""));
        var studioId = await host.SeedStudioAsync(MonitorHost.StoredEndpoint, MonitorHost.StudioRemoteIdValue);

        var view = await host.MonitorAsync(studioId);

        Assert.Equal(MonitorRefusalKind.NoQualityProfile, view.Refusal);
        Assert.DoesNotContain(nameof(IWhisparrClient.AddMonitoredStudioAsync), host.Client.Verbs);
    }

    // A fresh instance offers no root folder.
    [Fact]
    public async Task AnInstanceOfferingNoRootFolderRefusesWithTheAddNeverSent()
    {
        await using var host = await MonitorHost.CreateAsync();
        host.Client.Answering(nameof(IWhisparrClient.ReadRootFoldersAsync), Json(200, "[]"));
        var studioId = await host.SeedStudioAsync(MonitorHost.StoredEndpoint, MonitorHost.StudioRemoteIdValue);

        var view = await host.MonitorAsync(studioId);

        Assert.Equal(MonitorRefusalKind.NoRootFolder, view.Refusal);
        Assert.False(view.Monitored);
        Assert.DoesNotContain(nameof(IWhisparrClient.AddMonitoredStudioAsync), host.Client.Verbs);
    }

    [Fact]
    public async Task AStudioTheInstanceAlreadyHoldsIsNotReadForDefaultsAndIsNotAddedAgain()
    {
        await using var host = await MonitorHost.CreateAsync();
        host.Client.Answering(nameof(IWhisparrClient.ReadStudioAsync), Json(200, MonitorHost.AddedStudio));
        var studioId = await host.SeedStudioAsync(MonitorHost.StoredEndpoint, MonitorHost.StudioRemoteIdValue);

        var view = await host.MonitorAsync(studioId);

        Assert.Equal(MonitorRefusalKind.None, view.Refusal);
        Assert.True(view.Monitored);
        Assert.Equal(
            [nameof(IWhisparrClient.ReadMetadataSourceAsync), nameof(IWhisparrClient.ReadStudioAsync)],
            host.Client.Verbs);
    }

    [Fact]
    public async Task TheMountReadAnswersTheLiveState()
    {
        await using var host = await MonitorHost.CreateAsync();
        host.Client.Answering(nameof(IWhisparrClient.ReadStudioAsync), Json(200, MonitorHost.AddedStudio));
        var studioId = await host.SeedStudioAsync(MonitorHost.StoredEndpoint, MonitorHost.StudioRemoteIdValue);

        var view = await host.ReadMonitoringAsync(studioId);

        Assert.True(view.Monitored);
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
        host.Client.Answering(nameof(IWhisparrClient.ReadStudioAsync), Json(200, body));
        var studioId = await host.SeedStudioAsync(MonitorHost.StoredEndpoint, MonitorHost.StudioRemoteIdValue);

        var view = await host.ReadMonitoringAsync(studioId);

        Assert.True(view.Monitored);
        Assert.Equal(scope, view.Scope);
    }

    [Fact]
    public async Task AnUnmonitoredStudioReadCarriesNoScope()
    {
        await using var host = await MonitorHost.CreateAsync();
        host.Client.Answering(
            nameof(IWhisparrClient.ReadStudioAsync),
            Json(200, """{"id":1,"monitored":false,"afterDate":"2026-09-03"}"""));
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
            Json(200, """{"id":2,"monitored":true,"afterDate":"2026-09-03"}"""));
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

    [Fact]
    public async Task TheScopeChangeAnswersTheScopeItApplied()
    {
        await using var host = await MonitorHost.CreateAsync();
        host.Client.Answering(nameof(RecordingWhisparrClient.SetStudioScopeAsync), MonitorHost.Json(200, "{}"));
        host.Client.Answering(
            nameof(IWhisparrClient.ReadStudioAsync),
            Json(200, """{"id":1,"monitored":true,"afterDate":"2026-09-03"}"""));
        var studioId = await host.SeedStudioAsync(MonitorHost.StoredEndpoint, MonitorHost.StudioRemoteIdValue);

        var view = await host.ChangeScopeAsync("studio", studioId, "allScenes");

        Assert.Equal(MonitorScope.AllScenes, view.Scope);
    }

    [Fact]
    public async Task UnmonitoringAnswersNoScope()
    {
        await using var host = await MonitorHost.CreateAsync();
        host.Client.Answering(nameof(RecordingWhisparrClient.SetStudioMonitoredAsync), MonitorHost.Json(200, "{}"));
        host.Client.Answering(
            nameof(IWhisparrClient.ReadStudioAsync),
            Json(200, """{"id":1,"monitored":true,"afterDate":"2026-09-03"}"""));
        var studioId = await host.SeedStudioAsync(MonitorHost.StoredEndpoint, MonitorHost.StudioRemoteIdValue);

        var view = await host.UnmonitorAsync("studio", studioId);

        Assert.False(view.Monitored);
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
            Json(409, """{"message":"constraint failed","description":"at Whisparr.Api.V5 ... "}"""));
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
                nameof(IWhisparrClient.ReadPerformerAsync),
            ],
            host.Client.Verbs);
        Assert.DoesNotContain(nameof(IWhisparrClient.AddMonitoredStudioAsync), host.Client.Verbs);
        Assert.DoesNotContain(
            host.Client.Verbs,
            verb => OutboundSeam.VerbClassByMember.GetValueOrDefault(verb) == WhisparrVerbClass.Grab);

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
    public async Task AKindTheRouteCannotBeReadAsIsRefusedAsABadRequest()
    {
        await using var host = await MonitorHost.CreateAsync();

        var answered = await host.Http.PostAsJsonAsync(
            host.RouteFor("banana", 1, "monitor"), new MonitorEntityRequest(null), TestCt);

        Assert.Equal(HttpStatusCode.BadRequest, answered.StatusCode);
        Assert.Empty(host.Client.Verbs);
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

    private static WhisparrResponse Json(int status, string body)
        => RecordingWhisparrClient.Json(status, body);
}
