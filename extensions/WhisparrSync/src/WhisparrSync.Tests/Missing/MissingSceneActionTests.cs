using System.Net;
using System.Net.Http.Json;
using System.Text.Json.Nodes;
using Cove.Core.Auth;
using Cove.Core.Entities;
using Cove.Core.Interfaces;
using WhisparrSync.Contracts;
using WhisparrSync.Providers;
using WhisparrSync.Tests.TestSupport;
using WhisparrSync.Whisparr;

namespace WhisparrSync.Tests.Missing;

public sealed class MissingSceneActionTests
{
    private static CancellationToken TestCt => TestContext.Current.CancellationToken;

    private const string SceneId = "3c0a6b21-9f7d-4c58-a3e2-71b0d4f5e8a9";

    private static string MonitorVerb(string providerSceneId)
        => $"missing/{providerSceneId}/monitor";

    private static string UnmonitorVerb(string providerSceneId)
        => $"missing/{providerSceneId}/unmonitor";

    private static string SearchVerb(string providerSceneId)
        => $"missing/{providerSceneId}/search";

    private const int SceneOnTheInstance = 812;

    private const string PostedCommandRow =
        """{"id":9001,"name":"MoviesSearch","status":"queued"}""";

    private const string NoExclusions = "[]";

    private static string HeldSceneRow(bool monitored)
        => $$"""[{"id":{{SceneOnTheInstance}},"monitored":{{(monitored ? "true" : "false")}}}]""";

    private static async Task<MissingSceneActionResult> ReadResultAsync(HttpResponseMessage answered)
    {
        answered.EnsureSuccessStatusCode();
        return (await answered.Content.ReadFromJsonAsync<MissingSceneActionResult>(TestCt))!;
    }

    [Fact]
    public async Task TheMonitorVerbRegistersTheSceneAndIssuesNoGrabbingRequest()
    {
        await using var host = await MonitorHost.CreateAsync();
        host.Client.Answering(nameof(RecordingWhisparrClient.AddSceneAsync), RecordingWhisparrClient.Json(200, "{}"));
        var studioId = await host.SeedIdentifiedStudioAsync();

        var result = await ReadResultAsync(
            await host.PostRawAsync("studio", studioId, MonitorVerb(SceneId), "{}"));

        Assert.Equal(MissingSceneActionRefusal.None, result.Refusal);
        Assert.Equal(MissingSceneState.Monitored, result.State);

        Assert.Single(
            host.Client.Acting,
            call => call.Verb == nameof(IWhisparrClient.AddSceneAsync));
        Assert.All(
            host.Client.Verbs,
            sent => Assert.NotEqual(
                WhisparrVerbClass.Grab, OutboundSeam.VerbClassByMember[sent]));
    }

    [Fact]
    public async Task ASceneTheInstanceHoldsARowForIsMarkedThroughThatRow()
    {
        await using var host = await MonitorHost.CreateAsync();
        host.Client.EntityCatalogues[MonitorHost.StudioRemoteIdValue] =
            [RecordingWhisparrClient.CatalogueScene(SceneId, instanceSceneId: SceneOnTheInstance)];
        host.Client.Answering(
            nameof(RecordingWhisparrClient.SetSceneMonitoredAsync), RecordingWhisparrClient.Json(200, "{}"));
        var studioId = await host.SeedIdentifiedStudioAsync();

        var result = await ReadResultAsync(
            await host.PostRawAsync("studio", studioId, MonitorVerb(SceneId), "{}"));

        Assert.Equal(MissingSceneActionRefusal.None, result.Refusal);
        Assert.Equal(MissingSceneState.Monitored, result.State);

        var flipped = Assert.Single(
            host.Client.Acting,
            call => call.Verb == nameof(IWhisparrClient.SetSceneMonitoredAsync));
        Assert.Equal(SceneOnTheInstance, flipped.EntityId);
        Assert.True(flipped.Monitored);
        Assert.DoesNotContain(
            host.Client.Acting,
            call => call.Verb == nameof(IWhisparrClient.AddSceneAsync));
    }

