using System.Globalization;
using System.Net;
using System.Net.Http.Json;
using System.Text;
using Cove.Core.Auth;
using Cove.Core.Interfaces;
using WhisparrSync.Connection;
using WhisparrSync.Contracts;
using WhisparrSync.Monitoring;
using WhisparrSync.Tests.TestSupport;
using WhisparrSync.Whisparr;

namespace WhisparrSync.Tests.Api;

// Driven through the shipped registration rather than by calling the handler. A handler called
// directly agrees with a route mounted at the wrong pattern, bound to a body the browser cannot
// send, or reachable by a caller the declaration excludes.
public sealed class SyncLibraryRouteTests
{
    private const string AcceptedFixture = "whisparr-v5-5.0.0.320-scene-add-accepted.json";

    private const string AlreadyHeldFixture = "whisparr-v5-5.0.0.320-scene-add-already-held.json";

    // The instance's own numeric scene id, as the accepted add fixture names it.
    private const int AcceptedSceneId = 1;

    private const int HeldSceneId = 412;

    private const string FirstScene = "023bacff-8d1d-4f27-bac5-bdaf833f5616";
    private const string SecondScene = "3c0a6b21-9f7d-4c58-a3e2-71b0d4f5e8a9";

    private const string LibraryFolder = "/library/one";

    private const string FirstFolder = "/library/one";

    private const string SecondFolder = "/library/two";

    private static CancellationToken TestCt => TestContext.Current.CancellationToken;

    // The one non-exclusive enqueue in this extension. A library-wide run enqueued exclusive holds
    // Cove's own scans and refreshes behind it for as long as the library is large.
    [Fact]
    public async Task ARunIsEnqueuedNonExclusiveAndAnswersItsJobId()
    {
        await using var host = await HoldingHost();

        var enqueued = await RunAsync(host);

        Assert.Equal(SyncRefusalKind.None, enqueued.Refusal);
        Assert.NotNull(enqueued.JobId);

        var job = Assert.Single(host.Jobs.Enqueued);
        Assert.False(job.Exclusive);
        Assert.StartsWith("ext:" + host.ExtensionId + ":", job.Type, StringComparison.Ordinal);
        Assert.EndsWith(SyncLibraryJob.JobId, job.Type, StringComparison.Ordinal);
        // The title is the job's own, and names no noun of what a run registers.
        Assert.NotEmpty(job.Description);
        Assert.DoesNotContain("scene", job.Description, StringComparison.OrdinalIgnoreCase);
    }

    // In-flight is read off the host's job list rather than a flag of this product's, so it clears
    // when the run ends and after a process restart. The refusal carries the running job's id.
    [Fact]
    public async Task ASecondRunIsRefusedByNameWhileTheFirstIsStillInFlight()
    {
        await using var host = await HoldingHost();

        var first = await RunAsync(host);
        var second = await RunAsync(host);

        Assert.Equal(SyncRefusalKind.AlreadyRunning, second.Refusal);
        Assert.Equal(first.JobId, second.JobId);
        Assert.Single(host.Jobs.Enqueued);
    }

    // The second press reaches the enqueue after the first has found no run and before the first
    // one's job is listed. It ends inside the wait only where nothing holds it back.
    [Fact]
    public async Task ASecondPressThatArrivesWhileTheFirstIsEnqueuedStartsNoSecondRun()
    {
        await using var host = await HoldingHost();
        Task<SyncEnqueued>? second = null;
        host.Jobs.OnEnqueue = () =>
        {
            second = Task.Run(() => RunAsync(host), TestCt);
            SpinWait.SpinUntil(() => second.IsCompleted, TimeSpan.FromSeconds(1));
        };

        await RunAsync(host);

        Assert.Equal(SyncRefusalKind.AlreadyRunning, (await second!).Refusal);
        Assert.Single(host.Jobs.Enqueued);
    }

    // A count taken while a run is in flight would describe a library the run is still changing.
    [Fact]
    public async Task ACountIsRefusedByNameWhileARunIsInFlight()
    {
        await using var host = await HoldingHost();
        await RunAsync(host);

        var answered = await host.Http.PostAsync(PreviewRoute(host), content: null, TestCt);
        answered.EnsureSuccessStatusCode();
        var count = (await answered.Content.ReadFromJsonAsync<SyncEnqueued>(TestCt))!;

        Assert.Equal(SyncRefusalKind.AlreadyRunning, count.Refusal);
        Assert.Null(count.JobId);
        Assert.Single(host.Jobs.Enqueued);
    }

