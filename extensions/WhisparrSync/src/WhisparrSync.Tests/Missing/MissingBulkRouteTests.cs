using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using Cove.Core.Auth;
using Cove.Core.Entities;
using Cove.Core.Interfaces;
using WhisparrSync.Connection;
using WhisparrSync.Contracts;
using WhisparrSync.Missing;
using WhisparrSync.Providers;
using WhisparrSync.Tests.TestSupport;
using WhisparrSync.Whisparr;

namespace WhisparrSync.Tests.Missing;

public sealed class MissingBulkRouteTests
{
    private const string BulkVerb = "missing/bulk-monitor";

    private const string FirstScene = "023bacff-8d1d-4f27-bac5-bdaf833f5616";
    private const string SecondScene = "3c0a6b21-9f7d-4c58-a3e2-71b0d4f5e8a9";

    private static CancellationToken TestCt => TestContext.Current.CancellationToken;

    private static string Ticking(params string[] providerSceneIds)
        => JsonSerializer.Serialize(new { providerSceneIds });

    private static string TickingToUnmonitor(params string[] providerSceneIds)
        => JsonSerializer.Serialize(new { providerSceneIds, verb = "unmonitor" });

    private static string TickingToSearch(params string[] providerSceneIds)
        => JsonSerializer.Serialize(new { providerSceneIds, verb = "search" });

    private const string ThirdScene = "7d1e5a0c-2b44-4f1a-9c3e-5b6a7c8d9e0f";

    private const int CommandOnTheInstance = 9001;

    private const string QueuedCommandRow =
        """{"id":9001,"name":"MoviesSearch","commandName":"Movies Search","status":"queued","trigger":"manual"}""";

    private static List<ActingCall> SearchesIn(MonitorHost host)
        => [.. host.Client.Acting
            .Where(call => call.Verb == nameof(IWhisparrClient.SearchScenesAsync))];

    private static List<int?> FlippedIn(MonitorHost host)
        => [.. host.Client.Acting
            .Where(call => call.Verb == nameof(IWhisparrClient.SetSceneMonitoredAsync))
            .Select(call => call.EntityId)];

    private static List<string?> AddedIn(MonitorHost host)
        => [.. host.Client.Acting
            .Where(call => call.Verb == nameof(IWhisparrClient.AddSceneAsync))
            .Select(call => call.ForeignId)];

    private static async Task<MissingBulkEnqueued> ReadEnqueuedAsync(HttpResponseMessage answered)
    {
        answered.EnsureSuccessStatusCode();
        return (await answered.Content.ReadFromJsonAsync<MissingBulkEnqueued>(TestCt))!;
    }

    [Fact]
    public async Task TheRouteAnswersAJobIdWithoutWaitingForTheRun()
    {
        await using var host = await MonitorHost.CreateAsync();
        var studioId = await host.SeedIdentifiedStudioAsync();

        var enqueued = await ReadEnqueuedAsync(
            await host.PostRawAsync(
                "studio", studioId, BulkVerb, Ticking(FirstScene, SecondScene)));

        Assert.NotNull(enqueued.JobId);
        Assert.Equal(MissingRefusalKind.None, enqueued.Refusal);
        Assert.Empty(host.Client.Acting);
    }

    [Fact]
    public async Task TheEnqueuedTypeCarriesTheExtensionsOwnPrefix()
    {
        await using var host = await MonitorHost.CreateAsync();
        var studioId = await host.SeedIdentifiedStudioAsync();

        await ReadEnqueuedAsync(
            await host.PostRawAsync("studio", studioId, BulkVerb, Ticking(FirstScene)));

        var job = Assert.Single(host.Jobs.Enqueued);
        Assert.StartsWith("ext:" + host.ExtensionId + ":", job.Type, StringComparison.Ordinal);
        Assert.EndsWith(MissingBulkJob.JobId, job.Type, StringComparison.Ordinal);
        Assert.True(job.Exclusive);
    }

    // Cove's job list shows only the description, so it names the verb, the ticked count and the
    // entity whose tab they were ticked on.
    [Theory]
    [InlineData("monitor", 2, "[Whisparr Sync] Monitor 2 scenes, Studio 1")]
    [InlineData("unmonitor", 1, "[Whisparr Sync] Unmonitor 1 scene, Studio 1")]
    [InlineData("search", 2, "[Whisparr Sync] Search 2 scenes, Studio 1")]
    public async Task TheJobDescriptionNamesTheVerbTheTickedCountAndTheEntity(
        string verb, int ticked, string description)
    {
        await using var host = await MonitorHost.CreateAsync();
        var studioId = await host.SeedIdentifiedStudioAsync();
        var body = JsonSerializer.Serialize(new
        {
            providerSceneIds = new[] { FirstScene, SecondScene }.Take(ticked),
            verb,
        });

        await ReadEnqueuedAsync(await host.PostRawAsync("studio", studioId, BulkVerb, body));

        Assert.Equal(description, Assert.Single(host.Jobs.Enqueued).Description);
    }

    // A tab left open on a studio since removed from the library still names the run by its kind.
    [Fact]
    public async Task AnEntityTheLibraryNoLongerHoldsIsNamedByItsKind()
    {
        await using var host = await MonitorHost.CreateAsync();

        await ReadEnqueuedAsync(await host.PostRawAsync("studio", 404, BulkVerb, Ticking(FirstScene)));

        Assert.Equal(
            "[Whisparr Sync] Monitor 1 scene, one studio", Assert.Single(host.Jobs.Enqueued).Description);
    }

    [Fact]
    public async Task AWholePageOfTicksIsOneJob()
    {
        await using var host = await MonitorHost.CreateAsync();
        var studioId = await host.SeedIdentifiedStudioAsync();

        var page = Enumerable.Range(0, 100)
            .Select(index => $"023bacff-8d1d-4f27-bac5-bdaf833f{index:D5}")
            .ToArray();

        await ReadEnqueuedAsync(
            await host.PostRawAsync("studio", studioId, BulkVerb, Ticking(page)));

        Assert.Single(host.Jobs.Enqueued);
    }