    // An add for a scene Whisparr already holds is turned down, so a mark decided from the copy the
    // tab was drawn from would leave the scene unmonitored.
    [Fact]
    public async Task ASceneWhisparrGainedARowForSinceTheTabWasDrawnIsFlippedNotAdded()
    {
        var config = new CoveConfiguration();
        config.Scraping.MetadataServers.Add(
            new MetadataServerInstance
            {
                Endpoint = "https://stashdb.org/graphql",
                ApiKey = "a-key",
                Name = "stashdb",
                MaxRequestsPerMinute = 0,
            });
        await using var host = await MonitorHost.CreateAsync(
            catalogue: new StubProviderCatalogue(catalogueSize: 1), metadataConfig: config);
        host.Client.EntityCatalogues[MonitorHost.StudioRemoteIdValue] = [RecordingWhisparrClient.CatalogueScene(SceneId)];
        host.Client.Answering(
            nameof(RecordingWhisparrClient.SetSceneMonitoredAsync), RecordingWhisparrClient.Json(200, "{}"));
        host.Client.Answering(
            nameof(RecordingWhisparrClient.AddSceneAsync), RecordingWhisparrClient.Json(200, "{}"));
        var studioId = await host.SeedIdentifiedStudioAsync();

        (await host.Http.GetAsync(host.RouteFor("studio", studioId, "missing"), TestCt))
            .EnsureSuccessStatusCode();
        host.Client.EntityCatalogues[MonitorHost.StudioRemoteIdValue] =
            [RecordingWhisparrClient.CatalogueScene(SceneId, instanceSceneId: SceneOnTheInstance)];
        await ReadResultAsync(
            await host.PostRawAsync("studio", studioId, MonitorVerb(SceneId), "{}"));

        var flipped = Assert.Single(
            host.Client.Acting,
            call => call.Verb == nameof(IWhisparrClient.SetSceneMonitoredAsync));
        Assert.Equal(SceneOnTheInstance, flipped.EntityId);
        Assert.DoesNotContain(
            host.Client.Acting,
            call => call.Verb == nameof(IWhisparrClient.AddSceneAsync));
    }

    [Fact]
    public async Task TheUnmonitorVerbFlipsTheHeldRowOffAndRegistersNothing()
    {
        await using var host = await MonitorHost.CreateAsync();
        host.Client.EntityCatalogues[MonitorHost.StudioRemoteIdValue] =
            [RecordingWhisparrClient.CatalogueScene(
                SceneId, monitored: true, instanceSceneId: SceneOnTheInstance)];
        host.Client.Answering(
            nameof(RecordingWhisparrClient.SetSceneMonitoredAsync), RecordingWhisparrClient.Json(200, "{}"));
        var studioId = await host.SeedIdentifiedStudioAsync();

        var result = await ReadResultAsync(
            await host.PostRawAsync("studio", studioId, UnmonitorVerb(SceneId), "{}"));

        Assert.Equal(MissingSceneActionRefusal.None, result.Refusal);
        Assert.Equal(MissingSceneState.Unmonitored, result.State);

        var flipped = Assert.Single(host.Client.Acting);
        Assert.Equal(nameof(IWhisparrClient.SetSceneMonitoredAsync), flipped.Verb);
        Assert.Equal(SceneOnTheInstance, flipped.EntityId);
        Assert.False(flipped.Monitored);
    }

    // Unmonitoring a scene Whisparr holds no row for has nothing to change, and an add would create
    // the very entry the reader is turning away.
    [Fact]
    public async Task UnmonitoringASceneTheCatalogueNamesNoRowForSendsNothingAndAnswersNotAdded()
    {
        await using var host = await MonitorHost.CreateAsync();
        host.Client.EntityCatalogues[MonitorHost.StudioRemoteIdValue] =
            [RecordingWhisparrClient.CatalogueScene(SceneId)];
        var studioId = await host.SeedIdentifiedStudioAsync();

        var result = await ReadResultAsync(
            await host.PostRawAsync("studio", studioId, UnmonitorVerb(SceneId), "{}"));

        Assert.Equal(MissingSceneActionRefusal.None, result.Refusal);
        Assert.Equal(MissingSceneState.NotAdded, result.State);
        Assert.Empty(host.Client.Acting);
    }

    [Fact]
    public async Task MarkingASceneWritesNothingToTheOwningEntityWhereTheInstanceRegistersAdds()
    {
        await using var host = await MonitorHost.CreateAsync();
        host.Client.EntityCatalogues[MonitorHost.StudioRemoteIdValue] =
            [RecordingWhisparrClient.CatalogueScene(SceneId, instanceSceneId: SceneOnTheInstance)];
        host.Client.Answering(
            nameof(RecordingWhisparrClient.SetSceneMonitoredAsync), RecordingWhisparrClient.Json(200, "{}"));
        var studioId = await host.SeedIdentifiedStudioAsync();

        await ReadResultAsync(
            await host.PostRawAsync("studio", studioId, MonitorVerb(SceneId), "{}"));

        Assert.DoesNotContain(
            nameof(IWhisparrClient.SetStudioMonitoredAsync),
            host.Client.Verbs,
            StringComparer.Ordinal);
    }