    // The route declares the configure tier and the handler re-checks it.
    [Fact]
    public async Task ACallerWithoutTheConfigureTierIsRefusedBeforeAnythingIsEnqueued()
    {
        await using var host = await MonitorHost.CreateAsync(
            FakePrincipalAccessor.WithPermissions(Permissions.VideosRead));

        var answered = await PostAsync(host, alsoMonitor: false);

        Assert.Equal(HttpStatusCode.Forbidden, answered.StatusCode);
        Assert.Empty(host.Jobs.Enqueued);
        Assert.Empty(host.Client.Verbs);
    }

    // The seeded scene carrying no identifier in the connected namespace is not offered, because
    // there is nothing to name it by. The verb log covers every verb this product can issue, not
    // only the ones one interface declares.
    [Fact]
    public async Task TheRunOffersEveryIdentifiedSceneOnceAndAsksForNoAcquisition()
    {
        await using var host = await HoldingHost();
        var studioId = await host.SeedStudioAsync(null, null);
        await host.SeedStudioSceneAsync(studioId, MonitorHost.StoredEndpoint, FirstScene);
        await host.SeedStudioSceneAsync(studioId, MonitorHost.StoredEndpoint, SecondScene);
        await host.SeedStudioSceneAsync(studioId, null, null);

        await RunAsync(host);
        var progress = new RecordingJobProgress();
        await host.RunEnqueuedBatchAsync(progress);

        Assert.Equal(
            [FirstScene, SecondScene],
            host.Client.Acting
                .Where(call => call.Verb == nameof(IWhisparrClient.AddSceneAsync))
                .Select(call => call.ForeignId));
        Assert.Equal([2], progress.DeclaredUnitCounts);
        Assert.All(
            host.Client.Verbs,
            verb => Assert.DoesNotContain("Search", verb, StringComparison.Ordinal));
        Assert.All(
            host.Client.Verbs,
            verb => Assert.DoesNotContain("Grab", verb, StringComparison.Ordinal));
    }

    // Whisparr checks an add's folder before it refuses a scene it already holds, and that check
    // grows with what it holds, so an add per held scene made a large library's run take hours.
    [Fact]
    public async Task ASceneWhisparrAlreadyHoldsIsLookedUpAndNeverOfferedAnAdd()
    {
        await using var host = await HoldingHost();
        host.Client.HeldSceneCards[SecondScene] = new WhisparrHeldCard(false, false);
        var studioId = await host.SeedStudioAsync(null, null);
        await host.SeedStudioSceneAsync(studioId, MonitorHost.StoredEndpoint, FirstScene);
        await host.SeedStudioSceneAsync(studioId, MonitorHost.StoredEndpoint, SecondScene);

        await RunAsync(host);
        var progress = new RecordingJobProgress();
        await host.RunEnqueuedBatchAsync(progress);

        Assert.Equal(
            [
                nameof(IWhisparrClient.ReadHeldSceneCardsAsync),
                nameof(IWhisparrClient.AddSceneAsync),
                nameof(IWhisparrClient.ReadHeldSceneCardsAsync),
            ],
            host.Client.Verbs
                .Where(verb => verb is nameof(IWhisparrClient.ReadHeldSceneCardsAsync)
                    or nameof(IWhisparrClient.AddSceneAsync))
                .Take(3));
        Assert.Equal([[FirstScene], [SecondScene]], host.Client.SceneBatchReads.Take(2));
        Assert.Equal(
            [FirstScene],
            host.Client.Acting
                .Where(call => call.Verb == nameof(IWhisparrClient.AddSceneAsync))
                .Select(call => call.ForeignId));
        Assert.StartsWith("1 scene added, 1 already in Whisparr.", progress.Summaries[^1], StringComparison.Ordinal);
    }