    // The run reads the studio as System, so the route is the last place the caller's reach is known.
    [Fact]
    public async Task AStudioTheCallerCannotReadIsRefusedAndNothingIsEnqueued()
    {
        await using var host = await MonitorHost.CreateAsync();
        var studioId = await host.SeedIdentifiedStudioAsync();
        host.Authz.Denying(EntityKinds.Studio, studioId);

        var answered = await host.PostRawAsync("studio", studioId, BulkVerb, Ticking(FirstScene));

        Assert.Equal(HttpStatusCode.Forbidden, answered.StatusCode);
        Assert.Empty(host.Jobs.Enqueued);
    }

    [Fact]
    public async Task ARefusalBeforeTheRunAnswersNoJobIdAndStatesWhy()
    {
        await using var host = await MonitorHost.CreateAsync(apiKey: null);
        var studioId = await host.SeedIdentifiedStudioAsync();

        var enqueued = await ReadEnqueuedAsync(
            await host.PostRawAsync("studio", studioId, BulkVerb, Ticking(FirstScene)));

        Assert.Null(enqueued.JobId);
        Assert.Equal(MissingRefusalKind.NoInstanceConnected, enqueued.Refusal);
        Assert.Empty(host.Jobs.Enqueued);
    }

    [Fact]
    public async Task ABodyThisRouteCannotExpressIsRefusedBeforeAnythingIsEnqueued()
    {
        await using var host = await MonitorHost.CreateAsync();
        var studioId = await host.SeedIdentifiedStudioAsync();

        string[] refused =
        [
            Ticking(),
            Ticking(" "),
            Ticking(new string('a', 129)),
            Ticking([.. Enumerable.Range(0, 121).Select(index => $"scene-{index}")]),
        ];

        foreach (var body in refused)
        {
            var answered = await host.PostRawAsync("studio", studioId, BulkVerb, body);
            Assert.Equal(HttpStatusCode.BadRequest, answered.StatusCode);
        }

        Assert.Empty(host.Jobs.Enqueued);
    }

    [Fact]
    public async Task TheRouteIsNotReachableBelowTheConfigureTier()
    {
        await using var host = await MonitorHost.CreateAsync(
            FakePrincipalAccessor.WithPermissions(Permissions.VideosRead));
        var studioId = await host.SeedIdentifiedStudioAsync();

        var answered = await host.PostRawAsync(
            "studio", studioId, BulkVerb, Ticking(FirstScene));

        Assert.Equal(HttpStatusCode.Forbidden, answered.StatusCode);
        Assert.Empty(host.Jobs.Enqueued);
    }

    [Fact]
    public async Task TheRunAddsEachTickedSceneOnceMonitoredAndReachesNoGrabbingVerb()
    {
        await using var host = await MonitorHost.CreateAsync();
        host.Client.Answering(nameof(RecordingWhisparrClient.AddSceneAsync), RecordingWhisparrClient.Json(200, "{}"));
        var studioId = await host.SeedIdentifiedStudioAsync();

        await ReadEnqueuedAsync(
            await host.PostRawAsync(
                "studio", studioId, BulkVerb, Ticking(FirstScene, SecondScene, FirstScene)));

        await host.Jobs.RunLastAsync(new RecordingJobProgress(), TestCt);

        var offered = host.Client.Acting
            .Where(call => call.Verb == nameof(IWhisparrClient.AddSceneAsync))
            .ToList();

        Assert.Equal([FirstScene, SecondScene], offered.Select(call => call.ForeignId));
        Assert.All(offered, call => Assert.True(call.Monitored));
        Assert.NotEmpty(host.Client.Verbs);
        Assert.All(
            host.Client.Verbs,
            sent => Assert.NotEqual(
                WhisparrVerbClass.Grab, OutboundSeam.VerbClassByMember[sent]));
    }

    [Fact]
    public async Task TheRunActsOnTheTickedScenesAndOnNoOther()
    {
        await using var host = await MonitorHost.CreateAsync();
        host.Client.Answering(nameof(RecordingWhisparrClient.AddSceneAsync), RecordingWhisparrClient.Json(200, "{}"));
        var studioId = await host.SeedIdentifiedStudioAsync();

        await ReadEnqueuedAsync(
            await host.PostRawAsync("studio", studioId, BulkVerb, Ticking(FirstScene, SecondScene)));

        await host.Jobs.RunLastAsync(new RecordingJobProgress(), TestCt);

        var reached = host.Client.Acting
            .Where(call => call.ForeignId is not null)
            .Select(call => call.ForeignId)
            .ToList();

        Assert.Equal([FirstScene, SecondScene], reached);
    }

    [Fact]
    public async Task AMonitoringRunOverScenesTheInstanceHoldsRowsForFlipsEveryOneAndSendsNoAdd()
    {
        await using var host = await MonitorHost.CreateAsync();
        host.Client.EntityCatalogues[MonitorHost.StudioRemoteIdValue] =
            [
                RecordingWhisparrClient.CatalogueScene(FirstScene, instanceSceneId: 811),
                RecordingWhisparrClient.CatalogueScene(SecondScene, instanceSceneId: 812),
            ];
        host.Client.Answering(
            nameof(RecordingWhisparrClient.SetSceneMonitoredAsync), RecordingWhisparrClient.Json(200, "{}"));
        var studioId = await host.SeedIdentifiedStudioAsync();

        await ReadEnqueuedAsync(
            await host.PostRawAsync("studio", studioId, BulkVerb, Ticking(FirstScene, SecondScene)));
        await host.Jobs.RunLastAsync(new RecordingJobProgress(), TestCt);

        Assert.Equal([811, 812], FlippedIn(host));
        Assert.All(
            host.Client.Acting
                .Where(call => call.Verb == nameof(IWhisparrClient.SetSceneMonitoredAsync)),
            call => Assert.True(call.Monitored));
        Assert.Empty(AddedIn(host));
    }