    [Fact]
    public async Task ASceneTheCatalogueNamesNoRowForIsRegisteredThroughTheAdd()
    {
        await using var host = await MonitorHost.CreateAsync();
        host.Client.EntityCatalogues[MonitorHost.StudioRemoteIdValue] =
            [
                RecordingWhisparrClient.CatalogueScene(
                    "a-scene-the-instance-holds-a-row-for", instanceSceneId: SceneOnTheInstance),
            ];
        host.Client.Answering(
            nameof(RecordingWhisparrClient.AddSceneAsync), RecordingWhisparrClient.Json(200, "{}"));
        var studioId = await host.SeedIdentifiedStudioAsync();

        var result = await ReadResultAsync(
            await host.PostRawAsync("studio", studioId, MonitorVerb(SceneId), "{}"));

        Assert.Equal(MissingSceneActionRefusal.None, result.Refusal);

        var added = Assert.Single(
            host.Client.Acting,
            call => call.Verb == nameof(IWhisparrClient.AddSceneAsync));
        Assert.Equal(SceneId, added.ForeignId);
        Assert.DoesNotContain(
            host.Client.Acting,
            call => call.Verb == nameof(IWhisparrClient.SetSceneMonitoredAsync));
    }

    [Fact]
    public async Task ACatalogueReadThatDidNotArriveReachesNeitherTheFlipNorTheAdd()
    {
        var handler = BodyRecordingHandler.AnsweringInTurn(
            (HttpStatusCode.InternalServerError, ""));
        await using var host = await MonitorHost.CreateAsync(bytes: handler);
        var studioId = await host.SeedIdentifiedStudioAsync();

        var result = await ReadResultAsync(
            await host.PostRawAsync("studio", studioId, MonitorVerb(SceneId), "{}"));

        Assert.Equal(MissingSceneActionRefusal.DidNotReachWhisparr, result.Refusal);
        Assert.DoesNotContain(handler.Requests, sent => sent.Method == HttpMethod.Post);
    }

    [Fact]
    public async Task ACatalogueReadThatAnsweredNothingWithinTheBoundReadsAsNotHavingReachedWhisparr()
    {
        await using var host = await MonitorHost.CreateAsync();
        host.Client.TimingOut.Add(nameof(IWhisparrClient.ReadEntityCatalogueAsync));
        var studioId = await host.SeedIdentifiedStudioAsync();

        var result = await ReadResultAsync(
            await host.PostRawAsync("studio", studioId, MonitorVerb(SceneId), "{}"));

        Assert.Equal(MissingSceneActionRefusal.DidNotReachWhisparr, result.Refusal);
        Assert.Empty(host.Client.Acting);
    }

    [Fact]
    public async Task TheBodyTheInstanceReceivesAcquiresNothing()
    {
        // The exclusion list and the catalogue are read first, and an instance holding no entry for
        // the entity is what sends this scene down the add.
        var handler = BodyRecordingHandler.AnsweringInTurn(
            (HttpStatusCode.OK, NoExclusions),
            (HttpStatusCode.NotFound, ""),
            (HttpStatusCode.OK, MonitorHost.UnsortedProfiles),
            (HttpStatusCode.OK, MonitorHost.OneRootFolder),
            (HttpStatusCode.Created, """{"id":7,"monitored":true}"""));
        await using var host = await MonitorHost.CreateAsync(bytes: handler);
        var studioId = await host.SeedIdentifiedStudioAsync();

        await ReadResultAsync(
            await host.PostRawAsync("studio", studioId, MonitorVerb(SceneId), "{}"));

        var add = Assert.Single(handler.Requests, sent => sent.Method == HttpMethod.Post);
        var body = Assert.IsType<JsonObject>(JsonNode.Parse(add.Body));

        Assert.Equal(SceneId, body["foreignId"]!.GetValue<string>());
        Assert.True(body["monitored"]!.GetValue<bool>());

        var suppression = ComposedAdds.At(body, ComposedAdds.SceneSuppression);
        Assert.NotNull(suppression);
        Assert.False(suppression.GetValue<bool>());

        Assert.DoesNotContain(
            ComposedAdds.GrabbingCommandNames,
            name => add.Body.Contains(name, StringComparison.Ordinal));
        Assert.DoesNotContain("/command", add.Path, StringComparison.Ordinal);
    }

