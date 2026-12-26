using System.Globalization;
using System.Net;
using System.Text.Json.Nodes;
using Cove.Core.Interfaces;
using Microsoft.EntityFrameworkCore;
using WhisparrSync.Contracts;
using WhisparrSync.Tests.TestSupport;

namespace WhisparrSync.Tests.Library;

// A sync of the library, from the press to what Whisparr holds afterwards.
public sealed class SyncLibraryRouteTests
{
    private static readonly string First = Id(1);

    private static readonly string Second = Id(2);

    // A run lasts as long as the library is large, so it holds up no other work of Cove's. A count taken
    // while it goes would describe a library that is still changing.
    [Fact]
    public async Task OnlyOneRunGoesAtATimeAndNoCountIsTakenBesideIt()
    {
        await using var host = await WhisparrSyncHost.StartSetUpAsync();

        var first = await PressAsync(host);
        var second = await PressAsync(host);
        var count = await host.PostAsync<SyncEnqueued>("sync/preview");

        Assert.Equal(SyncRefusalKind.None, first.Refusal);
        Assert.Equal(new SyncEnqueued(first.JobId, SyncRefusalKind.AlreadyRunning), second);
        Assert.Equal(new SyncEnqueued(null, SyncRefusalKind.AlreadyRunning), count);
        Assert.False(Assert.Single(host.Jobs.Enqueued).Exclusive);

        await host.RunJobsAsync();

        Assert.Equal(SyncRefusalKind.None, (await PressAsync(host)).Refusal);
    }

    // The second press arrives after the first has found no run and before the first one's job is listed.
    // It ends there where nothing holds it back, and waits for the lock where something does.
    [Fact]
    public async Task TwoPressesAtOnceStartOneRun()
    {
        await using var host = await WhisparrSyncHost.StartSetUpAsync();
        Task<SyncEnqueued>? second = null;
        host.Jobs.OnEnqueue = () =>
        {
            var waiting = Monitor.LockContentionCount;
            second = Task.Run(() => PressAsync(host), Ct);
            SpinWait.SpinUntil(
                () => second.IsCompleted || Monitor.LockContentionCount > waiting, TimeSpan.FromSeconds(10));
        };

        await PressAsync(host);

        Assert.Equal(SyncRefusalKind.AlreadyRunning, (await second!).Refusal);
        Assert.Single(host.Jobs.Enqueued);
    }

    // Whisparr checks the folder of an add before it refuses a scene it has, and that takes longer the
    // more scenes it has. So a scene is looked up first, and one it has is sent no add.
    [Fact]
    public async Task EachSceneWhisparrDoesNotHaveIsAddedUnmonitoredAndTheOthersAreLeftAlone()
    {
        await using var host = await WhisparrSyncHost.StartSetUpAsync();
        await HoldsAsync(host, Second, monitored: false);
        await OwnsAsync(host, First);
        await host.AddFileAsync(host.LibraryFolder + "/owned/unknown.mp4", await host.Library.SceneAsync());

        var ran = await host.SyncLibraryAsync();

        Assert.StartsWith("1 scene added, 1 already in Whisparr.", ran.Summaries[^1], StringComparison.Ordinal);
        Assert.Equal([3], ran.DeclaredUnitCounts);
        Assert.Equal(3, ran.Units.Count);
        Assert.Equal([First], Added(host));
        Assert.Equal([First, Second], host.Whisparr.Scenes.Select(IdOf).Order(StringComparer.Ordinal));
        Assert.All(host.Whisparr.Scenes, scene => Assert.False(IsMonitored(scene)));
        Assert.DoesNotContain(host.Whisparr.Writes, sent => sent.Method == HttpMethod.Patch);
        Assert.DoesNotContain(Second, ExclusionsRead(host));
    }

