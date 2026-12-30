using System.Net;
using System.Text.Json.Nodes;
using Cove.Core.Auth;
using Cove.Core.Entities;
using WhisparrSync.Api;
using WhisparrSync.Contracts;
using WhisparrSync.Tests.TestSupport;

namespace WhisparrSync.Tests.Scene;

// The tab of a video and the card of a missing scene remove a download the same way, so each case runs
// for the scene of one and of the other.
public sealed class RemoveDownloadTests
{
    private const string Video = ExampleLibrary.OwnedScene;

    private const string Missing = ExampleLibrary.OtherScene;

    [Theory]
    [InlineData(Video)]
    [InlineData(Missing)]
    public async Task TheSceneIsUnmonitoredFirstAndThenEachOfItsDownloadsIsRemovedOnItsOwn(string scene)
    {
        await using var host = await WhisparrSyncHost.StartReadyAsync(held: true);
        var id = SceneIdOf(host, scene);
        var (first, second) = (Queue(host, id), Queue(host, id, "paused"));

        var said = await RemoveAsync(host, scene);

        Assert.Equal(
            new DownloadRemovalResult(DownloadRemovalOutcome.Removed, RefusalKind.None), said);
        Assert.Equal(
            [
                $"GET /api/v5/queue/details?movieId={id}",
                $"PATCH /api/v5/movie/{id}",
                "GET /api/v5/queue/details",
                $"DELETE /api/v5/queue/{first}?removeFromClient=true&blocklist=false",
                "GET /api/v5/queue/details",
                $"DELETE /api/v5/queue/{second}?removeFromClient=true&blocklist=false",
            ],
            host.Whisparr.Requests
                .Where(sent => sent.Method != HttpMethod.Get || sent.Route.StartsWith("queue", StringComparison.Ordinal))
                .Select(sent => $"{sent.Method} {sent.Address.PathAndQuery}"));
        Assert.Empty(host.Whisparr.Queue);
        Assert.False(IsMonitored(host, scene));
    }

    [Theory]
    [InlineData(Video)]
    [InlineData(Missing)]
    public async Task AnExcludedSceneThatIsNotMonitoredLosesItsDownloadWhileDownloadsArePaused(string scene)
    {
        await using var host = await WhisparrSyncHost.StartReadyAsync(held: true, monitored: false);
        host.Whisparr.Excludes(scene);
        await host.PostAsync<DownloadsPauseResult>("downloads/pause");
        host.Whisparr.Forget();
        var download = Queue(host, SceneIdOf(host, scene));

        var said = await RemoveAsync(host, scene);

        Assert.Equal(new DownloadRemovalResult(DownloadRemovalOutcome.Removed, RefusalKind.None), said);
        Assert.Equal($"DELETE queue/{download}", Assert.Single(host.Whisparr.Writes).ToString());
    }

    // The file of a finished download can be the only copy the user has.
    [Theory]
    [InlineData(Video)]
    [InlineData(Missing)]
    public async Task AFinishedDownloadIsKeptBesideARunningOne(string scene)
    {
        await using var host = await WhisparrSyncHost.StartReadyAsync(held: true);
        var id = SceneIdOf(host, scene);
        var blocked = Queue(host, id, "completed", "importBlocked", left: 0);
        Queue(host, id);

        var said = await RemoveAsync(host, scene);

        Assert.Equal(
            new DownloadRemovalResult(DownloadRemovalOutcome.Removed, RefusalKind.None), said);
        Assert.Equal([blocked], InQueue(host));

        Assert.Equal(
            new DownloadRemovalResult(DownloadRemovalOutcome.NoDownloadFound, RefusalKind.None),
            await RemoveAsync(host, scene));
        Assert.Equal([blocked], InQueue(host));
        Assert.False(IsMonitored(host, scene));
    }