    // Whisparr answers a write that changes nothing with success, so writing an already monitored
    // row would report it as newly monitored.
    [Fact]
    public async Task AMonitoringRunCountsARowWhisparrAlreadyMonitorsAsAlreadyMonitoredAndDoesNotWriteIt()
    {
        var progress = new RecordingJobProgress();
        await using var host = await MonitorHost.CreateAsync();
        host.Client.EntityCatalogues[MonitorHost.StudioRemoteIdValue] =
            [
                RecordingWhisparrClient.CatalogueScene(FirstScene, monitored: true, instanceSceneId: 811),
                RecordingWhisparrClient.CatalogueScene(SecondScene, instanceSceneId: 812),
            ];
        host.Client.Answering(
            nameof(RecordingWhisparrClient.SetSceneMonitoredAsync), RecordingWhisparrClient.Json(200, "{}"));
        var studioId = await host.SeedIdentifiedStudioAsync();

        await ReadEnqueuedAsync(
            await host.PostRawAsync("studio", studioId, BulkVerb, Ticking(FirstScene, SecondScene)));
        await host.Jobs.RunLastAsync(progress, TestCt);

        Assert.Equal([812], FlippedIn(host));
        Assert.Equal(
            "1 scene monitored, 1 already monitored.",
            Assert.Single(progress.Summaries));
    }

    [Fact]
    public async Task AMonitoringRunFlipsTheRowsItHasAndRegistersTheScenesItHasNone()
    {
        await using var host = await MonitorHost.CreateAsync();
        host.Client.EntityCatalogues[MonitorHost.StudioRemoteIdValue] =
            [RecordingWhisparrClient.CatalogueScene(FirstScene, instanceSceneId: 811)];
        host.Client.Answering(
            nameof(RecordingWhisparrClient.SetSceneMonitoredAsync), RecordingWhisparrClient.Json(200, "{}"));
        host.Client.Answering(
            nameof(RecordingWhisparrClient.AddSceneAsync), RecordingWhisparrClient.Json(200, "{}"));
        var studioId = await host.SeedIdentifiedStudioAsync();

        await ReadEnqueuedAsync(
            await host.PostRawAsync("studio", studioId, BulkVerb, Ticking(FirstScene, SecondScene)));
        await host.Jobs.RunLastAsync(new RecordingJobProgress(), TestCt);

        Assert.Equal([811], FlippedIn(host));
        Assert.Equal([SecondScene], AddedIn(host));
    }

    // An add for a scene the instance already holds is refused, so a run that sent adds in place of
    // the list it could not read would report scenes as failed that it never looked at.
    [Theory]
    [InlineData(false, "monitor")]
    [InlineData(true, "monitor")]
    [InlineData(false, "unmonitor")]
    public async Task ARunWhoseCatalogueReadFailedSendsNothingAndFailsSayingWhy(bool timedOut, string verb)
    {
        var progress = new RecordingJobProgress();
        await using var host = await MonitorHost.CreateAsync();
        (timedOut ? host.Client.TimingOut : host.Client.Unreachable)
            .Add(nameof(RecordingWhisparrClient.ReadEntityCatalogueAsync));
        var studioId = await host.SeedIdentifiedStudioAsync();

        await ReadEnqueuedAsync(
            await host.PostRawAsync(
                "studio",
                studioId,
                BulkVerb,
                JsonSerializer.Serialize(new { providerSceneIds = new[] { FirstScene, SecondScene }, verb })));
        await Assert.ThrowsAsync<InvalidOperationException>(
            () => host.Jobs.RunLastAsync(progress, TestCt));

        Assert.Empty(AddedIn(host));
        Assert.Equal(
            $"Nothing was {verb}ed. Cove could not read the list of scenes. Try again.",
            Assert.Single(progress.Summaries));
    }

    // Whisparr can gain a scene between the catalogue read and the add, and its refusal says nothing
    // about whether that scene is monitored.
    [Fact]
    public async Task AnAddWhisparrRefusesAsAlreadyHeldCountsAsRefusedNotAlreadyMonitored()
    {
        var progress = new RecordingJobProgress();
        await using var host = await MonitorHost.CreateAsync();
        host.Client.Answering(
            nameof(RecordingWhisparrClient.AddSceneAsync),
            RecordingWhisparrClient.Json(200, "{}"),
            RecordingWhisparrClient.Json(
                400,
                """[{"errorCode":"MovieExistsValidator","errorMessage":"This item has already been added"}]"""));
        var studioId = await host.SeedIdentifiedStudioAsync();

        await ReadEnqueuedAsync(
            await host.PostRawAsync("studio", studioId, BulkVerb, Ticking(FirstScene, SecondScene)));
        await host.Jobs.RunLastAsync(progress, TestCt);

        Assert.Equal(
            "1 scene monitored, 1 refused by Whisparr.",
            Assert.Single(progress.Summaries));
    }

    // Whisparr would monitor an excluded scene and download it.
    [Fact]
    public async Task AMonitoringRunLeavesOutTheScenesOnTheExclusionListAndCountsThem()
    {
        var progress = new RecordingJobProgress();
        await using var host = await MonitorHost.CreateAsync();
        host.Client.EntityCatalogues[MonitorHost.StudioRemoteIdValue] =
            [
                RecordingWhisparrClient.CatalogueScene(FirstScene, instanceSceneId: 811),
                RecordingWhisparrClient.CatalogueScene(SecondScene, instanceSceneId: 812),
            ];
        host.Client.Excluded[SecondScene] = 57;
        host.Client.Answering(
            nameof(RecordingWhisparrClient.SetSceneMonitoredAsync), RecordingWhisparrClient.Json(200, "{}"));
        var studioId = await host.SeedIdentifiedStudioAsync();

        await ReadEnqueuedAsync(
            await host.PostRawAsync("studio", studioId, BulkVerb, Ticking(FirstScene, SecondScene)));
        await host.Jobs.RunLastAsync(progress, TestCt);

        Assert.Equal([811], FlippedIn(host));
        Assert.Equal("1 scene monitored, 1 excluded in Whisparr.", Assert.Single(progress.Summaries));
    }

