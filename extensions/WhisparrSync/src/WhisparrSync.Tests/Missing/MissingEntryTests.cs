using System.Net.Http.Json;
using WhisparrSync.Contracts;
using WhisparrSync.Monitoring;
using WhisparrSync.Tests.TestSupport;
using WhisparrSync.Whisparr;

namespace WhisparrSync.Tests.Missing;

// The three modes are told apart by what leaves for the instance rather than by what the route
// answers back, because all three answer the same outcome when they take.
public sealed class MissingEntryTests
{
    private static CancellationToken TestCt => TestContext.Current.CancellationToken;

    [Fact]
    public async Task AStudioIsOfferedTheCatalogueAddAndBothMonitorScopes()
    {
        await using var host = await MonitorHost.CreateAsync();
        var studioId = await host.SeedStudioAsync(
            MonitorHost.StoredEndpoint, MonitorHost.StudioRemoteIdValue);

        var offer = await OfferAsync(host, "studio", studioId);

        Assert.Equal(
            [
                MissingEntryMode.TrackOnly,
                MissingEntryMode.MonitorNewReleases,
                MissingEntryMode.MonitorAllScenes,
            ],
            offer.Modes);
    }

    // The narrower scope is expressed through a field only the studio resource carries, so a
    // performer is offered the one monitor mode.
    [Fact]
    public async Task APerformerIsOfferedTheCatalogueAddAndTheWholeCatalogue()
    {
        await using var host = await MonitorHost.CreateAsync();
        var performerId = await host.SeedPerformerAsync(
            MonitorHost.StoredEndpoint, MonitorHost.PerformerRemoteIdValue);

        var offer = await OfferAsync(host, "performer", performerId);

        Assert.Equal([MissingEntryMode.TrackOnly, MissingEntryMode.MonitorAllScenes], offer.Modes);
    }

    // The instance holds no tag entity, so a tag is offered nothing.
    [Fact]
    public async Task ATagIsOfferedNoEntryMode()
    {
        await using var host = await MonitorHost.CreateAsync();

        var offer = await OfferAsync(host, "tag", 1);

        Assert.Empty(offer.Modes);
    }

    // The offer and the act read the same decision, so a request put straight to the route is
    // refused where the control would have offered nothing.
    [Fact]
    public async Task ATrackRequestForATagIsRefusedAndSendsNothing()
    {
        await using var host = await MonitorHost.CreateAsync();

        var answered = await host.Http.PostAsync(
            host.RouteFor("tag", 1, "missing/track"),
            JsonContent.Create(new MissingEntryRequest(MissingEntryMode.TrackOnly)),
            TestCt);

        Assert.Equal(System.Net.HttpStatusCode.BadRequest, answered.StatusCode);
        Assert.Empty(host.Client.Verbs);
    }

    [Fact]
    public async Task NothingStoredLeavesTheEntityNoWayOfBeingAdded()
    {
        await using var host = await MonitorHost.CreateAsync(apiKey: null);
        var studioId = await host.SeedStudioAsync(
            MonitorHost.StoredEndpoint, MonitorHost.StudioRemoteIdValue);

        var offer = await OfferAsync(host, "studio", studioId);

        Assert.Empty(offer.Modes);
    }