    // Whisparr would take each of them and download a scene a person told it not to.
    [Theory]
    [InlineData("monitor")]
    [InlineData("search")]
    public async Task AnExcludedSceneIsRefusedByNameAndNothingIsSent(string verb)
    {
        await using var host = await MonitorHost.CreateAsync();
        host.Client.EntityCatalogues[MonitorHost.StudioRemoteIdValue] =
            [RecordingWhisparrClient.CatalogueScene(SceneId, instanceSceneId: SceneOnTheInstance)];
        host.Client.Answering(
            nameof(IWhisparrClient.ReadSceneByRemoteIdAsync),
            RecordingWhisparrClient.Json(200, HeldSceneRow(monitored: false)));
        host.Client.Excluded[SceneId] = 57;
        var studioId = await host.SeedIdentifiedStudioAsync();

        var result = await ReadResultAsync(
            await host.PostRawAsync("studio", studioId, $"missing/{SceneId}/{verb}", "{}"));

        Assert.Equal(MissingSceneActionRefusal.SceneIsExcluded, result.Refusal);
        Assert.DoesNotContain(nameof(IWhisparrClient.SetSceneMonitoredAsync), host.Client.Verbs);
        Assert.DoesNotContain(nameof(IWhisparrClient.SearchScenesAsync), host.Client.Verbs);
    }

    // The tab finds an entity Cove stores no ID for by its name, so a card on it is pressed for a
    // row only that name leads to.
    [Theory]
    [InlineData("monitor", MissingSceneState.Monitored)]
    [InlineData("unmonitor", MissingSceneState.Unmonitored)]
    public async Task ASceneOfAnEntityFoundByItsNameIsMarkedThroughItsRow(
        string verb, MissingSceneState expected)
    {
        await using var host = await MonitorHost.CreateAsync(
            catalogue: new StubProviderCatalogue(
                lookup: ProviderIdentityLookup.Matched(MonitorHost.StudioRemoteIdValue)));
        host.Client.EntityCatalogues[MonitorHost.StudioRemoteIdValue] =
            [RecordingWhisparrClient.CatalogueScene(SceneId, instanceSceneId: SceneOnTheInstance)];
        host.Client.Answering(
            nameof(IWhisparrClient.SetSceneMonitoredAsync), RecordingWhisparrClient.Json(200, "{}"));
        var studioId = await host.SeedStudioAsync(null, null);

        var result = await ReadResultAsync(
            await host.PostRawAsync("studio", studioId, $"missing/{SceneId}/{verb}", "{}"));

        Assert.Equal(expected, result.State);
        Assert.Equal(
            SceneOnTheInstance,
            Assert.Single(
                host.Client.Acting,
                call => call.Verb == nameof(IWhisparrClient.SetSceneMonitoredAsync)).EntityId);
    }

    // The write can land without its answer arriving, so a page drawn from the held copy would show
    // the state from before it.
    [Fact]
    public async Task AMarkWhoseAnswerDidNotArriveSendsTheNextPageReadToTheInstance()
    {
        var config = new CoveConfiguration();
        config.Scraping.MetadataServers.Add(
            new MetadataServerInstance
            {
                Endpoint = "https://stashdb.org/graphql",
                ApiKey = "a-key",
                Name = "stashdb",
                MaxRequestsPerMinute = 0,
            });
        await using var host = await MonitorHost.CreateAsync(
            catalogue: new StubProviderCatalogue(catalogueSize: 1), metadataConfig: config);
        host.Client.EntityCatalogues[MonitorHost.StudioRemoteIdValue] =
            [RecordingWhisparrClient.CatalogueScene(SceneId, instanceSceneId: SceneOnTheInstance)];
        host.Client.Unreachable.Add(nameof(IWhisparrClient.SetSceneMonitoredAsync));
        var studioId = await host.SeedIdentifiedStudioAsync();
        var page = host.RouteFor("studio", studioId, "missing");

        (await host.Http.GetAsync(page, TestCt)).EnsureSuccessStatusCode();
        await ReadResultAsync(
            await host.PostRawAsync("studio", studioId, MonitorVerb(SceneId), "{}"));
        host.Client.Verbs.Clear();
        (await host.Http.GetAsync(page, TestCt)).EnsureSuccessStatusCode();

        Assert.Contains(nameof(IWhisparrClient.ReadEntityCatalogueAsync), host.Client.Verbs);
    }