    // Whisparr answers the rows of every scene where it does not know the filter of the request.
    [Theory]
    [InlineData(Video)]
    [InlineData(Missing)]
    public async Task AWhisparrThatIgnoresTheFilterLosesNoDownloadOfAnotherScene(string scene)
    {
        await using var host = await WhisparrSyncHost.StartReadyAsync(held: true);
        host.Whisparr.IgnoresTheSceneOfAQueueRequest = true;
        var id = SceneIdOf(host, scene);
        var ofAnother = Queue(host, SceneIdOf(host, scene == Video ? Missing : Video));
        var ofNone = Queue(host, sceneId: null);
        var own = Queue(host, id);
        var leaves = Queue(host, id);
        AfterTheUnmonitor(host, () => Row(host, leaves)["movieId"] = SceneIdOf(host, scene == Video ? Missing : Video));

        var said = await RemoveAsync(host, scene);

        Assert.Equal(
            new DownloadRemovalResult(DownloadRemovalOutcome.Removed, RefusalKind.None), said);
        Assert.Equal([$"DELETE queue/{own}"], Removals(host));
        Assert.Equal([ofAnother, ofNone, leaves], InQueue(host));
    }

    // Whisparr looks for the scene of a download again when a scene changes, by the title alone. The
    // download can also have finished by then.
    [Theory]
    [InlineData("downloading", 500, DownloadRemovalOutcome.Removed)]
    [InlineData("importPending", 0, DownloadRemovalOutcome.NoDownloadFound)]
    [InlineData("importBlocked", 0, DownloadRemovalOutcome.NoDownloadFound)]
    [InlineData("importing", 0, DownloadRemovalOutcome.NoDownloadFound)]
    [InlineData("imported", 0, DownloadRemovalOutcome.NoDownloadFound)]
    public async Task ADownloadThatNamesNoSceneAnyMoreIsRemovedOnlyWhereItStillRuns(
        string state, int left, DownloadRemovalOutcome outcome)
    {
        foreach (var scene in new[] { Video, Missing })
        {
            await using var host = await WhisparrSyncHost.StartReadyAsync(held: true);
            var download = Queue(host, SceneIdOf(host, scene));
            AfterTheUnmonitor(host, () =>
            {
                var row = Row(host, download);
                row.Remove("movieId");
                row["status"] = left == 0 ? "completed" : "downloading";
                row["trackedDownloadState"] = state;
                row["sizeleft"] = left;
            });

            var said = await RemoveAsync(host, scene);

            Assert.Equal(new DownloadRemovalResult(outcome, RefusalKind.None), said);
            Assert.Equal(outcome is DownloadRemovalOutcome.Removed ? [] : [download], InQueue(host));
        }
    }

    [Theory]
    [InlineData(Video)]
    [InlineData(Missing)]
    public async Task ADownloadThatFinishesDuringTheUnmonitorIsKept(string scene)
    {
        await using var host = await WhisparrSyncHost.StartReadyAsync(held: true);
        var download = Queue(host, SceneIdOf(host, scene));
        AfterTheUnmonitor(host, () => Row(host, download)["sizeleft"] = 0);

        var said = await RemoveAsync(host, scene);

        Assert.Equal(DownloadRemovalOutcome.NoDownloadFound, said.Outcome);
        Assert.Empty(Removals(host));
    }

    // Whisparr answers a removal only once the download client has done it, and the other download goes on.
    [Theory]
    [InlineData(Video, true)]
    [InlineData(Video, false)]
    [InlineData(Missing, true)]
    [InlineData(Missing, false)]
    public async Task ADownloadThatFinishesOrChangesItsSceneDuringTheRemovalOfAnotherIsKept(
        string scene, bool finishes)
    {
        await using var host = await WhisparrSyncHost.StartReadyAsync(held: true);
        var id = SceneIdOf(host, scene);
        var ofAnother = SceneIdOf(host, scene == Video ? Missing : Video);
        var (first, second) = (Queue(host, id), Queue(host, id));
        host.Whisparr.AnsweringAfter = sent =>
        {
            if (sent.Is(HttpMethod.Delete, $"queue/{first}"))
            {
                Row(host, second)[finishes ? "sizeleft" : "movieId"] = finishes ? 0 : ofAnother;
            }

            return null;
        };

        var said = await RemoveAsync(host, scene);

        Assert.Equal(new DownloadRemovalResult(DownloadRemovalOutcome.Removed, RefusalKind.None), said);
        Assert.Equal([$"DELETE queue/{first}"], Removals(host));
        Assert.Equal([second], InQueue(host));
    }