    [Theory]
    [InlineData(true, "Nothing was searched. 1 skipped because it is excluded in Whisparr.")]
    [InlineData(false, "Whisparr is searching for 1 scene. 1 skipped because it is excluded in Whisparr.")]
    public async Task ASearchLeavesOutTheScenesOnTheExclusionListAndCountsThem(
        bool onlyTheExcluded, string expected)
    {
        var progress = new RecordingJobProgress();
        await using var host = await MonitorHost.CreateAsync();
        host.Client.EntityCatalogues[MonitorHost.StudioRemoteIdValue] =
            [
                RecordingWhisparrClient.CatalogueScene(FirstScene, instanceSceneId: 811),
                RecordingWhisparrClient.CatalogueScene(SecondScene, instanceSceneId: 812),
            ];
        host.Client.Excluded[SecondScene] = 57;
        host.Client
            .Answering(
                nameof(IWhisparrClient.SearchScenesAsync), RecordingWhisparrClient.Json(201, QueuedCommandRow))
            .Answering(
                nameof(IWhisparrClient.ReadCommandAsync), RecordingWhisparrClient.Json(200, QueuedCommandRow));
        var studioId = await host.SeedIdentifiedStudioAsync();

        await ReadEnqueuedAsync(
            await host.PostRawAsync(
                "studio",
                studioId,
                BulkVerb,
                onlyTheExcluded ? TickingToSearch(SecondScene) : TickingToSearch(FirstScene, SecondScene)));
        await host.Jobs.RunLastAsync(progress, TestCt);

        Assert.DoesNotContain(812, SearchesIn(host).SelectMany(call => call.EntityIds ?? []));
        Assert.Equal(expected, Assert.Single(progress.Summaries));
    }

    [Theory]
    [InlineData("monitor")]
    [InlineData("search")]
    public async Task ARunWhoseExclusionListDidNotArriveSendsNothingAndIsRecordedAsFailed(string verb)
    {
        await using var host = await MonitorHost.CreateAsync();
        host.Client.EntityCatalogues[MonitorHost.StudioRemoteIdValue] =
            [RecordingWhisparrClient.CatalogueScene(FirstScene, instanceSceneId: 811)];
        host.Client.ExclusionListDoesNotArrive = true;
        var studioId = await host.SeedIdentifiedStudioAsync();

        await ReadEnqueuedAsync(
            await host.PostRawAsync(
                "studio",
                studioId,
                BulkVerb,
                JsonSerializer.Serialize(new { providerSceneIds = new[] { FirstScene }, verb })));

        var failure = await Assert.ThrowsAsync<InvalidOperationException>(
            () => host.Jobs.RunLastAsync(new RecordingJobProgress(), TestCt));
        Assert.Equal(
            $"Nothing was {verb}ed. Cove could not read the list of scenes. Try again.", failure.Message);
        Assert.Empty(FlippedIn(host));
        Assert.Empty(SearchesIn(host));
    }

    // The job can wait behind others for a long time after the route checked the setup.
    [Theory]
    [InlineData("monitor")]
    [InlineData("search")]
    public async Task ARunWhoseSetupIsIncompleteWhenItStartsSendsNothingAndFailsSayingWhy(string verb)
    {
        var progress = new RecordingJobProgress();
        await using var host = await MonitorHost.CreateAsync();
        var studioId = await host.SeedIdentifiedStudioAsync();

        await ReadEnqueuedAsync(
            await host.PostRawAsync(
                "studio",
                studioId,
                BulkVerb,
                JsonSerializer.Serialize(new { providerSceneIds = new[] { FirstScene }, verb })));
        host.Client.Verbs.Clear();
        host.Setup = MonitorHost.NotReady;
        var failure = await Assert.ThrowsAsync<InvalidOperationException>(
            () => host.Jobs.RunLastAsync(progress, TestCt));

        Assert.Empty(host.Client.Verbs);
        Assert.Equal(
            "Nothing was changed. Whisparr Sync setup is not finished. The Import webhook "
                + "check failed. Finish the setup in Settings → Extensions → Whisparr Sync.",
            Assert.Single(progress.Summaries));
        Assert.Equal(progress.Summaries[^1], failure.Message);
    }

    // A save between the run's checks and its first request would send the selection to an instance
    // nothing checked.
    [Theory]
    [InlineData("monitor")]
    [InlineData("search")]
    public async Task ARunWhoseConnectionMovedAfterItsChecksSendsNothing(string verb)
    {
        await using var host = await MonitorHost.CreateAsync();
        var studioId = await host.SeedIdentifiedStudioAsync();

        await ReadEnqueuedAsync(
            await host.PostRawAsync(
                "studio",
                studioId,
                BulkVerb,
                JsonSerializer.Serialize(new { providerSceneIds = new[] { FirstScene }, verb })));
        host.Client.Verbs.Clear();
        host.SetupAddress = "http://before-the-save:6969";

        await Assert.ThrowsAsync<ConnectionChangedException>(
            () => host.Jobs.RunLastAsync(new RecordingJobProgress(), TestCt));
        Assert.Empty(host.Client.Verbs);
    }

    [Fact]
    public async Task AnUnmonitoringRunOverAnEntityFoundByItsNameFlipsItsRows()
    {
        await using var host = await MonitorHost.CreateAsync(
            catalogue: new StubProviderCatalogue(
                lookup: ProviderIdentityLookup.Matched(MonitorHost.StudioRemoteIdValue)));
        host.Client.EntityCatalogues[MonitorHost.StudioRemoteIdValue] =
            [RecordingWhisparrClient.CatalogueScene(FirstScene, monitored: true, instanceSceneId: 811)];
        host.Client.Answering(
            nameof(RecordingWhisparrClient.SetSceneMonitoredAsync), RecordingWhisparrClient.Json(200, "{}"));
        var studioId = await host.SeedStudioAsync(null, null);

        await ReadEnqueuedAsync(
            await host.PostRawAsync("studio", studioId, BulkVerb, TickingToUnmonitor(FirstScene)));
        await host.Jobs.RunLastAsync(new RecordingJobProgress(), TestCt);

        Assert.Equal([811], FlippedIn(host));
    }