    // An add composes its root folder from the studio's files, read as System, so a studio Cove hides
    // from the caller would still decide where the scene lands.
    [Theory]
    [InlineData("monitor")]
    [InlineData("search")]
    public async Task ActingOnASceneUnderAStudioTheCallerCannotReadIsRefusedAndNothingIsSent(string verb)
    {
        await using var host = await MonitorHost.CreateAsync();
        var studioId = await host.SeedIdentifiedStudioAsync();
        host.Authz.Denying(EntityKinds.Studio, studioId);

        var answered = await host.PostRawAsync("studio", studioId, $"missing/{SceneId}/{verb}", "{}");

        Assert.Equal(HttpStatusCode.Forbidden, answered.StatusCode);
        Assert.Empty(host.Client.Verbs);
    }

    [Fact]
    public async Task TheSceneIdentifierArrivesFromTheRoutePathAndNotFromABody()
    {
        await using var host = await MonitorHost.CreateAsync();
        host.Client.Answering(nameof(RecordingWhisparrClient.AddSceneAsync), RecordingWhisparrClient.Json(200, "{}"));
        var studioId = await host.SeedIdentifiedStudioAsync();

        await ReadResultAsync(
            await host.PostRawAsync(
                "studio",
                studioId,
                MonitorVerb(SceneId),
                """{"providerSceneId":"a-scene-the-caller-named-in-a-body"}"""));

        var added = Assert.Single(
            host.Client.Acting,
            call => call.Verb == nameof(IWhisparrClient.AddSceneAsync));
        Assert.Equal(SceneId, added.ForeignId);
    }

    [Theory]
    [InlineData("%20")]
    [InlineData("%20leading-space")]
    [InlineData("trailing-space%20")]
    [InlineData("aaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaa")]
    public async Task AnIdentifierOutsideTheBoundReachesNoOutboundRequest(string providerSceneId)
    {
        await using var host = await MonitorHost.CreateAsync();
        var studioId = await host.SeedIdentifiedStudioAsync();

        var answered = await host.PostRawAsync(
            "studio", studioId, MonitorVerb(providerSceneId), "{}");

        Assert.Equal(HttpStatusCode.BadRequest, answered.StatusCode);
        Assert.DoesNotContain(
            host.Client.Acting,
            call => call.Verb == nameof(IWhisparrClient.AddSceneAsync));
    }

    [Fact]
    public async Task AVerbWithNothingConnectedReadsAsHavingReachedWhisparrNotAtAll()
    {
        await using var host = await MonitorHost.CreateAsync(apiKey: null);
        var studioId = await host.SeedIdentifiedStudioAsync();

        var result = await ReadResultAsync(
            await host.PostRawAsync("studio", studioId, MonitorVerb(SceneId), "{}"));

        Assert.Equal(MissingSceneActionRefusal.DidNotReachWhisparr, result.Refusal);
        Assert.Equal(MissingSceneState.StatusUnknown, result.State);
        Assert.Empty(host.Client.Acting);
    }

    [Fact]
    public async Task AnAnswerThatStopsPartWayReadsAsHavingReachedWhisparrNotAtAll()
    {
        await using var host = await MonitorHost.CreateAsync(
            bytes: BodyRecordingHandler.AnsweringWithABodyThatStopsPartWay());
        var studioId = await host.SeedIdentifiedStudioAsync();

        var answered = await host.PostRawAsync("studio", studioId, MonitorVerb(SceneId), "{}");

        Assert.Equal(HttpStatusCode.OK, answered.StatusCode);
        Assert.Equal(
            MissingSceneActionRefusal.DidNotReachWhisparr, (await ReadResultAsync(answered)).Refusal);
    }

    [Fact]
    public async Task AnAnswerThatDeclinedReadsAsTheInstanceRefusingIt()
    {
        await using var host = await MonitorHost.CreateAsync();
        var studioId = await host.SeedIdentifiedStudioAsync();
        host.Client.Answering(
            nameof(IWhisparrClient.AddSceneAsync),
            RecordingWhisparrClient.Json(409, """{"message":"already exists"}"""));

        var result = await ReadResultAsync(
            await host.PostRawAsync("studio", studioId, MonitorVerb(SceneId), "{}"));

        Assert.Equal(MissingSceneActionRefusal.InstanceRefused, result.Refusal);
        Assert.Equal(MissingSceneState.StatusUnknown, result.State);
    }