    [Theory]
    [InlineData(HttpStatusCode.NotFound, DownloadRemovalOutcome.Removed, RefusalKind.None)]
    [InlineData(HttpStatusCode.BadRequest, DownloadRemovalOutcome.NotRemoved, RefusalKind.InstanceRefused)]
    [InlineData(HttpStatusCode.InternalServerError, DownloadRemovalOutcome.NotRemoved, RefusalKind.InstanceRefused)]
    public async Task ADownloadWhisparrDoesNotRemoveDoesNotStopTheNextOne(
        HttpStatusCode status, DownloadRemovalOutcome outcome, RefusalKind refusal)
    {
        foreach (var scene in new[] { Video, Missing })
        {
            await using var host = await WhisparrSyncHost.StartReadyAsync(held: true);
            var id = SceneIdOf(host, scene);
            var (first, second) = (Queue(host, id), Queue(host, id));
            host.Whisparr.Answering = sent => sent.Is(HttpMethod.Delete, $"queue/{first}")
                ? WhisparrDouble.Json(status, "{}")
                : null;

            var said = await RemoveAsync(host, scene);

            Assert.Equal(new DownloadRemovalResult(outcome, refusal), said);
            Assert.Equal([$"DELETE queue/{first}", $"DELETE queue/{second}"], Removals(host));
        }
    }

    [Fact]
    public async Task DownloadsThatWereAllGoneAlreadyAreNoDownloadFound()
    {
        await using var host = await WhisparrSyncHost.StartReadyAsync(held: true);
        var download = Queue(host, SceneIdOf(host, Video));
        host.Whisparr.Answering = sent => sent.Is(HttpMethod.Delete, $"queue/{download}")
            ? WhisparrDouble.Json(HttpStatusCode.NotFound, "{}")
            : null;

        Assert.Equal(
            new DownloadRemovalResult(DownloadRemovalOutcome.NoDownloadFound, RefusalKind.None),
            await RemoveAsync(host, Video));
    }

    // Whisparr can have removed the download before its answer was lost, so its queue is asked. A removal
    // is never sent again.
    [Theory]
    [InlineData(true, true)]
    [InlineData(false, true)]
    [InlineData(true, false)]
    public async Task ARemovalWithoutAnAnswerIsSettledFromTheQueueAndTheRestIsNotSent(
        bool wasRemoved, bool queueAnswers)
    {
        foreach (var scene in new[] { Video, Missing })
        {
            await using var host = await WhisparrSyncHost.StartReadyAsync(held: true);
            var id = SceneIdOf(host, scene);
            var first = Queue(host, id);
            Queue(host, id);
            HttpResponseMessage? Lose(SentRequest sent)
                => sent.Is(HttpMethod.Delete, $"queue/{first}")
                    || (!queueAnswers && sent.Is(HttpMethod.Get, "queue/details") && Removals(host).Any())
                        ? WhisparrDouble.Lost()
                        : null;
            if (wasRemoved)
            {
                host.Whisparr.AnsweringAfter = Lose;
            }
            else
            {
                host.Whisparr.Answering = Lose;
            }

            var said = await RemoveAsync(host, scene);

            Assert.Equal(
                new DownloadRemovalResult(DownloadRemovalOutcome.NotRemoved, RefusalKind.DidNotReachWhisparr), said);
            Assert.Equal([$"DELETE queue/{first}"], Removals(host));
        }
    }