    // The answer of an add and the row of the lookup both name the scene's number in Whisparr, so no scene
    // is read a second time for it. What cannot change what happens is not asked.
    [Fact]
    public async Task WithMonitoringOnTheScenesWhisparrHasAreMonitoredToo()
    {
        await using var host = await WhisparrSyncHost.StartSetUpAsync();
        await HoldsAsync(host, Second, monitored: false);
        await HoldsAsync(host, Id(3), monitored: true);
        await OwnsAsync(host, First);

        var ran = await host.SyncLibraryAsync(alsoMonitor: true);

        Assert.StartsWith(
            "1 scene added, 2 already in Whisparr, 3 monitored.", ran.Summaries[^1], StringComparison.Ordinal);
        Assert.Equal(3, host.Whisparr.Scenes.Count);
        Assert.All(host.Whisparr.Scenes, scene => Assert.True(IsMonitored(scene)));
        Assert.DoesNotContain(host.Whisparr.Requests, sent => sent.Is(HttpMethod.Get, "movie"));
        Assert.DoesNotContain(Id(3), ExclusionsRead(host));
    }

    // The add is refused because Whisparr has the scene, which says no number, so the scene is read once.
    [Fact]
    public async Task ASceneTheLookupGotNoAnswerAboutIsStillFoundInWhisparrAndMonitored()
    {
        await using var host = await WhisparrSyncHost.StartSetUpAsync();
        await HoldsAsync(host, First, monitored: false);
        host.Whisparr.Answering = sent => sent.Is(HttpMethod.Post, "movie/list") && Added(host).Count == 0
            ? WhisparrDouble.Lost()
            : null;

        var ran = await host.SyncLibraryAsync(alsoMonitor: true);

        Assert.StartsWith(
            "Nothing was added. 1 scene already in Whisparr, 1 monitored.",
            ran.Summaries[^1],
            StringComparison.Ordinal);
        Assert.True(IsMonitored(Assert.Single(host.Whisparr.Scenes)));
    }

    // An add takes a scene off the exclusion list, and Whisparr would then download what a person told it
    // not to.
    [Fact]
    public async Task ASceneAPersonExcludedIsNotAddedAndStaysExcluded()
    {
        await using var host = await WhisparrSyncHost.StartSetUpAsync();
        await OwnsAsync(host, First);
        await OwnsAsync(host, Second);
        host.Whisparr.Excludes(Second);

        var ran = await host.SyncLibraryAsync(alsoMonitor: true);

        Assert.StartsWith(
            "1 scene added, 1 excluded in Whisparr, 1 monitored.", ran.Summaries[^1], StringComparison.Ordinal);
        Assert.Equal([First], Added(host));
        Assert.Equal(Second, IdOf(Assert.Single(host.Whisparr.Exclusions)));
    }

    // Whisparr downloads a monitored scene even while it is excluded. A studio's date is no person's
    // choice, and a list that was not read cannot say that the scene is not on it.
    [Theory]
    [InlineData("manual", true, false, 0)]
    [InlineData("studioAfterDate", true, true, 0)]
    [InlineData("studioAfterDate", false, false, 1)]
    public async Task AnExcludedSceneWhisparrHasIsMonitoredOnlyWhereAStudiosDateExcludedIt(
        string reason, bool listIsRead, bool monitored, int failures)
    {
        await using var host = await WhisparrSyncHost.StartSetUpAsync();
        await HoldsAsync(host, First, monitored: false);
        host.Whisparr.Excludes(First, reason);
        host.Whisparr.Answering = sent => sent.Is(HttpMethod.Get, "exclusions") && !listIsRead
            ? WhisparrDouble.Lost()
            : null;

        var ran = await host.SyncLibraryAsync(alsoMonitor: true);

        Assert.StartsWith(
            "Nothing was added. 1 scene already in Whisparr, 1 " + (monitored ? "monitored." : "not monitored."),
            ran.Summaries[^1],
            StringComparison.Ordinal);
        Assert.Equal(monitored, IsMonitored(Assert.Single(host.Whisparr.Scenes)));
        Assert.Equal(failures, ran.Units.Count(unit => unit.Outcome == JobUnitOutcome.Failed));
    }