    [Theory]
    [InlineData(nameof(IWhisparrClient.AddSceneAsync), false)]
    [InlineData(nameof(IWhisparrClient.ReadQualityProfilesAsync), false)]
    [InlineData(nameof(IWhisparrClient.SetSceneMonitoredAsync), true)]
    public async Task AnAnswerPastTheReadBoundIsNotCalledARefusal(string oversized, bool held)
    {
        await using var host = await MonitorHost.CreateAsync();
        var studioId = await host.SeedIdentifiedStudioAsync();
        host.Client.EntityCatalogues[MonitorHost.StudioRemoteIdValue] = held
            ? [RecordingWhisparrClient.CatalogueScene(SceneId, instanceSceneId: SceneOnTheInstance)]
            : [];
        host.Client.Answering(oversized, RecordingWhisparrClient.TooLargeToRead());

        var result = await ReadResultAsync(
            await host.PostRawAsync("studio", studioId, MonitorVerb(SceneId), "{}"));

        Assert.Equal(MissingSceneActionRefusal.AnswerTooLargeToRead, result.Refusal);
        Assert.Equal(MissingSceneState.StatusUnknown, result.State);
    }

    [Theory]
    [InlineData(
        nameof(IWhisparrClient.ReadQualityProfilesAsync), MissingSceneActionRefusal.InstanceOffersNoQualityProfile)]
    [InlineData(
        nameof(IWhisparrClient.ReadRootFoldersAsync), MissingSceneActionRefusal.InstanceOffersNoRootFolder)]
    public async Task AnInstanceOfferingNoAddDefaultIsNamedAsTheCause(
        string emptyRead, MissingSceneActionRefusal cause)
    {
        await using var host = await MonitorHost.CreateAsync();
        var studioId = await host.SeedIdentifiedStudioAsync();
        host.Client.Answering(emptyRead, RecordingWhisparrClient.Json(200, "[]"));

        var result = await ReadResultAsync(
            await host.PostRawAsync("studio", studioId, MonitorVerb(SceneId), "{}"));

        Assert.Equal(cause, result.Refusal);
        Assert.DoesNotContain(
            host.Client.Acting,
            call => call.Verb == nameof(IWhisparrClient.AddSceneAsync));
    }

    // Measured on an earlier Whisparr build and not re-measured on the pinned one: MoviesSearch
    // answers 201 and echoes its movieIds member, while SceneSearch, MovieSearch and an unregistered
    // name each answer 400 "Unknown command type". A wrong id member is accepted and dropped, so the
    // command runs over nothing.
    [Fact]
    public async Task TheSearchSendsOneCommandNamingTheSceneTheInstanceHolds()
    {
        var handler = BodyRecordingHandler.AnsweringInTurn(
            (HttpStatusCode.OK, HeldSceneRow(monitored: true)),
            (HttpStatusCode.OK, NoExclusions),
            (HttpStatusCode.Created, PostedCommandRow),
            (HttpStatusCode.OK, PostedCommandRow));
        await using var host = await MonitorHost.CreateAsync(bytes: handler);
        var studioId = await host.SeedIdentifiedStudioAsync();

        var result = await ReadResultAsync(
            await host.PostRawAsync("studio", studioId, SearchVerb(SceneId), "{}"));

        Assert.Equal(MissingSceneActionRefusal.None, result.Refusal);

        var command = Assert.Single(handler.Requests, sent => sent.Method == HttpMethod.Post);
        var body = Assert.IsType<JsonObject>(JsonNode.Parse(command.Body));

        Assert.Contains("/command", command.Path, StringComparison.Ordinal);
        Assert.Contains(WhisparrBodyProjector.ScenesSearchCommand, command.Body, StringComparison.Ordinal);
        Assert.Equal(
            [SceneOnTheInstance],
            body[WhisparrBodyProjector.SceneIdsProperty]!.AsArray().Select(id => id!.GetValue<int>()));
        Assert.DoesNotContain(SceneId, command.Body, StringComparison.Ordinal);
    }

    [Fact]
    public async Task TheSceneAndItsExclusionAreReadBeforeTheCommandAndTheCommandIsReadAfterIt()
    {
        var handler = BodyRecordingHandler.AnsweringInTurn(
            (HttpStatusCode.OK, HeldSceneRow(monitored: true)),
            (HttpStatusCode.OK, NoExclusions),
            (HttpStatusCode.Created, PostedCommandRow),
            (HttpStatusCode.OK, PostedCommandRow));
        await using var host = await MonitorHost.CreateAsync(bytes: handler);
        var studioId = await host.SeedIdentifiedStudioAsync();

        await ReadResultAsync(await host.PostRawAsync("studio", studioId, SearchVerb(SceneId), "{}"));

        // The source read comes first, because the scene is looked up by the identifier it names.
        Assert.Equal(
            [HttpMethod.Get, HttpMethod.Get, HttpMethod.Get, HttpMethod.Post, HttpMethod.Get],
            handler.Requests.Select(sent => sent.Method));
    }

