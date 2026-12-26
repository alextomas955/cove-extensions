using System.Net;
using System.Net.Http.Json;
using System.Text;
using Cove.Core.Auth;
using Cove.Core.Interfaces;
using WhisparrSync.Contracts;
using WhisparrSync.Monitoring;
using WhisparrSync.Tests.TestSupport;
using WhisparrSync.Whisparr;

namespace WhisparrSync.Tests.Monitoring;

// Driven through the shipped registration rather than by calling the handler. A handler called
// directly agrees with a route mounted at the wrong pattern, bound to a body the browser cannot
// send, or reachable by a caller the declaration excludes.
public sealed class AddAllMissingRouteTests
{
    private const string HeldStudio =
        """{"id":9,"foreignId":"44e8ac11-9ed4-42e5-a9f4-bc2c138a5a6e","monitored":true}""";

    private const string HeldPerformer =
        """{"id":12,"foreignId":"9f0d6f27-1f3a-4a5f-8b21-6b2d3a5f9c10","monitored":true}""";

    private const string FirstScene = "023bacff-8d1d-4f27-bac5-bdaf833f5616";
    private const string SecondScene = "3c0a6b21-9f7d-4c58-a3e2-71b0d4f5e8a9";

    private const string CoveRoot = "/config/library";

    private const string SmuggledScene = "ffffffff-ffff-4fff-8fff-ffffffffffff";

    private static CancellationToken TestCt => TestContext.Current.CancellationToken;

    [Fact]
    public async Task AMonitoredStudioAnswersAcceptedWithAJobId()
    {
        await using var host = await HoldingHost();
        var studioId = await host.SeedIdentifiedStudioAsync();

        var answered = await host.AddAllMissingAsync("studio", studioId);
        var enqueued = await ReadEnqueued(answered);

        Assert.Equal(HttpStatusCode.Accepted, answered.StatusCode);
        Assert.NotNull(enqueued.JobId);
        Assert.Equal(MonitorRefusalKind.None, enqueued.Refusal);

        var job = Assert.Single(host.Jobs.Enqueued);
        Assert.StartsWith("ext:" + host.ExtensionId + ":", job.Type, StringComparison.Ordinal);
        Assert.EndsWith(AddAllMissingJob.JobId, job.Type, StringComparison.Ordinal);
    }

    [Fact]
    public async Task AMonitoredPerformerAnswersAcceptedWithAJobId()
    {
        await using var host = await HoldingHost();
        var performerId = await host.SeedPerformerAsync(
            MonitorHost.StoredEndpoint, MonitorHost.PerformerRemoteIdValue);

        var enqueued = await host.AddAllMissingViewAsync("performer", performerId);

        Assert.NotNull(enqueued.JobId);
        Assert.Equal(MonitorRefusalKind.None, enqueued.Refusal);
    }

    [Fact]
    public async Task TheRunIsNamedForItsEntityInCovesJobList()
    {
        await using var host = await HoldingHost();
        var performerId = await host.SeedPerformerAsync(
            MonitorHost.StoredEndpoint, MonitorHost.PerformerRemoteIdValue);

        await host.AddAllMissingViewAsync("performer", performerId);

        Assert.Equal(
            "[Whisparr Sync] Add my scenes, Performer 1",
            Assert.Single(host.Jobs.Enqueued).Description);
    }

    [Fact]
    public async Task AnEntityCarryingNoIdentityIsRefusedHavingReadOnlyTheSource()
    {
        await using var host = await HoldingHost();
        var studioId = await host.SeedStudioAsync(null, null);

        var enqueued = await host.AddAllMissingViewAsync("studio", studioId);

        Assert.Equal(MonitorRefusalKind.NoIdentityInThisNamespace, enqueued.Refusal);
        Assert.Null(enqueued.JobId);
        Assert.Equal([nameof(IWhisparrClient.ReadMetadataSourceAsync)], host.Client.Verbs);
        Assert.Empty(host.Jobs.Enqueued);
    }