    // Cove shows the run as finished with one failure, beside a scene that was added.
    [Theory]
    [InlineData("PATCH", "1 scene added, 1 not monitored.")]
    [InlineData("POST command", "1 scene added, 1 monitored.")]
    public async Task APartWhisparrRefusedIsAFailureBesideTheAddedScene(string refused, string said)
    {
        await using var host = await WhisparrSyncHost.StartSetUpAsync();
        await OwnsAsync(host, First);
        host.Whisparr.Answering = sent => sent.ToString().StartsWith(refused, StringComparison.Ordinal)
            ? WhisparrDouble.Json(HttpStatusCode.BadRequest, "{}")
            : null;

        var ran = await host.SyncLibraryAsync(alsoMonitor: true);

        Assert.StartsWith(said, ran.Summaries[^1], StringComparison.Ordinal);
        Assert.Equal([JobUnitOutcome.Succeeded, JobUnitOutcome.Failed], ran.Units.Select(unit => unit.Outcome!.Value));
        Assert.Equal(JobStatus.Completed, LastJob(host).Status);
    }

    // A scene that is only added reads as missing in Whisparr while the reader owns the file. A run that
    // is stopped has given each scene it added its file.
    [Fact]
    public async Task EachSceneGetsItsFileBeforeTheNextOneIsAdded()
    {
        await using var host = await WhisparrSyncHost.StartSetUpAsync();
        await OwnsAsync(host, First, folder: "one");
        await OwnsAsync(host, Second, folder: "two");
        host.Whisparr.Forget();

        var first = await host.SyncLibraryAsync();

        Assert.Equal(
            ["POST movie", "POST command", "POST movie", "POST command"],
            host.Whisparr.Writes.Select(sent => sent.ToString()));
        Assert.Equal(2, WhisparrSyncHost.LinksIn(host.LibraryFolder).Count);
        Assert.All(host.Whisparr.Scenes, scene => Assert.True(scene["hasFile"]!.GetValue<bool>()));
        Assert.Equal(
            "2 scenes added. 2 folders created, 2 files linked, 2 imported by Whisparr.", first.Summaries[^1]);
        host.Whisparr.Forget();

        var second = await host.SyncLibraryAsync();

        Assert.StartsWith(
            "Nothing was added. 2 scenes already in Whisparr. 2 files linked",
            second.Summaries[^1],
            StringComparison.Ordinal);
        Assert.Empty(host.Whisparr.Writes);
    }

    [Fact]
    public async Task ARunWhoseEverySceneWasRefusedFailsRecordsNoSyncAndCountsAgain()
    {
        await using var host = await WhisparrSyncHost.StartSetUpAsync();
        await OwnsAsync(host, First);
        host.Whisparr.Answering = sent => sent.Is(HttpMethod.Post, "movie")
            ? WhisparrDouble.Json(HttpStatusCode.BadRequest, "[]")
            : null;

        var ran = await host.SyncLibraryAsync();

        const string reason =
            "Nothing was added. Whisparr refused the scene. The reason is in Whisparr's System → Log Files.";
        Assert.Equal((JobStatus.Failed, reason), (LastJob(host).Status, LastJob(host).Error));
        Assert.StartsWith(reason, ran.Summaries[^1], StringComparison.Ordinal);
        var read = await ReadAsync(host);
        Assert.Null(read.LastSyncedAt);
        Assert.Equal(1, read.View?.NotYetThere);
    }