    [Fact]
    public async Task TheOnlyDownloadIsRemovedWhereTheQueueSaysSoAfterALostAnswer()
    {
        await using var host = await WhisparrSyncHost.StartReadyAsync(held: true);
        Queue(host, SceneIdOf(host, Video));
        host.Whisparr.AnsweringAfter = sent => sent.Method == HttpMethod.Delete ? WhisparrDouble.Lost() : null;

        Assert.Equal(
            new DownloadRemovalResult(DownloadRemovalOutcome.Removed, RefusalKind.None),
            await RemoveAsync(host, Video));
    }

    [Theory]
    [InlineData(Video)]
    [InlineData(Missing)]
    public async Task ASceneThatIsNotUnmonitoredKeepsItsDownload(string scene)
    {
        await using var host = await WhisparrSyncHost.StartReadyAsync(held: true);
        Queue(host, SceneIdOf(host, scene));
        host.Whisparr.Answering = sent => sent.Method == HttpMethod.Patch ? WhisparrDouble.Error() : null;

        var said = await RemoveAsync(host, scene);

        Assert.Equal(
            new DownloadRemovalResult(DownloadRemovalOutcome.NothingChanged, RefusalKind.InstanceRefused), said);
        Assert.Empty(Removals(host));
    }

    // Read as an empty queue, the answer would say that nothing downloads.
    [Theory]
    [InlineData(false, DownloadRemovalOutcome.NothingChanged)]
    [InlineData(true, DownloadRemovalOutcome.NotRemoved)]
    public async Task AQueueThatIsNotReadRemovesNothing(bool afterTheUnmonitor, DownloadRemovalOutcome outcome)
    {
        foreach (var scene in new[] { Video, Missing })
        {
            await using var host = await WhisparrSyncHost.StartReadyAsync(held: true);
            Queue(host, SceneIdOf(host, scene));
            host.Whisparr.Answering = sent => sent.Is(HttpMethod.Get, "queue/details")
                && (!afterTheUnmonitor || host.Whisparr.Writes.Count > 0)
                    ? WhisparrDouble.Lost()
                    : null;

            var said = await RemoveAsync(host, scene);

            Assert.Equal(new DownloadRemovalResult(outcome, RefusalKind.DidNotReachWhisparr), said);
            Assert.Equal(!afterTheUnmonitor, IsMonitored(host, scene));
            Assert.Empty(Removals(host));
        }
    }

    [Theory]
    [InlineData(Video)]
    [InlineData(Missing)]
    public async Task ASceneWhisparrDoesNotHaveChangesNothing(string scene)
    {
        await using var host = await WhisparrSyncHost.StartReadyAsync(held: false);

        Assert.Equal(
            new DownloadRemovalResult(
                DownloadRemovalOutcome.NothingChanged, RefusalKind.WhisparrHasNoEntryForScene),
            await RemoveAsync(host, scene));
        Assert.Empty(host.Whisparr.Writes);
    }

    // The movie has the ID of a scene that is monitored and that downloads.
    [Fact]
    public async Task AMovieIsRefusedAndTheSceneOfItsIdKeepsItsDownload()
    {
        await using var host = await WhisparrSyncHost.StartReadyAsync(held: true);
        var download = Queue(host, SceneIdOf(host, Missing));
        var movie = await host.TakeMovieAsync(host.Whisparr.HoldsMovie());
        await host.GiveSceneIdAsync(movie, Missing);
        host.Whisparr.Forget();

        Assert.Equal(
            new DownloadRemovalResult(DownloadRemovalOutcome.NothingChanged, RefusalKind.VideoIsMovie),
            await host.PostAsync<DownloadRemovalResult>($"scene/{movie}/remove-download"));
        Assert.Empty(host.Whisparr.Writes);
        Assert.Equal([download], InQueue(host));
        Assert.True(IsMonitored(host, Missing));
    }

    // It deletes data, so the account must be allowed to see the video too.
    [Fact]
    public async Task AVideoTheAccountMayNotSeeKeepsItsDownloadAndNothingIsSent()
    {
        await using var host = await WhisparrSyncHost.StartReadyAsync(held: true);
        Queue(host, SceneIdOf(host, Video));
        host.Caller = WhisparrSyncHost.CallerHolding(
            RoutePermissions.UseKey, Permissions.FilesDelete, Permissions.VideosRead);
        host.Authorization.Denied.Add((EntityKinds.Video, 1));

        Assert.Equal(Unreached, await RemoveAsync(host, Video));
        Assert.Empty(host.Whisparr.Requests);
    }

