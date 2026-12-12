using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using Cove.Core.Auth;
using Cove.Core.Entities;
using WhisparrSync.Contracts;
using WhisparrSync.Missing;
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

    [Fact]
    public async Task AWholePageOfTicksIsOneJob()
    {
        await using var host = await MonitorHost.CreateAsync();
        var studioId = await host.SeedIdentifiedStudioAsync();

        var page = Enumerable.Range(0, 40)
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
            Ticking([.. Enumerable.Range(0, 41).Select(index => $"scene-{index}")]),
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
            "1 monitored, 1 already monitored, 0 refused.",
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

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task AMonitoringRunWhoseCatalogueReadFailedStillRegistersThroughTheAdd(bool timedOut)
    {
        await using var host = await MonitorHost.CreateAsync();
        (timedOut ? host.Client.TimingOut : host.Client.Unreachable)
            .Add(nameof(RecordingWhisparrClient.ReadEntityCatalogueAsync));
        host.Client.Answering(
            nameof(RecordingWhisparrClient.AddSceneAsync), RecordingWhisparrClient.Json(200, "{}"));
        var studioId = await host.SeedIdentifiedStudioAsync();

        await ReadEnqueuedAsync(
            await host.PostRawAsync("studio", studioId, BulkVerb, Ticking(FirstScene, SecondScene)));
        await host.Jobs.RunLastAsync(new RecordingJobProgress(), TestCt);

        Assert.Equal([FirstScene, SecondScene], AddedIn(host));
    }

    // The add that stands in for a failed catalogue read meets every scene Whisparr already holds,
    // and its refusal says nothing about whether that scene is monitored.
    [Fact]
    public async Task AnAddWhisparrRefusesAsAlreadyHeldCountsAsRefusedNotAlreadyMonitored()
    {
        var progress = new RecordingJobProgress();
        await using var host = await MonitorHost.CreateAsync();
        host.Client.Unreachable.Add(nameof(RecordingWhisparrClient.ReadEntityCatalogueAsync));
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
            "1 monitored, 0 already monitored, 1 refused.",
            Assert.Single(progress.Summaries));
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
            "Nothing was unmonitored: Whisparr refused all 1.",
            Assert.Single(progress.Summaries));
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
            "1 unmonitored, 0 already unmonitored, 1 refused.",
            Assert.Single(progress.Summaries));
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

        Assert.Contains("2 monitored", reported, StringComparison.Ordinal);
        Assert.DoesNotContain(FirstScene, reported, StringComparison.Ordinal);
        Assert.DoesNotContain(SecondScene, reported, StringComparison.Ordinal);
    }
}