    [Fact]
    public async Task AnEntityTheInstanceDoesNotHoldIsRefusedWithNoSceneSent()
    {
        await using var host = await MonitorHost.CreateAsync();
        var studioId = await host.SeedIdentifiedStudioAsync();

        var enqueued = await host.AddAllMissingViewAsync("studio", studioId);

        Assert.Equal(MonitorRefusalKind.InstanceHoldsNoSuchEntity, enqueued.Refusal);
        Assert.Null(enqueued.JobId);
        Assert.DoesNotContain(nameof(IWhisparrClient.AddSceneAsync), host.Client.Verbs);
        Assert.Empty(host.Jobs.Enqueued);
    }

    // The instance accepts a quality profile id of zero, echoes it back and then never acquires
    // anything, so refusing here is the only guard there is.
    [Fact]
    public async Task AnInstanceOfferingNoQualityProfileIsRefusedBeforeAnySceneIsSent()
    {
        await using var host = await HoldingHost();
        host.Client.Answering(
            nameof(IWhisparrClient.ReadQualityProfilesAsync), RecordingWhisparrClient.Json(200, "[]"));
        var studioId = await host.SeedIdentifiedStudioAsync();

        var enqueued = await host.AddAllMissingViewAsync("studio", studioId);

        Assert.Equal(MonitorRefusalKind.NoQualityProfile, enqueued.Refusal);
        Assert.Null(enqueued.JobId);
        Assert.DoesNotContain(nameof(IWhisparrClient.AddSceneAsync), host.Client.Verbs);
        Assert.Empty(host.Jobs.Enqueued);
    }

    [Fact]
    public async Task AnInstanceOfferingNoRootFolderIsRefusedBeforeAnySceneIsSent()
    {
        await using var host = await HoldingHost();
        host.Client.Answering(
            nameof(IWhisparrClient.ReadRootFoldersAsync), RecordingWhisparrClient.Json(200, "[]"));
        var studioId = await host.SeedIdentifiedStudioAsync();

        var enqueued = await host.AddAllMissingViewAsync("studio", studioId);

        Assert.Equal(MonitorRefusalKind.NoRootFolder, enqueued.Refusal);
        Assert.Null(enqueued.JobId);
        Assert.DoesNotContain(nameof(IWhisparrClient.AddSceneAsync), host.Client.Verbs);
        Assert.Empty(host.Jobs.Enqueued);
    }

    // The route creates items in the reader's Whisparr, so read permission alone cannot reach it.
    [Fact]
    public async Task ACallerHoldingOnlyReadIsRefused()
    {
        await using var host = await MonitorHost.CreateAsync(
            FakePrincipalAccessor.WithPermissions(Permissions.VideosRead));

        var answered = await host.AddAllMissingAsync("studio", 1);

        Assert.Equal(HttpStatusCode.Forbidden, answered.StatusCode);
        Assert.Empty(host.Client.Verbs);
    }