    // The address of a card can name any scene of the studio, also one that the library has. The library can
    // have it twice.
    [Theory]
    [InlineData("studio", false)]
    [InlineData("performer", false)]
    [InlineData("studio", true)]
    public async Task ACardDoesNotRemoveTheDownloadOfAVideoTheAccountMayNotSee(string kind, bool seesAnother)
    {
        await using var host = await WhisparrSyncHost.StartReadyAsync(held: true);
        Queue(host, SceneIdOf(host, Missing));
        if (seesAnother)
        {
            await host.Library.SceneAsync(Missing);
        }

        host.Authorization.Denied.Add((EntityKinds.Video, await host.Library.SceneAsync(Missing)));
        host.Caller = CardCaller();

        Assert.Equal(Unreached, await RemoveAsync(host, Missing, kind));
        Assert.Empty(host.Whisparr.Requests);
    }

    // Cove stores an ID as somebody typed it, and Whisparr has it in lower case.
    [Theory]
    [InlineData("33333333-3333-4333-8333-3333333333AB")]
    [InlineData("33333333-3333-4333-8333-3333333333aB")]
    public async Task ACardFindsTheVideoWhoseIdWasTypedInAnotherLetterCase(string typed)
    {
        const string Lettered = "33333333-3333-4333-8333-3333333333ab";
        await using var host = await WhisparrSyncHost.StartReadyAsync(held: true);
        host.Whisparr.Holds(
            host.Whisparr.Knows(Lettered, ExampleLibrary.Studio, [ExampleLibrary.Performer], "Lettered Scene"),
            monitored: true);
        Queue(host, SceneIdOf(host, Lettered));
        host.Authorization.Denied.Add(
            (EntityKinds.Video, await host.Library.SceneAsync(typed)));
        host.Caller = CardCaller();

        Assert.Equal(
            Unreached,
            await host.PostAsync<DownloadRemovalResult>($"entity/studio/1/missing/{Lettered}/remove-download"));
        Assert.Empty(host.Whisparr.Requests);
    }

    [Theory]
    [InlineData("studio", true)]
    [InlineData("studio", false)]
    [InlineData("performer", true)]
    [InlineData("performer", false)]
    public async Task ACardRemovesTheDownloadOfASceneTheAccountMaySeeOrThatHasNoVideo(string kind, bool hasVideo)
    {
        await using var host = await WhisparrSyncHost.StartReadyAsync(held: true);
        Queue(host, SceneIdOf(host, Missing));
        if (hasVideo)
        {
            await host.Library.SceneAsync(Missing);
        }

        host.Authorization.Denied.Add((EntityKinds.Video, 1));
        host.Caller = CardCaller();

        Assert.Equal(
            new DownloadRemovalResult(DownloadRemovalOutcome.Removed, RefusalKind.None),
            await RemoveAsync(host, Missing, kind));
        Assert.Empty(host.Whisparr.Queue);
    }

    // The account was checked for the studio or performer of the address, and that says nothing about
    // another one.
    [Theory]
    [InlineData("studio")]
    [InlineData("performer")]
    public async Task ACardDoesNotRemoveTheDownloadOfASceneOfAnotherStudioOrPerformer(string kind)
    {
        await using var host = await WhisparrSyncHost.StartReadyAsync(held: true);
        Queue(host, SceneIdOf(host, Missing));
        var row = host.Whisparr.SceneRow(Missing);
        row["studioForeignId"] = "another-studio";
        row["performerForeignIds"] = new JsonArray("another-performer");

        Assert.Equal(Unreached, await RemoveAsync(host, Missing, kind));
        Assert.Empty(host.Whisparr.Writes);
        Assert.Single(host.Whisparr.Queue);
    }