    // The run starts minutes after the press. Without hard links Whisparr would copy every file in full.
    [Fact]
    public async Task ARunWhoseSetupIsNotFinishedWhenItStartsSendsNothingAndSaysWhy()
    {
        await using var host = await WhisparrSyncHost.StartSetUpAsync();
        await OwnsAsync(host, First);
        await PressAsync(host);
        host.Whisparr.MediaManagement["copyUsingHardlinks"] = false;
        host.Whisparr.Forget();

        var ran = await host.RunJobsAsync();

        Assert.Empty(host.Whisparr.Writes);
        Assert.StartsWith(
            "Nothing was changed. Whisparr Sync setup is not finished.",
            Assert.Single(ran.Summaries),
            StringComparison.Ordinal);
        Assert.Equal((JobStatus.Failed, ran.Summaries[0]), (LastJob(host).Status, LastJob(host).Error));
    }

    // A save between the checks of a run and its first request would send the library to a Whisparr that
    // nothing checked.
    [Fact]
    public async Task ARunWhoseConnectionMovedAfterItsChecksSendsNothing()
    {
        await using var host = await WhisparrSyncHost.StartSetUpAsync();
        await OwnsAsync(host, First);
        await PressAsync(host);
        host.Whisparr.Forget();
        host.Whisparr.Arriving = sent => sent.Is(HttpMethod.Get, "config/mediamanagement")
            ? host.MoveConnectionAsync("http://another-whisparr:6969")
            : Task.CompletedTask;

        await host.RunJobsAsync();

        Assert.Equal(JobStatus.Failed, LastJob(host).Status);
        Assert.Empty(host.Whisparr.Writes);
        Assert.DoesNotContain(host.Whisparr.Requests, sent => sent.Address.Host == "another-whisparr");
    }

    [Fact]
    public async Task ACountIsForgottenAtThePressAndTakenAgainWhenTheRunEnds()
    {
        var clock = new MovableClock(new DateTimeOffset(2026, 9, 10, 12, 0, 0, TimeSpan.Zero));
        await using var host = await WhisparrSyncHost.StartSetUpAsync(clock);
        await OwnsAsync(host, First);
        await host.Library.SceneAsync();
        await host.PostAsync<SyncEnqueued>("sync/preview");
        await host.RunJobsAsync();
        Assert.Equal(1, (await ReadAsync(host)).View?.NotYetThere);

        await PressAsync(host);
        var going = await ReadAsync(host);
        Assert.Equal((true, null), (going.SyncRunning, going.View));

        clock.Advance(TimeSpan.FromHours(2));
        await host.RunJobsAsync();

        var ended = await ReadAsync(host);
        Assert.Equal(clock.GetUtcNow(), ended.LastSyncedAt);
        Assert.Equal((0, 1, 1), (ended.View!.NotYetThere, ended.View.AlreadyThere, ended.View.Skipped));
        Assert.False(ended.SyncRunning);
    }

    // The scenes were all offered by then, so the sync stands.
    [Theory]
    [InlineData(false, JobStatus.Completed, "1 scene added. 1 folder created, 1 file linked, 1 imported by Whisparr.")]
    [InlineData(
        true, JobStatus.Cancelled,
        "1 scene added, then cancelled. 1 folder created, 1 file linked, 1 imported by Whisparr.")]
    public async Task ACountAfterTheRunThatFailsOrIsCancelledLeavesTheSyncRecorded(
        bool cancelled, JobStatus status, string said)
    {
        await using var host = await WhisparrSyncHost.StartSetUpAsync();
        await OwnsAsync(host, First);
        using var stopping = new CancellationTokenSource();
        host.Whisparr.Arriving = async sent =>
        {
            if (sent.Is(HttpMethod.Post, "movie/list") && host.Whisparr.Commands.Count > 0)
            {
                await (cancelled ? stopping.CancelAsync() : throw new HttpRequestException("The connection was lost."));
            }
        };

        var ran = await host.SyncLibraryAsync(stopping: stopping);

        Assert.Equal(status, LastJob(host).Status);
        Assert.Equal(said, ran.Summaries[^1]);
        var read = await ReadAsync(host);
        Assert.NotNull(read.LastSyncedAt);
        Assert.Null(read.View);
        Assert.True(read.RecountFailed);
    }