    [Fact]
    public async Task AnUnmonitoringRunFlipsRowsAndRegistersNothing()
    {
        await using var host = await MonitorHost.CreateAsync();
        host.Client.EntityCatalogues[MonitorHost.StudioRemoteIdValue] =
            [RecordingWhisparrClient.CatalogueScene(FirstScene, monitored: true, instanceSceneId: 811)];
        host.Client.Answering(
            nameof(RecordingWhisparrClient.SetSceneMonitoredAsync), RecordingWhisparrClient.Json(200, "{}"));
        var studioId = await host.SeedIdentifiedStudioAsync();

        await ReadEnqueuedAsync(
            await host.PostRawAsync(
                "studio", studioId, BulkVerb, TickingToUnmonitor(FirstScene, SecondScene)));
        await host.Jobs.RunLastAsync(new RecordingJobProgress(), TestCt);

        var flipped = Assert.Single(
            host.Client.Acting,
            call => call.Verb == nameof(IWhisparrClient.SetSceneMonitoredAsync));
        Assert.Equal(811, flipped.EntityId);
        Assert.False(flipped.Monitored);
        Assert.Empty(AddedIn(host));
    }

    [Fact]
    public async Task ARunTheInstanceRefusedOutrightReportsTheRefusalsAndIsRecordedAsFailed()
    {
        var progress = new RecordingJobProgress();
        await using var host = await MonitorHost.CreateAsync();
        host.Client.EntityCatalogues[MonitorHost.StudioRemoteIdValue] =
            [RecordingWhisparrClient.CatalogueScene(FirstScene, monitored: true, instanceSceneId: 811)];
        host.Client.Answering(
            nameof(RecordingWhisparrClient.SetSceneMonitoredAsync), RecordingWhisparrClient.Json(409, "{}"));
        var studioId = await host.SeedIdentifiedStudioAsync();

        await ReadEnqueuedAsync(
            await host.PostRawAsync("studio", studioId, BulkVerb, TickingToUnmonitor(FirstScene)));

        await Assert.ThrowsAsync<InvalidOperationException>(
            () => host.Jobs.RunLastAsync(progress, TestCt));

        Assert.Equal(
            "Nothing was unmonitored. Whisparr refused the scene. The reason is in Whisparr's System → Log Files.",
            Assert.Single(progress.Summaries));
    }

    // Whisparr answered and refused nothing, so its log holds no reason.
    [Theory]
    [InlineData("monitor", "Nothing was monitored. Cove could not read which metadata source Whisparr uses.")]
    [InlineData("search", "Nothing was searched. Cove could not read which metadata source Whisparr uses.")]
    public async Task ARunWhoseWhisparrNamesASourceCoveDoesNotReadSaysSo(string verb, string expected)
    {
        var progress = new RecordingJobProgress();
        await using var host = await MonitorHost.CreateAsync();
        host.Client.Answering(
            nameof(IWhisparrClient.ReadMetadataSourceAsync),
            RecordingWhisparrClient.Json(200, "{\"sceneMetadataSource\":\"stashDb\",\"locked\":false}"));
        var studioId = await host.SeedIdentifiedStudioAsync();
        await ReadEnqueuedAsync(
            await host.PostRawAsync(
                "studio",
                studioId,
                BulkVerb,
                JsonSerializer.Serialize(new { providerSceneIds = new[] { FirstScene }, verb })));
        host.Client.Answering(
            nameof(IWhisparrClient.ReadMetadataSourceAsync),
            RecordingWhisparrClient.Json(200, "{\"sceneMetadataSource\":\"somewhereElse\"}"));

        var failure = await Assert.ThrowsAsync<InvalidOperationException>(
            () => host.Jobs.RunLastAsync(progress, TestCt));

        Assert.Equal(expected, failure.Message);
        Assert.Equal(expected, Assert.Single(progress.Summaries));
        Assert.Empty(host.Client.Acting);
    }

    // Whisparr refused nothing here, so a line that says it did sends a reader to Whisparr's log.
    [Theory]
    [InlineData(
        nameof(IWhisparrClient.ReadQualityProfilesAsync),
        "Nothing was monitored. Whisparr has no quality profile. Add one in Whisparr's Settings → Profiles.")]
    [InlineData(
        nameof(IWhisparrClient.ReadRootFoldersAsync),
        "Nothing was monitored. Whisparr has no root folder. Add one in Whisparr's Settings → Media Management.")]
    public async Task ARunThatCanAddNoSceneFailsWithWhatWhisparrIsMissing(string emptyRead, string expected)
    {
        var progress = new RecordingJobProgress();
        await using var host = await MonitorHost.CreateAsync();
        var studioId = await host.SeedIdentifiedStudioAsync();
        await ReadEnqueuedAsync(
            await host.PostRawAsync("studio", studioId, BulkVerb, Ticking(FirstScene, SecondScene)));
        host.Client.Answering(emptyRead, RecordingWhisparrClient.Json(200, "[]"));

        var failure = await Assert.ThrowsAsync<InvalidOperationException>(
            () => host.Jobs.RunLastAsync(progress, TestCt));

        Assert.Equal(expected, failure.Message);
        Assert.Equal(expected, Assert.Single(progress.Summaries));
        Assert.Empty(host.Client.Acting);
    }