    // An add takes a scene off the exclusion list, and with monitoring on Whisparr would then
    // download what a person told it not to.
    [Fact]
    public async Task ASceneAPersonExcludedIsSentNoAddAndNoMonitorAndIsCounted()
    {
        await using var host = await HoldingHost();
        host.Client.Answering(
            nameof(IWhisparrClient.SetSceneMonitoredAsync), RecordingWhisparrClient.Json(202, "{}"));
        host.Client.Excluded[SecondScene] = 57;
        var studioId = await host.SeedStudioAsync(null, null);
        await host.SeedStudioSceneAsync(studioId, MonitorHost.StoredEndpoint, FirstScene);
        await host.SeedStudioSceneAsync(studioId, MonitorHost.StoredEndpoint, SecondScene);

        await RunAsync(host, alsoMonitor: true);
        var progress = new RecordingJobProgress();
        await host.RunEnqueuedBatchAsync(progress);

        Assert.Equal(
            FirstScene,
            Assert.Single(
                host.Client.Acting,
                call => call.Verb == nameof(IWhisparrClient.AddSceneAsync)).ForeignId);
        Assert.StartsWith(
            "1 scene added, 1 excluded in Whisparr, 1 monitored.",
            progress.Summaries[^1],
            StringComparison.Ordinal);
    }

    // Whisparr downloads a monitored scene even while it is on the exclusion list. A date gate's
    // entry is no person's choice, and a list that was not read cannot say the scene is not excluded.
    [Theory]
    [InlineData(false, false, "Nothing was added. 1 scene already in Whisparr, 1 not monitored.", 0)]
    [InlineData(true, false, "Nothing was added. 1 scene already in Whisparr, 1 monitored.", 0)]
    [InlineData(false, true, "Nothing was added. 1 scene already in Whisparr, 1 not monitored.", 1)]
    public async Task AnExcludedSceneWhisparrAlreadyHasIsMonitoredOnlyWhereADateGateExcludedIt(
        bool byDateGate, bool listDoesNotArrive, string result, int failures)
    {
        await using var host = await HoldingHost();
        host.Client.HeldSceneCards[SecondScene] = new WhisparrHeldCard(false, false, HeldSceneId);
        host.Client.Excluded[SecondScene] = 57;
        host.Client.ExclusionLookupDoesNotArrive = listDoesNotArrive;
        if (byDateGate)
        {
            host.Client.DateGated.Add(SecondScene);
        }

        host.Client.Answering(
            nameof(IWhisparrClient.SetSceneMonitoredAsync), RecordingWhisparrClient.Json(202, "{}"));
        var studioId = await host.SeedStudioAsync(null, null);
        await host.SeedStudioSceneAsync(studioId, MonitorHost.StoredEndpoint, SecondScene);

        await RunAsync(host, alsoMonitor: true);
        var progress = new RecordingJobProgress();
        await host.RunEnqueuedBatchAsync(progress);

        Assert.Equal(
            byDateGate, host.Client.Verbs.Contains(nameof(IWhisparrClient.SetSceneMonitoredAsync)));
        Assert.StartsWith(result, progress.Summaries[^1], StringComparison.Ordinal);
        Assert.Equal(failures, progress.Units.Count(unit => unit.Outcome == JobUnitOutcome.Failed));
    }

    [Fact]
    public async Task ARunWhoseMonitoringWhisparrRefusedReportsAFailureBesideTheAddedScene()
    {
        await using var host = await HoldingHost();
        host.Client.Answering(
            nameof(IWhisparrClient.SetSceneMonitoredAsync), RecordingWhisparrClient.Json(409, "{}"));
        var studioId = await host.SeedStudioAsync(null, null);
        await host.SeedStudioSceneAsync(studioId, MonitorHost.StoredEndpoint, FirstScene);
        var progress = new RecordingJobProgress();

        await RunAsync(host, alsoMonitor: true);
        await host.RunEnqueuedBatchAsync(progress);

        Assert.Equal(
            [JobUnitOutcome.Succeeded, JobUnitOutcome.Failed],
            progress.Units.Select(unit => unit.Outcome!.Value));
        Assert.StartsWith(
            "1 scene added, 1 not monitored.",
            progress.Summaries[^1],
            StringComparison.Ordinal);
    }

    // A library sync offers every scene, so a read that cannot change the outcome is not sent.
    [Theory]
    [InlineData(true, true)]
    [InlineData(false, false)]
    public async Task ASceneWhisparrAlreadyHasIsNotLookedUpInTheExclusionsWhereNothingWouldChange(
        bool alreadyMonitored, bool alsoMonitor)
    {
        await using var host = await HoldingHost();
        host.Client.HeldSceneCards[SecondScene] = new WhisparrHeldCard(
            alreadyMonitored, false, HeldSceneId);
        host.Client.Answering(
            nameof(IWhisparrClient.SetSceneMonitoredAsync), RecordingWhisparrClient.Json(202, "{}"));
        var studioId = await host.SeedStudioAsync(null, null);
        await host.SeedStudioSceneAsync(studioId, MonitorHost.StoredEndpoint, SecondScene);

        await RunAsync(host, alsoMonitor);
        await host.RunEnqueuedBatchAsync(new RecordingJobProgress());

        Assert.Empty(host.Client.ExclusionLookups);
    }