    // A count can also fail in Cove, after the whole library was synced.
    [Fact]
    public async Task ACountAfterTheRunThatCoveCouldNotReadLeavesTheSyncCompleted()
    {
        await using var host = await WhisparrSyncHost.StartSetUpAsync();
        await OwnsAsync(host, First);
        host.Whisparr.Arriving = async sent =>
        {
            if (sent.Is(HttpMethod.Post, "movie/list") && host.Whisparr.Commands.Count > 0)
            {
                await using var db = host.NewContext();
                await db.Database.ExecuteSqlRawAsync("DROP TABLE \"VideoRemoteIds\"", Ct);
            }
        };

        var ran = await host.SyncLibraryAsync();

        var job = LastJob(host);
        Assert.Equal((JobStatus.Completed, null), (job.Status, job.Error));
        Assert.Equal("1 scene added. 1 folder created, 1 file linked, 1 imported by Whisparr.", ran.Summaries[^1]);
        Assert.True((await ReadAsync(host)).RecountFailed);
        Assert.Single(host.Log.Lines, line => line.Message.Contains("the count after a library sync could not be finished", StringComparison.Ordinal));
    }

    // The time of a sync is said of the Whisparr that is connected.
    [Fact]
    public async Task ASyncWhoseConnectionMovedWhileItRanIsNotRecorded()
    {
        await using var host = await WhisparrSyncHost.StartSetUpAsync();
        await OwnsAsync(host, First);
        host.Whisparr.Arriving = sent => sent.Is(HttpMethod.Post, "command")
            ? host.MoveConnectionAsync("http://another-whisparr:6969")
            : Task.CompletedTask;

        await host.SyncLibraryAsync();

        Assert.Equal([First], Added(host));
        Assert.Null((await host.StoredOptionsAsync()).Connection?.LastLibrarySyncAtUtc);
    }

    // Nothing was offered, so there is no sync to record.
    [Theory]
    [InlineData(200, "Nothing was added. Whisparr has no quality profile. Add one in Whisparr's Settings → Profiles.")]
    [InlineData(
        401, "Nothing was added. Whisparr refused the request. The reason is in Whisparr's System → Log Files.")]
    [InlineData(null, "Nothing was added. Cove could not reach Whisparr. Check that Whisparr is running.")]
    public async Task ARunThatFoundNoProfileToAddWithFailsWithTheReasonAndRecordsNoSync(int? status, string reason)
    {
        await using var host = await WhisparrSyncHost.StartSetUpAsync();
        await OwnsAsync(host, First);
        host.Whisparr.Answering = sent => (sent.Is(HttpMethod.Get, "qualityprofile"), status) switch
        {
            (false, _) => null,
            (_, { } answered) => WhisparrDouble.Json((HttpStatusCode)answered, "[]"),
            _ => WhisparrDouble.Lost(),
        };

        var ran = await host.SyncLibraryAsync();

        Assert.Equal((JobStatus.Failed, reason), (LastJob(host).Status, LastJob(host).Error));
        Assert.Equal([reason], ran.Summaries);
        Assert.Empty(ran.DeclaredUnitCounts);
        var read = await ReadAsync(host);
        Assert.Null(read.LastSyncedAt);
        Assert.False(read.RecountFailed);
    }