    // The scene Whisparr has a row for needs no quality profile, so it is still marked.
    [Fact]
    public async Task ARunThatCanAddNoSceneStillMarksTheOneWhisparrHasAndSaysWhyTheOtherFailed()
    {
        var progress = new RecordingJobProgress();
        await using var host = await MonitorHost.CreateAsync();
        host.Client.EntityCatalogues[MonitorHost.StudioRemoteIdValue] =
            [RecordingWhisparrClient.CatalogueScene(FirstScene, instanceSceneId: 811)];
        host.Client
            .Answering(
                nameof(IWhisparrClient.SetSceneMonitoredAsync), RecordingWhisparrClient.Json(200, "{}"))
            .Answering(
                nameof(IWhisparrClient.ReadQualityProfilesAsync), RecordingWhisparrClient.Json(200, "[]"));
        var studioId = await host.SeedIdentifiedStudioAsync();

        await ReadEnqueuedAsync(
            await host.PostRawAsync("studio", studioId, BulkVerb, Ticking(FirstScene, SecondScene)));
        await host.Jobs.RunLastAsync(progress, TestCt);

        Assert.Equal(
            "1 scene monitored, 1 not added to Whisparr. Whisparr has no quality profile. Add one in "
                + "Whisparr's Settings → Profiles.",
            Assert.Single(progress.Summaries));
    }

    // A new profile helps the scene that was not added and not the one Whisparr refused.
    [Fact]
    public async Task ARefusedSceneIsCountedApartFromTheOneTheMissingProfileKeptOut()
    {
        var progress = new RecordingJobProgress();
        await using var host = await MonitorHost.CreateAsync();
        host.Client.EntityCatalogues[MonitorHost.StudioRemoteIdValue] =
            [RecordingWhisparrClient.CatalogueScene(FirstScene, instanceSceneId: 811)];
        host.Client
            .Answering(
                nameof(IWhisparrClient.SetSceneMonitoredAsync), RecordingWhisparrClient.Json(409, "{}"))
            .Answering(
                nameof(IWhisparrClient.ReadQualityProfilesAsync), RecordingWhisparrClient.Json(200, "[]"));
        var studioId = await host.SeedIdentifiedStudioAsync();

        await ReadEnqueuedAsync(
            await host.PostRawAsync("studio", studioId, BulkVerb, Ticking(FirstScene, SecondScene)));
        await Assert.ThrowsAsync<InvalidOperationException>(
            () => host.Jobs.RunLastAsync(progress, TestCt));

        Assert.Equal(
            "Nothing was monitored. 1 scene refused by Whisparr, 1 not added to Whisparr. Whisparr has no quality profile. "
                + "Add one in Whisparr's Settings → Profiles.",
            Assert.Single(progress.Summaries));
        Assert.Equal(
            [JobUnitOutcome.Failed, JobUnitOutcome.Failed],
            progress.Units.Select(unit => unit.Outcome!.Value));
    }

    // The first scene is flipped on its row and the second is added.
    [Theory]
    [InlineData(null, "0 scenes monitored, 2 not confirmed by Whisparr.")]
    [InlineData(409, "0 scenes monitored, 1 refused by Whisparr, 1 not confirmed by Whisparr.")]
    public async Task ASceneWithNoAnswerIsNotCountedAsRefused(int? flipAnswer, string expected)
    {
        var progress = new RecordingJobProgress();
        await using var host = await MonitorHost.CreateAsync();
        host.Client.EntityCatalogues[MonitorHost.StudioRemoteIdValue] =
            [RecordingWhisparrClient.CatalogueScene(FirstScene, instanceSceneId: 811)];
        host.Client.TimingOut.Add(nameof(IWhisparrClient.AddSceneAsync));
        if (flipAnswer is { } status)
        {
            host.Client.Answering(
                nameof(IWhisparrClient.SetSceneMonitoredAsync), RecordingWhisparrClient.Json(status, "{}"));
        }
        else
        {
            host.Client.TimingOut.Add(nameof(IWhisparrClient.SetSceneMonitoredAsync));
        }

        var studioId = await host.SeedIdentifiedStudioAsync();

        await ReadEnqueuedAsync(
            await host.PostRawAsync("studio", studioId, BulkVerb, Ticking(FirstScene, SecondScene)));
        await Assert.ThrowsAsync<InvalidOperationException>(
            () => host.Jobs.RunLastAsync(progress, TestCt));

        Assert.Equal(expected, Assert.Single(progress.Summaries));
    }

    // Nothing was sent for a scene that Whisparr has no row for, so nothing was refused.
    [Theory]
    [InlineData(true, "1 scene unmonitored, 1 not in Whisparr.")]
    [InlineData(false, "Nothing was unmonitored. Whisparr does not have the scenes.")]
    public async Task AnUnmonitoringRunCountsTheScenesWhisparrDoesNotHaveApart(bool holdsOne, string expected)
    {
        var progress = new RecordingJobProgress();
        await using var host = await MonitorHost.CreateAsync();
        host.Client.EntityCatalogues[MonitorHost.StudioRemoteIdValue] = holdsOne
            ? [RecordingWhisparrClient.CatalogueScene(FirstScene, monitored: true, instanceSceneId: 811)]
            : [];
        host.Client.Answering(
            nameof(IWhisparrClient.SetSceneMonitoredAsync), RecordingWhisparrClient.Json(200, "{}"));
        var studioId = await host.SeedIdentifiedStudioAsync();

        await ReadEnqueuedAsync(
            await host.PostRawAsync(
                "studio", studioId, BulkVerb, TickingToUnmonitor(FirstScene, SecondScene)));
        await host.Jobs.RunLastAsync(progress, TestCt);

        Assert.Equal(expected, Assert.Single(progress.Summaries));
        Assert.Equal(holdsOne ? 1 : 2, progress.Units.Count(unit => unit.Outcome == JobUnitOutcome.Skipped));
    }