    // The numeric id is not an identifier this product holds. It comes off the accepted add's
    // answer, or off one read of the scene where the add was refused as already held, so that scene
    // costs one extra request and a just-registered one costs none.
    [Fact]
    public async Task WithMonitoringOnBothANewSceneAndOneAlreadyHeldAreMonitoredByTheInstancesOwnId()
    {
        await using var host = await HoldingHost();
        host.Client
            .Answering(
                nameof(IWhisparrClient.AddSceneAsync),
                RecordingWhisparrClient.Json(201, ProbeFixtures.Read(AcceptedFixture)),
                RecordingWhisparrClient.Json(400, ProbeFixtures.Read(AlreadyHeldFixture)))
            .Answering(
                nameof(IWhisparrClient.ReadSceneByRemoteIdAsync),
                RecordingWhisparrClient.Json(200, HeldRow))
            .Answering(nameof(IWhisparrClient.SetSceneMonitoredAsync), RecordingWhisparrClient.Json(202, "{}"));

        var studioId = await host.SeedStudioAsync(null, null);
        await host.SeedStudioSceneAsync(studioId, MonitorHost.StoredEndpoint, FirstScene);
        await host.SeedStudioSceneAsync(studioId, MonitorHost.StoredEndpoint, SecondScene);

        await RunAsync(host, alsoMonitor: true);
        await host.RunEnqueuedBatchAsync(new RecordingJobProgress());

        var monitored = host.Client.Acting
            .Where(call => call.Verb == nameof(IWhisparrClient.SetSceneMonitoredAsync))
            .ToList();

        Assert.Equal([AcceptedSceneId, HeldSceneId], monitored.Select(call => call.EntityId));
        Assert.All(monitored, call => Assert.True(call.Monitored));
    }

    // The lookup row names the instance's id, so a scene it finds held is monitored with no read
    // of the scene by its identifier.
    [Fact]
    public async Task WithMonitoringOnASceneTheLookupFindsHeldIsMonitoredByTheIdTheLookupAnswered()
    {
        await using var host = await HoldingHost();
        host.Client.HeldSceneCards[SecondScene] = new WhisparrHeldCard(false, false, HeldSceneId);
        host.Client.Answering(
            nameof(IWhisparrClient.SetSceneMonitoredAsync), RecordingWhisparrClient.Json(202, "{}"));
        var studioId = await host.SeedStudioAsync(null, null);
        await host.SeedStudioSceneAsync(studioId, MonitorHost.StoredEndpoint, SecondScene);

        await RunAsync(host, alsoMonitor: true);
        await host.RunEnqueuedBatchAsync(new RecordingJobProgress());

        Assert.Equal(
            HeldSceneId,
            Assert.Single(
                host.Client.Acting,
                call => call.Verb == nameof(IWhisparrClient.SetSceneMonitoredAsync)).EntityId);
        Assert.DoesNotContain(nameof(IWhisparrClient.ReadSceneByRemoteIdAsync), host.Client.Verbs);
    }

    [Fact]
    public async Task WithMonitoringOffTheSceneIsAddedUnmonitoredAndNoFlagIsSet()
    {
        await using var host = await HoldingHost();
        var studioId = await host.SeedStudioAsync(null, null);
        await host.SeedStudioSceneAsync(studioId, MonitorHost.StoredEndpoint, FirstScene);

        await RunAsync(host, alsoMonitor: false);
        await host.RunEnqueuedBatchAsync(new RecordingJobProgress());

        Assert.False(Assert.Single(
            host.Client.Acting, call => call.Verb == nameof(IWhisparrClient.AddSceneAsync)).Monitored);
        Assert.DoesNotContain(
            nameof(IWhisparrClient.SetSceneMonitoredAsync), host.Client.Verbs);
    }

    // One row of the shape the per-scene read answers for a scene the instance holds.
    private static string HeldRow
        => string.Create(
            CultureInfo.InvariantCulture,
            $$"""[{"id":{{HeldSceneId}},"foreignId":"{{SecondScene}}","monitored":false}]""");