    [Theory]
    [InlineData(HttpStatusCode.OK, "[]")]
    [InlineData(HttpStatusCode.NotFound, "")]
    public async Task ASceneTheInstanceHoldsNoEntryForIsStatedAndReachesNoCommand(
        HttpStatusCode status, string answer)
    {
        var handler = BodyRecordingHandler.AnsweringInTurn((status, answer));
        await using var host = await MonitorHost.CreateAsync(bytes: handler);
        var studioId = await host.SeedIdentifiedStudioAsync();

        var result = await ReadResultAsync(
            await host.PostRawAsync("studio", studioId, SearchVerb(SceneId), "{}"));

        Assert.Equal(MissingSceneActionRefusal.WhisparrHasNoEntryForScene, result.Refusal);
        Assert.Equal(MissingSceneState.NotAdded, result.State);
        Assert.DoesNotContain(handler.Requests, sent => sent.Method == HttpMethod.Post);
    }

    // The held copy still names the scene Whisparr no longer holds, so a page answered from it would
    // draw the stale card again.
    [Theory]
    [InlineData(false, 1)]
    [InlineData(true, 2)]
    public async Task ASearchThatFoundNoEntrySendsTheNextPageReadToTheInstance(
        bool searched, int catalogueReads)
    {
        var config = new CoveConfiguration();
        config.Scraping.MetadataServers.Add(
            new MetadataServerInstance
            {
                Endpoint = "https://stashdb.org/graphql",
                ApiKey = "a-key",
                Name = "stashdb",
                MaxRequestsPerMinute = 0,
            });
        await using var host = await MonitorHost.CreateAsync(
            catalogue: new StubProviderCatalogue(catalogueSize: 1), metadataConfig: config);
        host.Client.EntityCatalogues[MonitorHost.StudioRemoteIdValue] =
            [RecordingWhisparrClient.CatalogueScene(SceneId, instanceSceneId: SceneOnTheInstance)];
        host.Client.Answering(
            nameof(RecordingWhisparrClient.ReadSceneByRemoteIdAsync), RecordingWhisparrClient.Json(200, "[]"));
        var studioId = await host.SeedIdentifiedStudioAsync();
        var page = host.RouteFor("studio", studioId, "missing");

        (await host.Http.GetAsync(page, TestCt)).EnsureSuccessStatusCode();
        if (searched)
        {
            await ReadResultAsync(
                await host.PostRawAsync("studio", studioId, SearchVerb(SceneId), "{}"));
        }

        (await host.Http.GetAsync(page, TestCt)).EnsureSuccessStatusCode();

        Assert.Equal(
            catalogueReads,
            host.Client.Verbs.Count(verb => verb == nameof(IWhisparrClient.ReadEntityCatalogueAsync)));
    }

    [Theory]
    [InlineData(true, MissingSceneState.Monitored)]
    [InlineData(false, MissingSceneState.Unmonitored)]
    public async Task TheAnswerCarriesTheStateReadOffTheSceneRow(
        bool monitored, MissingSceneState expected)
    {
        var handler = BodyRecordingHandler.AnsweringInTurn(
            (HttpStatusCode.OK, HeldSceneRow(monitored)),
            (HttpStatusCode.OK, NoExclusions),
            (HttpStatusCode.Created, PostedCommandRow),
            (HttpStatusCode.OK, PostedCommandRow));
        await using var host = await MonitorHost.CreateAsync(bytes: handler);
        var studioId = await host.SeedIdentifiedStudioAsync();

        var result = await ReadResultAsync(
            await host.PostRawAsync("studio", studioId, SearchVerb(SceneId), "{}"));

        Assert.Equal(MissingSceneActionRefusal.None, result.Refusal);
        Assert.Equal(expected, result.State);
    }

    [Fact]
    public async Task ARowCarryingNoUsableIdentifierReachesNoCommand()
    {
        var handler = BodyRecordingHandler.AnsweringInTurn(
            (HttpStatusCode.OK, """[{"monitored":true}]"""));
        await using var host = await MonitorHost.CreateAsync(bytes: handler);
        var studioId = await host.SeedIdentifiedStudioAsync();

        var result = await ReadResultAsync(
            await host.PostRawAsync("studio", studioId, SearchVerb(SceneId), "{}"));

        Assert.Equal(MissingSceneActionRefusal.InstanceRefused, result.Refusal);
        Assert.DoesNotContain(handler.Requests, sent => sent.Method == HttpMethod.Post);
    }