    [Theory]
    [InlineData(
        MissingEntryMode.TrackOnly,
        nameof(IWhisparrClient.TrackStudioCatalogueAsync),
        null)]
    [InlineData(
        MissingEntryMode.MonitorNewReleases,
        nameof(IWhisparrClient.AddMonitoredStudioAsync),
        MonitorScope.FutureScenes)]
    [InlineData(
        MissingEntryMode.MonitorAllScenes,
        nameof(IWhisparrClient.AddMonitoredStudioAsync),
        MonitorScope.AllScenes)]
    public async Task EachModeReachesTheOperationThatCarriesItOut(
        MissingEntryMode mode, string verb, MonitorScope? scope)
    {
        await using var host = await MonitorHost.CreateAsync();
        host.Client.Answering(
            nameof(IWhisparrClient.TrackStudioCatalogueAsync),
            RecordingWhisparrClient.Json(201, MonitorHost.AddedStudio));
        AnsweringTheAddAt(host, mode);
        var studioId = await host.SeedStudioAsync(
            MonitorHost.StoredEndpoint, MonitorHost.StudioRemoteIdValue);

        var result = await AddAsync(
            host, "studio", studioId, JsonContent.Create(new MissingEntryRequest(mode)));

        Assert.Equal(MissingTrackOutcome.Added, result.Outcome);

        var call = Assert.Single(host.Client.Acting, acting => acting.Verb == verb);
        Assert.Equal(MonitorHost.StudioRemoteIdValue, call.ForeignId);
        Assert.Equal(scope, call.Scope);
    }

    // A monitor from this tab is the gesture the entity's own monitor button makes, so it starts the
    // same run that links the files the library already holds.
    [Theory]
    [InlineData(MissingEntryMode.MonitorNewReleases)]
    [InlineData(MissingEntryMode.MonitorAllScenes)]
    public async Task AMonitorModeEnqueuesOneReflectOwnedRun(MissingEntryMode mode)
    {
        await using var host = await MonitorHost.CreateAsync();
        AnsweringTheAddAt(host, mode);
        var studioId = await host.SeedStudioAsync(
            MonitorHost.StoredEndpoint, MonitorHost.StudioRemoteIdValue);

        var result = await AddAsync(
            host, "studio", studioId, JsonContent.Create(new MissingEntryRequest(mode)));

        Assert.Equal(MissingTrackOutcome.Added, result.Outcome);
        var enqueued = Assert.Single(host.Jobs.Enqueued);
        Assert.EndsWith(ReflectOwnedJob.JobId, enqueued.Type, StringComparison.Ordinal);
    }

    // The browser that only ever asked for the catalogue sends no body at all, and one that names no
    // mode is what a later body can be. Neither may monitor anything.
    [Theory]
    [InlineData("{}")]
    [InlineData(null)]
    public async Task ARequestNamingNoModeAddsTheEntityForItsCatalogueAlone(string? body)
    {
        await using var host = await MonitorHost.CreateAsync();
        host.Client.Answering(
            nameof(IWhisparrClient.TrackStudioCatalogueAsync),
            RecordingWhisparrClient.Json(201, MonitorHost.AddedStudio));
        var studioId = await host.SeedStudioAsync(
            MonitorHost.StoredEndpoint, MonitorHost.StudioRemoteIdValue);

        using var content = body is null
            ? null
            : new StringContent(body, System.Text.Encoding.UTF8, "application/json");

        var result = await AddAsync(host, "studio", studioId, content);

        Assert.Equal(MissingTrackOutcome.Added, result.Outcome);

        var call = Assert.Single(
            host.Client.Acting,
            acting => acting.Verb == nameof(IWhisparrClient.TrackStudioCatalogueAsync));
        Assert.Null(call.Scope);
        Assert.DoesNotContain(
            host.Client.Acting,
            acting => acting.Verb == nameof(IWhisparrClient.AddMonitoredStudioAsync));
    }