    // Registering a scene and linking its file are one gesture: a run that registered and stopped leaves every entry reading as missing while the reader owns the file.
    [Fact]
    public async Task TheRunLinksTheFilesItOwnsOnceItHasRegisteredThem()
    {
        await using var host = await LinkingHost();
        var studioId = await host.SeedStudioAsync(null, null);
        var videoId = await host.SeedStudioSceneAsync(studioId, MonitorHost.StoredEndpoint, FirstScene);
        await host.SeedSceneFileAsync(videoId, LibraryFolder);
        await host.ShareTheLibraryMountAsync();

        await RunAsync(host);
        await host.RunEnqueuedBatchAsync(new RecordingJobProgress());

        // The file the library owns is read, and the entry goes out addressed to the scene the run
        // registered rather than to anything the instance matched.
        Assert.Contains(
            host.Client.Acting,
            call => call.Verb == nameof(IWhisparrClient.ReadFileAsync));
        Assert.Contains(
            host.Client.Acting,
            call => call.Verb == nameof(RecordingWhisparrClient.AttachOwnedFilesAsync));
    }

    [Fact]
    public async Task ARunThatLeftAFileUnlinkedReportsAFailureBesideTheAddedScene()
    {
        await using var host = await LinkingHost();
        host.Client.Answering(
            nameof(RecordingWhisparrClient.AttachOwnedFilesAsync), RecordingWhisparrClient.Json(400, "{}"));
        var studioId = await host.SeedStudioAsync(null, null);
        var videoId = await host.SeedStudioSceneAsync(studioId, MonitorHost.StoredEndpoint, FirstScene);
        await host.SeedSceneFileAsync(videoId, LibraryFolder);
        await host.ShareTheLibraryMountAsync();
        var progress = new RecordingJobProgress();

        await RunAsync(host);
        await host.RunEnqueuedBatchAsync(progress);

        Assert.Equal(
            [JobUnitOutcome.Succeeded, JobUnitOutcome.Failed],
            progress.Units.Select(unit => unit.Outcome!.Value));
    }

    [Fact]
    public async Task ARunWhoseEverySceneWasRefusedFailsRecordsNoSyncAndTakesTheCountsAgain()
    {
        await using var host = await HoldingHost();
        host.Client.Answering(
            nameof(IWhisparrClient.AddSceneAsync), RecordingWhisparrClient.Json(400, "[]"));
        var studioId = await host.SeedStudioAsync(null, null);
        await host.SeedStudioSceneAsync(studioId, MonitorHost.StoredEndpoint, FirstScene);
        var progress = new RecordingJobProgress();

        await RunAsync(host);
        var failure = await Assert.ThrowsAsync<InvalidOperationException>(
            () => host.RunEnqueuedBatchAsync(progress));

        Assert.Equal(
            "Nothing was added. Whisparr refused the scene. The reason is in Whisparr's System → Log Files.",
            failure.Message);
        Assert.StartsWith(failure.Message, progress.Summaries[^1], StringComparison.Ordinal);
        var read = await ReadPreviewAsync(host);
        Assert.Null(read.LastSyncedAt);
        Assert.Equal(1, read.View?.NotYetThere);
    }

    // The second run finds the folder the first one made, so it reports none as created.
    [Fact]
    public async Task ARunOverScenesAnEarlierRunPlacedCountsNoFolderAsCreated()
    {
        await using var host = await LinkingHost();
        var studioId = await host.SeedStudioAsync(null, null);
        var videoId = await host.SeedStudioSceneAsync(studioId, MonitorHost.StoredEndpoint, FirstScene);
        await host.SeedSceneFileAsync(videoId, LibraryFolder);
        await host.ShareTheLibraryMountAsync();

        await RunAsync(host);
        var first = new RecordingJobProgress();
        await host.RunEnqueuedBatchAsync(first);
        await RunAsync(host);
        var second = new RecordingJobProgress();
        await host.RunEnqueuedBatchAsync(second);

        Assert.Equal("1 scene added. 1 folder created, 1 file linked, 1 imported by Whisparr.", first.Summaries[^1]);
        Assert.Equal("1 scene added. 1 file linked, 1 imported by Whisparr.", second.Summaries[^1]);
    }