    [Fact]
    public async Task ASearchOverAnUnreadableSceneReadReachesNoCommand()
    {
        var handler = BodyRecordingHandler.AnsweringInTurn((HttpStatusCode.InternalServerError, ""));
        await using var host = await MonitorHost.CreateAsync(bytes: handler);
        var studioId = await host.SeedIdentifiedStudioAsync();

        var result = await ReadResultAsync(
            await host.PostRawAsync("studio", studioId, SearchVerb(SceneId), "{}"));

        Assert.Equal(MissingSceneActionRefusal.DidNotReachWhisparr, result.Refusal);
        Assert.DoesNotContain(handler.Requests, sent => sent.Method == HttpMethod.Post);
    }

    [Fact]
    public async Task ACommandTheInstanceDeclinedReadsAsTheInstanceRefusingIt()
    {
        var handler = BodyRecordingHandler.AnsweringInTurn(
            (HttpStatusCode.OK, HeldSceneRow(monitored: true)),
            (HttpStatusCode.OK, NoExclusions),
            (HttpStatusCode.BadRequest, """{"message":"Unknown command type"}"""));
        await using var host = await MonitorHost.CreateAsync(bytes: handler);
        var studioId = await host.SeedIdentifiedStudioAsync();

        var result = await ReadResultAsync(
            await host.PostRawAsync("studio", studioId, SearchVerb(SceneId), "{}"));

        Assert.Equal(MissingSceneActionRefusal.InstanceRefused, result.Refusal);
        Assert.Equal(MissingSceneState.StatusUnknown, result.State);
    }

    [Fact]
    public async Task ASearchWithNothingConnectedReadsAsHavingReachedWhisparrNotAtAll()
    {
        await using var host = await MonitorHost.CreateAsync(apiKey: null);
        var studioId = await host.SeedIdentifiedStudioAsync();

        var result = await ReadResultAsync(
            await host.PostRawAsync("studio", studioId, SearchVerb(SceneId), "{}"));

        Assert.Equal(MissingSceneActionRefusal.DidNotReachWhisparr, result.Refusal);
        Assert.Empty(host.Client.Acting);
    }

    [Fact]
    public async Task TheSearchVerbIsClassedGrabbingAndTheMonitorVerbIsNot()
    {
        await using var host = await MonitorHost.CreateAsync();
        host.Client.Answering(nameof(RecordingWhisparrClient.SearchScenesAsync), RecordingWhisparrClient.Json(200, "{}"));
        host.Client.Answering(nameof(RecordingWhisparrClient.AddSceneAsync), RecordingWhisparrClient.Json(200, "{}"));
        var studioId = await host.SeedIdentifiedStudioAsync();
        host.Client.Answering(
            nameof(IWhisparrClient.ReadSceneByRemoteIdAsync),
            RecordingWhisparrClient.Json(200, HeldSceneRow(monitored: true)));

        await ReadResultAsync(
            await host.PostRawAsync("studio", studioId, MonitorVerb(SceneId), "{}"));
        var monitorVerbs = host.Client.Verbs.ToList();

        await ReadResultAsync(
            await host.PostRawAsync("studio", studioId, SearchVerb(SceneId), "{}"));

        Assert.NotEmpty(monitorVerbs);
        Assert.All(
            monitorVerbs,
            sent => Assert.NotEqual(
                WhisparrVerbClass.Grab, OutboundSeam.VerbClassByMember[sent]));
        Assert.Contains(
            host.Client.Verbs.Skip(monitorVerbs.Count),
            sent => OutboundSeam.VerbClassByMember[sent] == WhisparrVerbClass.Grab);
    }

    [Theory]
    [InlineData("monitor")]
    [InlineData("unmonitor")]
    [InlineData("search")]
    public async Task NoPerSceneVerbIsReachableBelowTheConfigureTier(string verb)
    {
        await using var host = await MonitorHost.CreateAsync(
            FakePrincipalAccessor.WithPermissions(Permissions.VideosRead));
        var studioId = await host.SeedIdentifiedStudioAsync();

        var answered = await host.PostRawAsync(
            "studio", studioId, $"missing/{SceneId}/{verb}", "{}");

        Assert.Equal(HttpStatusCode.Forbidden, answered.StatusCode);
        Assert.Empty(host.Client.Acting);
    }
}