    // The refresh names the instance's own row id for the entity, read from its own record, so no
    // value a caller could supply reaches it.
    [Fact]
    public async Task TheEnqueuedRunAddsEachIdentifiedSceneOnceUnmonitoredRefreshesTheCatalogueOnceAndLinksTheFiles()
    {
        await using var host = await HoldingHost();
        host.Client.Answering(nameof(RecordingWhisparrClient.RefreshCatalogueAsync), RecordingWhisparrClient.Json(200, "{}"));
        host.Client.Answering(
            nameof(IWhisparrClient.AddSceneAsync), RecordingWhisparrClient.Json(201, """{"id":31}"""));
        var studioId = await host.SeedIdentifiedStudioAsync();
        var owned = await host.SeedStudioSceneAsync(studioId, MonitorHost.StoredEndpoint, FirstScene);
        await host.SeedSceneFileAsync(owned, CoveRoot + "/vixen");
        await host.ShareTheLibraryMountAsync();
        await host.SeedStudioSceneAsync(studioId, MonitorHost.StoredEndpoint, SecondScene);
        await host.SeedStudioSceneAsync(studioId, null, null);

        await host.AddAllMissingViewAsync("studio", studioId);
        var progress = new RecordingJobProgress();
        await host.Jobs.RunLastAsync(progress, TestCt);

        var added = host.Client.Acting
            .Where(call => call.Verb == nameof(IWhisparrClient.AddSceneAsync))
            .ToList();
        Assert.Equal([FirstScene, SecondScene], added.Select(call => call.ForeignId));
        Assert.All(added, call => Assert.False(call.Monitored));
        var refresh = Assert.Single(
            host.Client.Acting,
            call => call.Verb == nameof(IWhisparrClient.RefreshCatalogueAsync));
        Assert.Equal(9, refresh.EntityId);
        Assert.Equal(WhisparrEntityKind.Studio, refresh.Kind);
        Assert.Equal(
            "2 scenes added. "
                + "1 folder created, 1 file linked, 1 imported by Whisparr.",
            Assert.Single(progress.Summaries));
    }

    // The route declares no request record, so the value has nowhere to bind. The assertion is on
    // what left the process, not on what bound.
    [Fact]
    public async Task AnIdentifierACallerPutInABodyReachesNoOutboundRequest()
    {
        await using var host = await HoldingHost();
        host.Client.Answering(nameof(RecordingWhisparrClient.RefreshCatalogueAsync), RecordingWhisparrClient.Json(200, "{}"));
        host.Client.Answering(
            nameof(IWhisparrClient.AddSceneAsync), RecordingWhisparrClient.Json(201, """{"id":31}"""));
        var studioId = await host.SeedIdentifiedStudioAsync();
        await host.SeedStudioSceneAsync(studioId, MonitorHost.StoredEndpoint, FirstScene);

        using var smuggled = new StringContent(
            $$"""{"foreignId":"{{SmuggledScene}}","entityId":4242}""",
            Encoding.UTF8,
            "application/json");
        var answered = await host.Http.PostAsync(
            host.RouteFor("studio", studioId, "add-all-missing"), smuggled, TestCt);
        answered.EnsureSuccessStatusCode();
        await host.Jobs.RunLastAsync(new RecordingJobProgress(), TestCt);

        Assert.All(
            host.Client.Acting,
            call => Assert.NotEqual(SmuggledScene, call.ForeignId));
        Assert.All(host.Client.Acting, call => Assert.NotEqual(4242, call.EntityId));
    }

    [Fact]
    public async Task AnEntityNamingNoIdentifiedSceneOffersNothingAndRefreshesNothing()
    {
        await using var host = await HoldingHost();
        var studioId = await host.SeedIdentifiedStudioAsync();

        await host.AddAllMissingViewAsync("studio", studioId);
        await host.Jobs.RunLastAsync(new RecordingJobProgress(), TestCt);

        Assert.DoesNotContain(nameof(IWhisparrClient.AddSceneAsync), host.Client.Verbs);
        Assert.DoesNotContain(
            nameof(IWhisparrClient.RefreshCatalogueAsync), host.Client.Verbs);
    }

    [Fact]
    public async Task ARunWhoseWhisparrStopsAnsweringStopsAddingRefreshesNothingAndFailsSayingWhy()
    {
        await using var host = await HoldingHost();
        host.Client.Unreachable.Add(nameof(IWhisparrClient.AddSceneAsync));
        var studioId = await host.SeedIdentifiedStudioAsync();
        for (var scene = 1; scene <= 5; scene++)
        {
            await host.SeedStudioSceneAsync(
                studioId, MonitorHost.StoredEndpoint, $"{scene:x8}-0000-4000-8000-000000000000");
        }

        await host.AddAllMissingViewAsync("studio", studioId);
        var progress = new RecordingJobProgress();
        var failure = await Assert.ThrowsAsync<WhisparrStoppedAnsweringException>(
            () => host.Jobs.RunLastAsync(progress, TestCt));

        Assert.Equal(
            "Whisparr stopped answering, so nothing more was sent to it. Start Whisparr, then run "
                + "this again.",
            failure.Message);
        Assert.Equal(3, host.Client.Verbs.Count(verb => verb == nameof(IWhisparrClient.AddSceneAsync)));
        Assert.DoesNotContain(nameof(IWhisparrClient.RefreshCatalogueAsync), host.Client.Verbs);
        Assert.Equal(
            "0 scenes added, 3 not confirmed by Whisparr, then Whisparr stopped answering. Check that Whisparr is running.",
            Assert.Single(progress.Summaries));
    }