    // The setup is read again when the run starts, minutes after the route answered. With the
    // hard-link setting turned off in between, every attached file would be copied in full.
    [Fact]
    public async Task ARunWhoseSetupIsIncompleteWhenItStartsSendsNothingAndFailsSayingWhy()
    {
        await using var host = await LinkingHost();
        var studioId = await host.SeedStudioAsync(null, null);
        var videoId = await host.SeedStudioSceneAsync(studioId, MonitorHost.StoredEndpoint, FirstScene);
        await host.SeedSceneFileAsync(videoId, LibraryFolder);
        await host.ShareTheLibraryMountAsync();
        var progress = new RecordingJobProgress();

        await RunAsync(host);
        host.Setup = MonitorHost.NotReady;
        var failure = await Assert.ThrowsAsync<InvalidOperationException>(
            () => host.RunEnqueuedBatchAsync(progress));

        Assert.Empty(host.Client.Verbs);
        Assert.Equal(
            "Nothing was changed. Whisparr Sync setup is not finished. The Import webhook "
                + "check failed. Finish the setup in Settings → Extensions → Whisparr Sync.",
            Assert.Single(progress.Summaries));
        Assert.Equal(progress.Summaries[^1], failure.Message);
    }

    // The page reads the summary of a failed run.
    [Fact]
    public async Task ARunThatGotNoAnswerAboutTheMetadataSourceFailsSayingWhy()
    {
        await using var host = await HoldingHost();
        host.Client.Unreachable.Add(nameof(IWhisparrClient.ReadMetadataSourceAsync));
        var progress = new RecordingJobProgress();

        await RunAsync(host);
        var failure = await Assert.ThrowsAsync<InvalidOperationException>(
            () => host.RunEnqueuedBatchAsync(progress));

        const string reason =
            "Nothing was added. Cove could not reach Whisparr. Check that Whisparr is running.";
        Assert.Equal(reason, failure.Message);
        Assert.Equal(reason, Assert.Single(progress.Summaries));
    }

    // The run acts through a connection it resolves after its own checks, so a save between the two
    // would offer the library to an instance nothing checked.
    [Fact]
    public async Task ARunWhoseConnectionMovedAfterItsChecksSendsNothing()
    {
        await using var host = await LinkingHost();

        await RunAsync(host);
        host.SetupAddress = "http://before-the-save:6969";

        await Assert.ThrowsAsync<ConnectionChangedException>(
            () => host.RunEnqueuedBatchAsync(new RecordingJobProgress()));
        Assert.Empty(host.Client.Verbs);
    }

    // The linking follows the walk out of each folder rather than the whole registration pass, so
    // a run stopped part way has linked the folders it already left.
    [Fact]
    public async Task EachFolderIsLinkedAsTheWalkLeavesItRatherThanAfterEveryScene()
    {
        await using var host = await LinkingHost();
        var studioId = await host.SeedStudioAsync(null, null);
        var first = await host.SeedStudioSceneAsync(studioId, MonitorHost.StoredEndpoint, FirstScene);
        var second = await host.SeedStudioSceneAsync(studioId, MonitorHost.StoredEndpoint, SecondScene);
        await host.SeedSceneFileAsync(first, FirstFolder);
        await host.SeedSceneFileAsync(second, SecondFolder);
        await host.ShareTheLibraryMountAsync();

        await RunAsync(host);
        await host.RunEnqueuedBatchAsync(new RecordingJobProgress());

        // One attach per folder the walk left: a folder attached twice would be one it re-entered,
        // and a folder missing would be one it left without linking.
        Assert.Equal(
            2,
            host.Client.Acting.Count(
                call => call.Verb == nameof(RecordingWhisparrClient.AttachOwnedFilesAsync)));
    }

    // The run is about to change what the counts describe, so a reader must not be shown them as
    // current while it goes.
    [Fact]
    public async Task EnqueuingARunForgetsTheCountsHeldBeforeIt()
    {
        await using var host = await HoldingHost();
        var studioId = await host.SeedStudioAsync(null, null);
        await host.SeedStudioSceneAsync(studioId, MonitorHost.StoredEndpoint, FirstScene);

        (await host.Http.PostAsync(PreviewRoute(host), content: null, TestCt)).EnsureSuccessStatusCode();
        await host.RunEnqueuedBatchAsync(new RecordingJobProgress());
        Assert.NotNull((await ReadPreviewAsync(host)).View);

        await RunAsync(host);

        Assert.Null((await ReadPreviewAsync(host)).View);
    }