    [Theory]
    [InlineData("monitor", "Nothing was monitored. Whisparr's answer is too large for Cove to read.")]
    [InlineData("search", "Nothing was searched. Whisparr's answer is too large for Cove to read.")]
    public async Task ARunOverACatalogueTooLargeToReadSaysSo(string verb, string expected)
    {
        var progress = new RecordingJobProgress();
        await using var host = await MonitorHost.CreateAsync();
        host.Client.CataloguesTooLarge.Add(MonitorHost.StudioRemoteIdValue);
        var studioId = await host.SeedIdentifiedStudioAsync();

        await ReadEnqueuedAsync(
            await host.PostRawAsync(
                "studio",
                studioId,
                BulkVerb,
                JsonSerializer.Serialize(new { providerSceneIds = new[] { FirstScene }, verb })));
        await Assert.ThrowsAsync<InvalidOperationException>(
            () => host.Jobs.RunLastAsync(progress, TestCt));

        Assert.Equal(expected, Assert.Single(progress.Summaries));
    }

    [Fact]
    public async Task ARunThatMarkedOneOfTwoIsNotRecordedAsFailed()
    {
        var progress = new RecordingJobProgress();
        await using var host = await MonitorHost.CreateAsync();
        host.Client.EntityCatalogues[MonitorHost.StudioRemoteIdValue] =
            [
                RecordingWhisparrClient.CatalogueScene(FirstScene, monitored: true, instanceSceneId: 811),
                RecordingWhisparrClient.CatalogueScene(SecondScene, monitored: true, instanceSceneId: 812),
            ];
        host.Client.Answering(
            nameof(RecordingWhisparrClient.SetSceneMonitoredAsync),
            RecordingWhisparrClient.Json(200, "{}"),
            RecordingWhisparrClient.Json(409, "{}"));
        var studioId = await host.SeedIdentifiedStudioAsync();

        await ReadEnqueuedAsync(
            await host.PostRawAsync(
                "studio", studioId, BulkVerb, TickingToUnmonitor(FirstScene, SecondScene)));

        await host.Jobs.RunLastAsync(progress, TestCt);

        Assert.Equal(
            "1 scene unmonitored, 1 refused by Whisparr.",
            Assert.Single(progress.Summaries));
        Assert.Equal([2], progress.DeclaredUnitCounts);
        Assert.Equal(
            [
                (FirstScene, JobUnitOutcome.Succeeded, true),
                (SecondScene, JobUnitOutcome.Failed, true),
            ],
            progress.Units.Select(unit => (unit.UnitId, unit.Outcome!.Value, unit.Disposed)));
    }

    [Fact]
    public async Task TheRunsOneLineReportsCountsAndNamesNoScene()
    {
        var progress = new RecordingJobProgress();
        await using var host = await MonitorHost.CreateAsync();
        host.Client.Answering(nameof(RecordingWhisparrClient.AddSceneAsync), RecordingWhisparrClient.Json(200, "{}"));
        var studioId = await host.SeedIdentifiedStudioAsync();

        await ReadEnqueuedAsync(
            await host.PostRawAsync("studio", studioId, BulkVerb, Ticking(FirstScene, SecondScene)));
        await host.Jobs.RunLastAsync(progress, TestCt);

        var reported = Assert.Single(progress.Summaries);

        Assert.Contains("2 scenes monitored", reported, StringComparison.Ordinal);
        Assert.DoesNotContain(FirstScene, reported, StringComparison.Ordinal);
        Assert.DoesNotContain(SecondScene, reported, StringComparison.Ordinal);
    }

    [Fact]
    public async Task ASearchSendsOneCommandNamingEveryHeldSceneAndCountsTheRest()
    {
        var progress = new RecordingJobProgress();
        await using var host = await MonitorHost.CreateAsync();
        host.Client.EntityCatalogues[MonitorHost.StudioRemoteIdValue] =
            [
                RecordingWhisparrClient.CatalogueScene(FirstScene, instanceSceneId: 811),
                RecordingWhisparrClient.CatalogueScene(SecondScene),
                RecordingWhisparrClient.CatalogueScene(ThirdScene, monitored: true, instanceSceneId: 813),
            ];
        host.Client
            .Answering(
                nameof(IWhisparrClient.SearchScenesAsync), RecordingWhisparrClient.Json(201, QueuedCommandRow))
            .Answering(
                nameof(IWhisparrClient.ReadCommandAsync), RecordingWhisparrClient.Json(200, QueuedCommandRow));
        var studioId = await host.SeedIdentifiedStudioAsync();

        await ReadEnqueuedAsync(
            await host.PostRawAsync(
                "studio", studioId, BulkVerb, TickingToSearch(FirstScene, SecondScene, ThirdScene, FirstScene)));
        await host.Jobs.RunLastAsync(progress, TestCt);

        var searched = Assert.Single(SearchesIn(host));
        Assert.Equal([811, 813], searched.EntityIds);
        Assert.Empty(FlippedIn(host));
        Assert.Empty(AddedIn(host));
        Assert.Equal(
            CommandOnTheInstance,
            Assert.Single(
                host.Client.IdAndBodyCalls,
                call => call.Verb == nameof(IWhisparrClient.ReadCommandAsync)).Id);
        Assert.Equal(
            "Whisparr is searching for 2 scenes. 1 skipped because Whisparr does not have it.",
            Assert.Single(progress.Summaries));
        Assert.Equal(
            [
                (FirstScene, JobUnitOutcome.Succeeded),
                (SecondScene, JobUnitOutcome.Skipped),
                (ThirdScene, JobUnitOutcome.Succeeded),
            ],
            progress.Units.Select(unit => (unit.UnitId, unit.Outcome!.Value)));
    }