    // Whisparr can change its source until it has a scene, so Cove asks each time until then. The checks
    // of the run read it, and then the run does.
    [Fact]
    public async Task ARunThatGotNoAnswerAboutTheMetadataSourceSaysWhy()
    {
        await using var host = await WhisparrSyncHost.StartSetUpAsync();
        await OwnsAsync(host, First);
        host.Whisparr.MetadataSource["locked"] = false;
        await PressAsync(host);
        host.Whisparr.Forget();
        host.Whisparr.Answering = _ => host.Whisparr.Requests
            .Count(sent => sent.Is(HttpMethod.Get, "config/metadatasource")) > 1
                ? WhisparrDouble.Lost()
                : null;

        var ran = await host.RunJobsAsync();

        const string reason = "Nothing was added. Cove could not reach Whisparr. Check that Whisparr is running.";
        Assert.Equal((JobStatus.Failed, reason), (LastJob(host).Status, LastJob(host).Error));
        Assert.Equal([reason], ran.Summaries);
    }

    // Without the stop, a restart of Whisparr part way through a large library leaves every scene after
    // it as failed, in a run that finished. Each scene is offered once, because Whisparr can have taken an
    // add whose answer was lost.
    [Fact]
    public async Task ARunWhoseWhisparrStopsAnsweringStopsAndSaysWhy()
    {
        await using var host = await WhisparrSyncHost.StartSetUpAsync();
        for (var scene = 1; scene <= 5; scene++)
        {
            await OwnsAsync(host, Id(scene));
        }

        host.Whisparr.LosesTheConnectionOn(HttpMethod.Post, "movie");

        var ran = await host.SyncLibraryAsync();

        Assert.Equal([Id(1), Id(2), Id(3)], Added(host));
        Assert.Equal(
            (JobStatus.Failed,
                "Whisparr stopped answering, so nothing more was sent to it. Start Whisparr, then run this again."),
            (LastJob(host).Status, LastJob(host).Error));
        Assert.StartsWith(
            "0 scenes added, 3 not confirmed by Whisparr, then Whisparr stopped answering.",
            ran.Summaries[^1],
            StringComparison.Ordinal);
        Assert.Null((await ReadAsync(host)).LastSyncedAt);
    }

    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    private static string Id(int number)
        => number.ToString("x8", CultureInfo.InvariantCulture) + "-0000-4000-8000-000000000000";

    // A scene in Cove with its file, which Whisparr's metadata names too.
    private static async Task<KnownScene> OwnsAsync(WhisparrSyncHost host, string id, string folder = "owned")
    {
        await host.AddFileAsync($"{host.LibraryFolder}/{folder}/{id}.mp4", await host.Library.SceneAsync(id));
        return host.Whisparr.Knows(id);
    }

    // The same, and Whisparr has it where an earlier run put it.
    private static async Task HoldsAsync(WhisparrSyncHost host, string id, bool monitored)
    {
        await OwnsAsync(host, id);
        await host.SyncLibraryAsync();
        host.Whisparr.SceneRow(id)["monitored"] = monitored;
        host.Whisparr.Forget();
    }

    private static Task<SyncEnqueued> PressAsync(WhisparrSyncHost host, bool alsoMonitor = false)
        => host.PostAsync<SyncEnqueued>("sync/run", new SyncRunRequest(alsoMonitor));

    private static Task<SyncPreviewRead> ReadAsync(WhisparrSyncHost host)
        => host.GetAsync<SyncPreviewRead>("sync/preview");

    private static JobInfo LastJob(WhisparrSyncHost host) => host.Jobs.GetAllJobs()[^1];

    // Every scene an add was sent for, in order.
    private static List<string> Added(WhisparrSyncHost host)
        => [.. host.Whisparr.Requests
            .Where(sent => sent.Is(HttpMethod.Post, "movie"))
            .Select(sent => IdOf(sent.Json!))];

    private static IEnumerable<string?> ExclusionsRead(WhisparrSyncHost host)
        => host.Whisparr.Requests
            .Where(sent => sent.Is(HttpMethod.Get, "exclusions"))
            .Select(sent => sent.Query("stashId"));

    private static string IdOf(JsonNode scene) => scene["foreignId"]!.GetValue<string>();

    private static bool IsMonitored(JsonObject scene) => scene["monitored"]!.GetValue<bool>();
}