    [Fact]
    public async Task AFinishedRunCountsAgainAndRecordsWhenItEnded()
    {
        var endedAt = new DateTimeOffset(2026, 9, 10, 12, 0, 0, TimeSpan.Zero);
        await using var host = await HoldingHost(new MovableClock(endedAt));
        var studioId = await host.SeedStudioAsync(null, null);
        await host.SeedStudioSceneAsync(studioId, MonitorHost.StoredEndpoint, FirstScene);
        await host.SeedStudioSceneAsync(studioId, null, null);

        await RunAsync(host);
        await host.RunEnqueuedBatchAsync(new RecordingJobProgress());

        var read = await ReadPreviewAsync(host);
        Assert.Equal(endedAt, read.LastSyncedAt);
        Assert.NotNull(read.View);
        Assert.Equal(1, read.View.NotYetThere);
        Assert.Equal(1, read.View.Skipped);
        // The standard StashDB address, because the stored options name no other.
        Assert.Equal("https://stashdb.org/graphql", read.View.Endpoint);
    }

    // The sync itself finished, so a count the instance stopped answering leaves the run's own
    // result standing rather than failing the job.
    [Fact]
    public async Task ACountAfterTheRunThatFailsLeavesTheRunFinishedAndRecorded()
    {
        var endedAt = new DateTimeOffset(2026, 9, 10, 12, 0, 0, TimeSpan.Zero);
        await using var host = await HoldingHost(new MovableClock(endedAt));
        var studioId = await host.SeedStudioAsync(null, null);
        await host.SeedStudioSceneAsync(studioId, MonitorHost.StoredEndpoint, FirstScene);
        host.Client.Unreachable.Add(nameof(IWhisparrClient.ReadHeldSceneCardsAsync));

        await RunAsync(host);
        await host.RunEnqueuedBatchAsync(new RecordingJobProgress());

        var read = await ReadPreviewAsync(host);
        Assert.Equal(endedAt, read.LastSyncedAt);
        Assert.Null(read.View);
        Assert.True(read.RecountFailed);
    }

    // Every scene was offered by then, so the summary the run already set reads as a finished sync.
    [Fact]
    public async Task ARunCancelledWhileItCountsAgainSaysThatItStoppedAndHoldsTheCountAsFailed()
    {
        await using var host = await LinkingHost();
        var studioId = await host.SeedStudioAsync(null, null);
        var videoId = await host.SeedStudioSceneAsync(studioId, MonitorHost.StoredEndpoint, FirstScene);
        await host.SeedSceneFileAsync(videoId, LibraryFolder);
        await host.ShareTheLibraryMountAsync();
        using var stopping = new CancellationTokenSource();
        host.Client.OnSceneBatchRead = () =>
        {
            if (host.Client.Verbs.Contains(nameof(IWhisparrClient.AddSceneAsync)))
            {
                stopping.Cancel();
                stopping.Token.ThrowIfCancellationRequested();
            }
        };
        var progress = new RecordingJobProgress();

        await RunAsync(host);
        await Assert.ThrowsAnyAsync<OperationCanceledException>(
            () => host.Jobs.RunLastAsync(progress, stopping.Token));

        Assert.Equal(
            "1 scene added, then cancelled. 1 folder created, 1 file linked, 1 imported by Whisparr.",
            progress.Summaries[^1]);
        var read = await ReadPreviewAsync(host);
        Assert.NotNull(read.LastSyncedAt);
        Assert.Null(read.View);
        Assert.True(read.RecountFailed);
    }

    // The run offered no scene, so it has no sync to record.
    [Theory]
    [InlineData(
        200,
        "Nothing was added. Whisparr has no quality profile. Add one in Whisparr's Settings → Profiles.")]
    [InlineData(
        401,
        "Nothing was added. Whisparr refused the request. The reason is in Whisparr's System → Log Files.")]
    [InlineData(
        null, "Nothing was added. Cove could not reach Whisparr. Check that Whisparr is running.")]
    public async Task ARunWithNoAddDefaultsFailsWithTheReasonAndRecordsNoSync(int? status, string expected)
    {
        await using var host = await HoldingHost();
        var studioId = await host.SeedStudioAsync(null, null);
        await host.SeedStudioSceneAsync(studioId, MonitorHost.StoredEndpoint, FirstScene);
        if (status is { } answered)
        {
            host.Client.Answering(
                nameof(IWhisparrClient.ReadQualityProfilesAsync), RecordingWhisparrClient.Json(answered, "[]"));
        }
        else
        {
            host.Client.Unreachable.Add(nameof(IWhisparrClient.ReadQualityProfilesAsync));
        }

        await RunAsync(host);
        var progress = new RecordingJobProgress();
        var failure = await Assert.ThrowsAsync<InvalidOperationException>(
            () => host.RunEnqueuedBatchAsync(progress));

        Assert.Equal(expected, failure.Message);
        Assert.Equal([expected], progress.Summaries);
        Assert.Empty(progress.DeclaredUnitCounts);
        var read = await ReadPreviewAsync(host);
        Assert.Null(read.LastSyncedAt);
        Assert.False(read.RecountFailed);
    }