    // An add takes a scene off the exclusion list. A person put the first one there. Whisparr put
    // the second one there itself, for its release date, and turned down the first add of the third.
    [Fact]
    public async Task ASceneAPersonExcludedIsLeftOutAndOneOlderThanTheStudiosDateIsAdded()
    {
        const string olderScene = "7d1e5a0c-2b44-4f1a-9c3e-5b6a7c8d9e0f";
        await using var host = await HoldingHost();
        host.Client.Answering(
            nameof(IWhisparrClient.RefreshCatalogueAsync), RecordingWhisparrClient.Json(200, "{}"));
        host.Client.Answering(
            nameof(IWhisparrClient.AddSceneAsync), RecordingWhisparrClient.Json(201, """{"id":31}"""));
        host.Client.Excluded[FirstScene] = 57;
        host.Client.Excluded[SecondScene] = 58;
        host.Client.DateGated.UnionWith([SecondScene, olderScene]);
        var studioId = await host.SeedIdentifiedStudioAsync();
        await host.SeedStudioSceneAsync(studioId, MonitorHost.StoredEndpoint, FirstScene);
        await host.SeedStudioSceneAsync(studioId, MonitorHost.StoredEndpoint, SecondScene);
        await host.SeedStudioSceneAsync(studioId, MonitorHost.StoredEndpoint, olderScene);

        await host.AddAllMissingViewAsync("studio", studioId);
        var progress = new RecordingJobProgress();
        await host.Jobs.RunLastAsync(progress, TestCt);

        Assert.Equal(
            [SecondScene, olderScene, olderScene],
            host.Client.Acting
                .Where(call => call.Verb == nameof(IWhisparrClient.AddSceneAsync))
                .Select(call => call.ForeignId));
        Assert.StartsWith(
            "2 scenes added, 1 excluded in Whisparr. ",
            Assert.Single(progress.Summaries),
            StringComparison.Ordinal);
    }

    // The scene may be excluded, and an add would lift that.
    [Fact]
    public async Task ASceneWhoseExclusionCouldNotBeReadIsSentNoAddAndCountsAsUnanswered()
    {
        await using var host = await HoldingHost();
        host.Client.Answering(
            nameof(IWhisparrClient.RefreshCatalogueAsync), RecordingWhisparrClient.Json(200, "{}"));
        host.Client.ExclusionLookupDoesNotArrive = true;
        var studioId = await host.SeedIdentifiedStudioAsync();
        await host.SeedStudioSceneAsync(studioId, MonitorHost.StoredEndpoint, FirstScene);

        await host.AddAllMissingViewAsync("studio", studioId);
        var progress = new RecordingJobProgress();
        await Assert.ThrowsAsync<InvalidOperationException>(
            () => host.Jobs.RunLastAsync(progress, TestCt));

        Assert.DoesNotContain(nameof(IWhisparrClient.AddSceneAsync), host.Client.Verbs);
        Assert.StartsWith(
            "0 scenes added, 1 not confirmed by Whisparr. ",
            Assert.Single(progress.Summaries),
            StringComparison.Ordinal);
    }