    // Whisparr creates a studio by itself when one of its scenes is added, and never reads in the rest
    // of its list. Adding it for its catalogue turns that studio into one whose list is read.
    [Fact]
    public async Task AStudioWhisparrCreatedItselfIsTrackedWhereItStandsAndItsListIsAskedFor()
    {
        await using var host = await MonitorHost.CreateAsync();
        host.Client
            .Answering(
                nameof(IWhisparrClient.ReadStudioAsync),
                RecordingWhisparrClient.Json(200, """{"id":4,"monitored":false,"whisparrMonitorNewItems":true}"""))
            .Answering(nameof(IWhisparrClient.TrackHeldStudioAsync), RecordingWhisparrClient.Json(202, "{}"))
            .Answering(nameof(IWhisparrClient.RefreshCatalogueAsync), RecordingWhisparrClient.Json(201, "{}"));
        var studioId = await host.SeedStudioAsync(
            MonitorHost.StoredEndpoint, MonitorHost.StudioRemoteIdValue);

        var result = await AddAsync(
            host, "studio", studioId, JsonContent.Create(new MissingEntryRequest(MissingEntryMode.TrackOnly)));

        Assert.Equal(MissingTrackOutcome.Added, result.Outcome);
        Assert.Equal(
            [
                nameof(IWhisparrClient.ReadStudioAsync),
                nameof(IWhisparrClient.TrackHeldStudioAsync),
                nameof(IWhisparrClient.RefreshCatalogueAsync),
            ],
            host.Client.Acting.Select(call => call.Verb));
        Assert.All(host.Client.Acting.Skip(1), call => Assert.Equal(4, call.EntityId));
    }

    // A studio once monitored for new releases keeps its date gate after it is unmonitored, and the
    // gate would keep every older scene out of the list.
    [Fact]
    public async Task ADateGateLeftOnAHeldStudioIsRemovedBeforeItsListIsAskedFor()
    {
        await using var host = await MonitorHost.CreateAsync();
        host.Client
            .Answering(
                nameof(IWhisparrClient.ReadStudioAsync),
                RecordingWhisparrClient.Json(200, """{"id":4,"monitored":false,"afterDate":"2026-09-03"}"""))
            .Answering(nameof(IWhisparrClient.SetStudioScopeAsync), RecordingWhisparrClient.Json(202, "{}"))
            .Answering(nameof(IWhisparrClient.TrackHeldStudioAsync), RecordingWhisparrClient.Json(202, "{}"))
            .Answering(nameof(IWhisparrClient.RefreshCatalogueAsync), RecordingWhisparrClient.Json(201, "{}"));
        var studioId = await host.SeedStudioAsync(
            MonitorHost.StoredEndpoint, MonitorHost.StudioRemoteIdValue);

        await AddAsync(
            host, "studio", studioId, JsonContent.Create(new MissingEntryRequest(MissingEntryMode.TrackOnly)));

        Assert.Equal(
            [
                nameof(IWhisparrClient.ReadStudioAsync),
                nameof(IWhisparrClient.SetStudioScopeAsync),
                nameof(IWhisparrClient.TrackHeldStudioAsync),
                nameof(IWhisparrClient.RefreshCatalogueAsync),
            ],
            host.Client.Acting.Select(call => call.Verb));
        Assert.Equal(MonitorScope.AllScenes, host.Client.Acting[1].Scope);
    }

    // The instance first holds no entry, then reads back the studio at the scope the mode added it
    // at, which for All Scenes is one carrying no date gate.
    private static void AnsweringTheAddAt(MonitorHost host, MissingEntryMode mode)
        => host.Client.Answering(
            nameof(IWhisparrClient.ReadStudioAsync),
            RecordingWhisparrClient.Json(404, ""),
            RecordingWhisparrClient.Json(
                200,
                mode == MissingEntryMode.MonitorAllScenes
                    ? MonitorHost.AddedStudioAtAllScenes
                    : MonitorHost.AddedStudio));

    private static async Task<MissingEntryOffer> OfferAsync(
        MonitorHost host, string kind, int coveId)
    {
        var answered = await host.Http.GetAsync(host.RouteFor(kind, coveId, "missing/entry"), TestCt);

        answered.EnsureSuccessStatusCode();
        return (await answered.Content.ReadFromJsonAsync<MissingEntryOffer>(TestCt))!;
    }

    private static async Task<MissingTrackResult> AddAsync(
        MonitorHost host, string kind, int coveId, HttpContent? content)
    {
        var answered = await host.Http.PostAsync(
            host.RouteFor(kind, coveId, "missing/track"), content, TestCt);

        answered.EnsureSuccessStatusCode();
        return (await answered.Content.ReadFromJsonAsync<MissingTrackResult>(TestCt))!;
    }
}