    // A command naming no scene would run over nothing, which reads like a search that found nothing.
    [Fact]
    public async Task ASearchOverScenesWhisparrHoldsNoEntryForSendsNoCommand()
    {
        var progress = new RecordingJobProgress();
        await using var host = await MonitorHost.CreateAsync();
        host.Client.EntityCatalogues[MonitorHost.StudioRemoteIdValue] =
            [RecordingWhisparrClient.CatalogueScene(FirstScene)];
        var studioId = await host.SeedIdentifiedStudioAsync();

        await ReadEnqueuedAsync(
            await host.PostRawAsync("studio", studioId, BulkVerb, TickingToSearch(FirstScene, SecondScene)));
        await host.Jobs.RunLastAsync(progress, TestCt);

        Assert.Empty(host.Client.Acting);
        Assert.Equal(
            "Nothing was searched. Whisparr does not have the scenes.",
            Assert.Single(progress.Summaries));
    }

    [Fact]
    public async Task AMonitoringRunWhoseWhisparrStopsAnsweringStopsMarkingAndFailsSayingWhy()
    {
        var progress = new RecordingJobProgress();
        await using var host = await MonitorHost.CreateAsync();
        string[] scenes = [.. Enumerable.Range(1, 5).Select(n => $"{n:x8}-0000-4000-8000-000000000000")];
        host.Client.EntityCatalogues[MonitorHost.StudioRemoteIdValue] =
            [.. scenes.Select((scene, n) => RecordingWhisparrClient.CatalogueScene(scene, instanceSceneId: 811 + n))];
        host.Client.Unreachable.Add(nameof(IWhisparrClient.SetSceneMonitoredAsync));
        var studioId = await host.SeedIdentifiedStudioAsync();

        await ReadEnqueuedAsync(
            await host.PostRawAsync("studio", studioId, BulkVerb, Ticking(scenes)));
        var failure = await Assert.ThrowsAsync<WhisparrStoppedAnsweringException>(
            () => host.Jobs.RunLastAsync(progress, TestCt));

        Assert.Equal(
            "Whisparr stopped answering, so nothing more was sent to it. Start Whisparr, then run "
                + "this again.",
            failure.Message);
        Assert.Equal(
            3, host.Client.Verbs.Count(verb => verb == nameof(IWhisparrClient.SetSceneMonitoredAsync)));
        Assert.Equal(
            "0 scenes monitored, 3 not confirmed by Whisparr, then Whisparr stopped answering. Check that Whisparr is running.",
            Assert.Single(progress.Summaries));
    }

    [Fact]
    public async Task ASearchWhisparrDeclinedIsRecordedAsFailedAndIsNotSentAgain()
    {
        var progress = new RecordingJobProgress();
        await using var host = await MonitorHost.CreateAsync();
        host.Client.EntityCatalogues[MonitorHost.StudioRemoteIdValue] =
            [RecordingWhisparrClient.CatalogueScene(FirstScene, instanceSceneId: 811)];
        host.Client.Answering(
            nameof(IWhisparrClient.SearchScenesAsync), RecordingWhisparrClient.Json(400, "{}"));
        var studioId = await host.SeedIdentifiedStudioAsync();

        await ReadEnqueuedAsync(
            await host.PostRawAsync("studio", studioId, BulkVerb, TickingToSearch(FirstScene)));

        await Assert.ThrowsAsync<InvalidOperationException>(
            () => host.Jobs.RunLastAsync(progress, TestCt));

        Assert.Single(SearchesIn(host));
        Assert.Equal(
            "Nothing was searched. Whisparr refused the search. The reason is in Whisparr's System → Log Files.",
            Assert.Single(progress.Summaries));
        Assert.Equal(JobUnitOutcome.Failed, Assert.Single(progress.Units).Outcome);
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public async Task ASearchWhisparrTookAndCoveCouldNotConfirmSaysSoAndIsNotRecordedAsFailed(
        bool readBackAnswers)
    {
        var progress = new RecordingJobProgress();
        await using var host = await MonitorHost.CreateAsync();
        host.Client.EntityCatalogues[MonitorHost.StudioRemoteIdValue] =
            [
                RecordingWhisparrClient.CatalogueScene(FirstScene, instanceSceneId: 811),
                RecordingWhisparrClient.CatalogueScene(SecondScene),
            ];
        host.Client.Answering(
            nameof(IWhisparrClient.SearchScenesAsync), RecordingWhisparrClient.Json(201, QueuedCommandRow));
        if (readBackAnswers)
        {
            host.Client.Answering(
                nameof(IWhisparrClient.ReadCommandAsync), RecordingWhisparrClient.Json(404, ""));
        }
        else
        {
            host.Client.Unreachable.Add(nameof(IWhisparrClient.ReadCommandAsync));
        }

        var studioId = await host.SeedIdentifiedStudioAsync();

        await ReadEnqueuedAsync(
            await host.PostRawAsync(
                "studio", studioId, BulkVerb, TickingToSearch(FirstScene, SecondScene)));
        await host.Jobs.RunLastAsync(progress, TestCt);

        Assert.Single(SearchesIn(host));
        Assert.Equal(
            "Whisparr accepted the search, but Cove could not confirm it. 1 skipped because Whisparr "
                + "does not have it.",
            Assert.Single(progress.Summaries));
        Assert.Equal(
            [JobUnitOutcome.Failed, JobUnitOutcome.Skipped],
            progress.Units.Select(unit => unit.Outcome!.Value));
    }

    [Fact]
    public async Task ASearchWhoseCatalogueDidNotArriveSendsNoCommandAndIsRecordedAsFailed()
    {
        var progress = new RecordingJobProgress();
        await using var host = await MonitorHost.CreateAsync();
        host.Client.Unreachable.Add(nameof(RecordingWhisparrClient.ReadEntityCatalogueAsync));
        var studioId = await host.SeedIdentifiedStudioAsync();

        await ReadEnqueuedAsync(
            await host.PostRawAsync("studio", studioId, BulkVerb, TickingToSearch(FirstScene)));

        await Assert.ThrowsAsync<InvalidOperationException>(
            () => host.Jobs.RunLastAsync(progress, TestCt));

        Assert.Empty(host.Client.Acting);
        Assert.Equal(
            "Nothing was searched. Cove could not read the list of scenes. Try again.",
            Assert.Single(progress.Summaries));
    }
}