    [Fact]
    public async Task ARunWhoseEverySceneWasRefusedIsRecordedAsFailed()
    {
        await using var host = await HoldingHost();
        host.Client
            .Answering(
                nameof(IWhisparrClient.RefreshCatalogueAsync), RecordingWhisparrClient.Json(200, "{}"))
            .Answering(nameof(IWhisparrClient.AddSceneAsync), RecordingWhisparrClient.Json(400, "[]"));
        var studioId = await host.SeedIdentifiedStudioAsync();
        await host.SeedStudioSceneAsync(studioId, MonitorHost.StoredEndpoint, FirstScene);
        await host.SeedStudioSceneAsync(studioId, MonitorHost.StoredEndpoint, SecondScene);

        await host.AddAllMissingViewAsync("studio", studioId);
        var progress = new RecordingJobProgress();
        var failure = await Assert.ThrowsAsync<InvalidOperationException>(
            () => host.Jobs.RunLastAsync(progress, TestCt));

        Assert.StartsWith(
            "Nothing was added. Whisparr refused all 2 scenes. The reason is in Whisparr's System → Log Files. ",
            failure.Message,
            StringComparison.Ordinal);
        Assert.Equal(failure.Message, Assert.Single(progress.Summaries));
    }

    // The scenes were added and their files were not linked, which a completed status alone hides.
    [Fact]
    public async Task ARunWhoseSetupIsIncompleteAtTheLinkStepReportsAFailure()
    {
        await using var host = await HoldingHost();
        host.Client
            .Answering(
                nameof(IWhisparrClient.RefreshCatalogueAsync), RecordingWhisparrClient.Json(200, "{}"))
            .Answering(
                nameof(IWhisparrClient.AddSceneAsync), RecordingWhisparrClient.Json(201, """{"id":31}"""));
        var studioId = await host.SeedIdentifiedStudioAsync();
        await host.SeedStudioSceneAsync(studioId, MonitorHost.StoredEndpoint, FirstScene);

        await host.AddAllMissingViewAsync("studio", studioId);
        host.ChangeSetupAfterTheRunStarts(MonitorHost.NotReady);
        var progress = new RecordingJobProgress();
        await host.Jobs.RunLastAsync(progress, TestCt);

        Assert.Equal(JobUnitOutcome.Failed, Assert.Single(progress.Units).Outcome);
        Assert.StartsWith(
            "1 scene added. No files were linked. ",
            Assert.Single(progress.Summaries),
            StringComparison.Ordinal);
    }

    [Fact]
    public async Task ARunCancelledAtTheLinkStepSaysWhatItAdded()
    {
        await using var host = await HostThatAddsOneSceneAsync();
        using var stopping = new CancellationTokenSource();
        AtTheLinkStep(host, () =>
        {
            stopping.Cancel();
            stopping.Token.ThrowIfCancellationRequested();
        });
        var progress = new RecordingJobProgress();

        await Assert.ThrowsAnyAsync<OperationCanceledException>(
            () => host.Jobs.RunLastAsync(progress, stopping.Token));

        Assert.Equal("1 scene added, then cancelled.", Assert.Single(progress.Summaries));
    }

    [Fact]
    public async Task ARunThatCannotReadTheMetadataSourceAtTheLinkStepSaysWhatItAdded()
    {
        await using var host = await HostThatAddsOneSceneAsync();
        AtTheLinkStep(
            host, () => host.Client.Unreachable.Add(nameof(IWhisparrClient.ReadMetadataSourceAsync)));
        var progress = new RecordingJobProgress();

        await Assert.ThrowsAsync<InvalidOperationException>(
            () => host.Jobs.RunLastAsync(progress, TestCt));

        Assert.Equal(
            "1 scene added. No files were linked. Cove could not read which metadata source Whisparr "
                + "uses.",
            Assert.Single(progress.Summaries));
    }

    // The setup is read again when the link step starts, and the refresh ends the adding.
    private static void AtTheLinkStep(MonitorHost host, Action act)
        => host.OnSetupReading = () =>
        {
            if (host.Client.Verbs.Contains(nameof(IWhisparrClient.RefreshCatalogueAsync)))
            {
                act();
            }
        };