    // Unmonitored and still downloading is what the user did not ask for.
    [Fact]
    public async Task AReaderWhoLeavesAfterTheUnmonitorDoesNotStopTheRemoval()
    {
        await using var host = await WhisparrSyncHost.StartReadyAsync(held: true);
        var id = SceneIdOf(host, Video);
        Queue(host, id);
        Queue(host, id);
        using var left = new CancellationTokenSource();
        host.Whisparr.Arriving = sent => sent.Method == HttpMethod.Delete ? left.CancelAsync() : Task.CompletedTask;

        await host.RunRouteAsync("scene/{coveId}/remove-download", new { coveId = "1" }, new { }, left.Token);

        Assert.Empty(host.Whisparr.Queue);
    }

    [Theory]
    [InlineData(false, false, false)]
    [InlineData(true, false, false)]
    [InlineData(false, true, false)]
    [InlineData(true, true, true)]
    public async Task ARemovalIsOfferedOnlyToAnAccountWithBothPermissions(bool mayUse, bool mayDelete, bool offered)
    {
        await using var host = await WhisparrSyncHost.StartReadyAsync(held: true);
        Queue(host, SceneIdOf(host, Video));
        Queue(host, SceneIdOf(host, Missing));
        host.Caller = WhisparrSyncHost.CallerHolding(
        [
            Permissions.VideosRead,
            Permissions.StudiosRead,
            .. mayUse ? [RoutePermissions.UseKey] : Array.Empty<string>(),
            .. mayDelete ? [Permissions.FilesDelete] : Array.Empty<string>(),
        ]);

        Assert.Equal(offered, Assert.Single((await host.GetAsync<SceneDetailView>("scene/1")).Downloads).CanBeRemoved);
        Assert.Equal(offered, Assert.Single(Assert.Single((await host.MissingPageAsync()).Cards).Downloads).CanBeRemoved);
    }

    private static DownloadRemovalResult Unreached
        => new(DownloadRemovalOutcome.NothingChanged, RefusalKind.CallerMayNotReachThisEntity);

    private static CovePrincipal CardCaller()
        => WhisparrSyncHost.CallerHolding(
            RoutePermissions.UseKey,
            Permissions.FilesDelete,
            Permissions.VideosRead,
            Permissions.StudiosRead,
            Permissions.PerformersRead);

    private static Task<DownloadRemovalResult> RemoveAsync(
        WhisparrSyncHost host, string scene, string kind = "studio")
        => host.PostAsync<DownloadRemovalResult>(scene == Video
            ? "scene/1/remove-download"
            : $"entity/{kind}/1/missing/{Missing}/remove-download");

    private static int Queue(
        WhisparrSyncHost host, int? sceneId, string status = "downloading", string state = "downloading", int left = 500)
        => host.Whisparr.Queues(sceneId, status, state, left)["id"]!.GetValue<int>();

    private static void AfterTheUnmonitor(WhisparrSyncHost host, Action change)
        => host.Whisparr.AnsweringAfter = sent =>
        {
            if (sent.Method == HttpMethod.Patch)
            {
                change();
            }

            return null;
        };

    private static JsonObject Row(WhisparrSyncHost host, int id)
        => host.Whisparr.Queue.OfType<JsonObject>().Single(row => row["id"]!.GetValue<int>() == id);

    private static IEnumerable<int> InQueue(WhisparrSyncHost host)
        => host.Whisparr.Queue.Select(row => row!["id"]!.GetValue<int>());

    private static IEnumerable<string> Removals(WhisparrSyncHost host)
        => host.Whisparr.Writes.Where(sent => sent.Method == HttpMethod.Delete).Select(sent => sent.ToString());

    private static int SceneIdOf(WhisparrSyncHost host, string scene)
        => host.Whisparr.SceneRow(scene)["id"]!.GetValue<int>();

    private static bool IsMonitored(WhisparrSyncHost host, string scene)
        => host.Whisparr.SceneRow(scene)["monitored"]!.GetValue<bool>();
}