    // Without the stop, a restart part way through a large library sends every remaining scene to
    // an instance that is not there and reports each as failed, under a run that completed.
    [Fact]
    public async Task ARunWhoseWhisparrStopsAnsweringStopsOfferingAndFailsSayingWhy()
    {
        await using var host = await HoldingHost();
        var studioId = await host.SeedStudioAsync(null, null);
        for (var scene = 1; scene <= 5; scene++)
        {
            await host.SeedStudioSceneAsync(
                studioId, MonitorHost.StoredEndpoint, $"{scene:x8}-0000-4000-8000-000000000000");
        }

        host.Client.Unreachable.Add(nameof(IWhisparrClient.AddSceneAsync));
        var progress = new RecordingJobProgress();

        await RunAsync(host);
        var failure = await Assert.ThrowsAsync<WhisparrStoppedAnsweringException>(
            () => host.RunEnqueuedBatchAsync(progress));

        Assert.Equal(
            "Whisparr stopped answering, so nothing more was sent to it. Start Whisparr, then run "
                + "this again.",
            failure.Message);
        Assert.Equal(
            3, host.Client.Verbs.Count(verb => verb == nameof(IWhisparrClient.AddSceneAsync)));
        Assert.Equal(
            "0 scenes added, 3 not confirmed by Whisparr, then Whisparr stopped answering. Check that Whisparr is running. "
                + "0 imported by Whisparr.",
            progress.Summaries[^1]);
        Assert.Null((await ReadPreviewAsync(host)).LastSyncedAt);
    }

    // A host whose instance takes every scene it is offered.
    private static async Task<MonitorHost> HoldingHost(TimeProvider? clock = null)
    {
        var host = await MonitorHost.CreateAsync(clock: clock);
        host.Client
            .Answering(
                nameof(IWhisparrClient.AddSceneAsync),
                RecordingWhisparrClient.Json(201, ProbeFixtures.Read(AcceptedFixture)));
        return host;
    }

    private static async Task<MonitorHost> LinkingHost()
    {
        var host = await MonitorHost.CreateAsync(
            libraryConfig: new CoveConfiguration { CovePaths = [new CovePath { Path = "/library" }] });
        host.Client
            .Answering(
                nameof(IWhisparrClient.ReadRootFoldersAsync),
                RecordingWhisparrClient.Json(200, """[{"id":1,"path":"/library","accessible":true}]"""))
            .Answering(
                nameof(IWhisparrClient.AddSceneAsync),
                RecordingWhisparrClient.Json(201, ProbeFixtures.Read(AcceptedFixture)))
            .Answering(
                nameof(RecordingWhisparrClient.AttachOwnedFilesAsync),
                RecordingWhisparrClient.Json(200, "{}"));
        return host;
    }

    private static async Task<SyncEnqueued> RunAsync(MonitorHost host, bool alsoMonitor = false)
    {
        var answered = await PostAsync(host, alsoMonitor);
        answered.EnsureSuccessStatusCode();
        return (await answered.Content.ReadFromJsonAsync<SyncEnqueued>(TestCt))!;
    }

    private static string PreviewRoute(MonitorHost host)
        => "/api/extensions/" + host.ExtensionId + "/sync/preview";

    private static async Task<SyncPreviewRead> ReadPreviewAsync(MonitorHost host)
        => (await host.Http.GetFromJsonAsync<SyncPreviewRead>(PreviewRoute(host), TestCt))!;

    private static async Task<HttpResponseMessage> PostAsync(MonitorHost host, bool alsoMonitor)
    {
        using var content = new StringContent(
            $$"""{"alsoMonitor":{{(alsoMonitor ? "true" : "false")}}}""",
            Encoding.UTF8,
            "application/json");

        return await host.Http.PostAsync(
            "/api/extensions/" + host.ExtensionId + "/sync/run", content, TestCt);
    }
}