    // The source is not locked, so every step of the run reads it again.
    private static async Task<MonitorHost> HostThatAddsOneSceneAsync()
    {
        var host = await HoldingHost();
        host.Client
            .Answering(
                nameof(IWhisparrClient.ReadMetadataSourceAsync),
                RecordingWhisparrClient.Json(200, """{"sceneMetadataSource":"stashDb","locked":false}"""))
            .Answering(
                nameof(IWhisparrClient.RefreshCatalogueAsync), RecordingWhisparrClient.Json(200, "{}"))
            .Answering(
                nameof(IWhisparrClient.AddSceneAsync), RecordingWhisparrClient.Json(201, """{"id":31}"""));
        var studioId = await host.SeedIdentifiedStudioAsync();
        await host.SeedStudioSceneAsync(studioId, MonitorHost.StoredEndpoint, FirstScene);
        await host.AddAllMissingViewAsync("studio", studioId);
        return host;
    }

    // Read as a studio with no scene to add, the reader would look for IDs their videos already have.
    [Fact]
    public async Task ARunThatCouldNotReadWhatAnAddNeedsFailsSayingSo()
    {
        await using var host = await HoldingHost();
        var studioId = await host.SeedIdentifiedStudioAsync();
        await host.SeedStudioSceneAsync(studioId, MonitorHost.StoredEndpoint, FirstScene);

        await host.AddAllMissingViewAsync("studio", studioId);
        host.Client.Unreachable.Add(nameof(IWhisparrClient.ReadQualityProfilesAsync));
        var progress = new RecordingJobProgress();
        var failure = await Assert.ThrowsAsync<InvalidOperationException>(
            () => host.Jobs.RunLastAsync(progress, TestCt));

        const string reason =
            "Nothing was added. Cove could not reach Whisparr. Check that Whisparr is running.";
        Assert.Equal(reason, failure.Message);
        Assert.Equal(reason, Assert.Single(progress.Summaries));
    }

    // The job can wait behind others for a long time after the route checked the setup.
    [Fact]
    public async Task ARunWhoseSetupIsIncompleteWhenItStartsSendsNothingAndFailsSayingWhy()
    {
        await using var host = await HoldingHost();
        var studioId = await host.SeedIdentifiedStudioAsync();
        await host.SeedStudioSceneAsync(studioId, MonitorHost.StoredEndpoint, FirstScene);
        var progress = new RecordingJobProgress();

        await host.AddAllMissingViewAsync("studio", studioId);
        host.Client.Verbs.Clear();
        host.Setup = MonitorHost.NotReady;
        var failure = await Assert.ThrowsAsync<InvalidOperationException>(
            () => host.Jobs.RunLastAsync(progress, TestCt));

        Assert.Empty(host.Client.Verbs);
        Assert.StartsWith(
            "Nothing was changed. Whisparr Sync setup is not finished.",
            Assert.Single(progress.Summaries),
            StringComparison.Ordinal);
        Assert.Equal(progress.Summaries[^1], failure.Message);
    }

    private static async Task<MonitorHost> HoldingHost()
    {
        var host = await MonitorHost.CreateAsync(
            libraryConfig: new CoveConfiguration { CovePaths = [new CovePath { Path = CoveRoot }] });
        host.Client
            .AnsweringThatScenesAreHeldElsewhere()
            .Answering(nameof(IWhisparrClient.ReadStudioAsync), RecordingWhisparrClient.Json(200, HeldStudio))
            .Answering(
                nameof(IWhisparrClient.ReadPerformerAsync),
                RecordingWhisparrClient.Json(200, HeldPerformer));
        return host;
    }

    private static async Task<AddAllMissingEnqueued> ReadEnqueued(HttpResponseMessage answered)
        => (await answered.Content.ReadFromJsonAsync<AddAllMissingEnqueued>(TestCt))!;
}
