using System.Net;
using System.Text.Json.Nodes;
using Cove.Core.Auth;
using WhisparrSync.Api;
using WhisparrSync.Contracts;
using WhisparrSync.Tests.TestSupport;

namespace WhisparrSync.Tests.StuckDownloads;

public sealed class StuckDownloadRouteTests
{
    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    private const string Download = "45D7602155E407F8973FAE9D6AC01833D7A87D85";
    private const string FileName = "hl1097-anna-river-4k.mp4";
    private const string Scene = "0e2e0e2e-0000-4000-8000-000000000001";

    [Fact]
    public async Task AWaitingDownloadIsListedBesideTheSceneWhisparrTakesItFor()
    {
        await using var host = await WhisparrSyncHost.StartAsync();
        var scene = Waiting(host);

        var view = await ListAsync(host);

        Assert.Equal(1, view.Count);
        var download = Assert.Single(view.Downloads);
        Assert.Equal(
            (Download, FileName, WhisparrDouble.MatchedById, true),
            (download.DownloadId, download.Name, download.Reason, download.MayImport));
        Assert.Equal(
            (scene["id"]!.GetValue<int>(), scene["title"]!.GetValue<string>(), "https://stashdb.org/scenes/" + Scene, "StashDB"),
            (download.Scene!.Id, download.Scene.Title, download.Scene.Url, download.Scene.SourceName));
        Assert.Equal(1, await CountAsync(host));
    }

    [Theory]
    [InlineData("movie")]
    [InlineData("jav")]
    public async Task ADownloadThatIsNotForASceneSaysSo(string itemType)
    {
        await using var host = await WhisparrSyncHost.StartAsync();
        var movie = host.Whisparr.HoldsMovie();
        movie["itemType"] = itemType;
        host.Whisparr.WaitsWith(movie, "MOVIE", "the.paper.kite.mkv");
        host.Whisparr.WaitsWith(null, "UNKNOWN", "unknown.mkv");

        Assert.Equal(
            [("MOVIE", null, true, false), ("UNKNOWN", null, false, false)],
            (await ListAsync(host)).Downloads.Select(row =>
                (row.DownloadId, row.Scene, row.IsNotAScene, row.MayImport)));
    }

    [Theory]
    [InlineData(true, true, true, true, "UserInvokedSearch", StuckNextSearch.Searches)]
    [InlineData(true, true, true, false, "UserInvokedSearch", StuckNextSearch.Searches)]
    [InlineData(true, true, true, false, "InteractiveSearch", StuckNextSearch.Picked)]
    [InlineData(true, true, true, true, "InteractiveSearch", StuckNextSearch.Searches)]
    [InlineData(true, true, false, true, "UserInvokedSearch", StuckNextSearch.TurnedOff)]
    [InlineData(true, true, false, false, "InteractiveSearch", StuckNextSearch.TurnedOff)]
    [InlineData(true, false, true, true, "UserInvokedSearch", StuckNextSearch.NotReleased)]
    [InlineData(false, true, true, true, "UserInvokedSearch", StuckNextSearch.NotMonitored)]
    public async Task CoveSaysWhetherWhisparrSearchesAgainAfterAReject(
        bool monitored, bool released, bool searchesAgain, bool alsoAfterAPick, string source, StuckNextSearch expected)
    {
        await using var host = await WhisparrSyncHost.StartAsync();
        var scene = Waiting(host);
        Grabbed(host, scene, source);
        Searching(host, isOn: true);

        // Only here, because the queue goes on listing the scene as it was.
        scene["monitored"] = monitored;
        scene["isAvailable"] = released;
        host.Whisparr.DownloadClientSettings["autoRedownloadFailed"] = searchesAgain;
        host.Whisparr.DownloadClientSettings["autoRedownloadFailedFromInteractiveSearch"] = alsoAfterAPick;

        Assert.Equal(new(expected, Text(scene, "title")!), await AfterRejectAsync(host));
    }

    // Whisparr matches the name of the file, which can fit another scene than the one it searched for.
    [Fact]
    public async Task TheSearchIsForTheSceneThatTheReleaseWasDownloadedFor()
    {
        await using var host = await WhisparrSyncHost.StartAsync();
        var shown = Waiting(host);
        var searched = Other(host);
        shown["monitored"] = false;
        searched["monitored"] = true;
        searched["isAvailable"] = true;
        Grabbed(host, shown, "UserInvokedSearch");
        Grabbed(host, searched, "UserInvokedSearch");
        Searching(host, isOn: true);

        Assert.Equal(new(StuckNextSearch.Searches, Text(searched, "title")!), await AfterRejectAsync(host));
    }

    // As in a pause of the downloads.
    [Fact]
    public async Task WhereNoIndexerIsSearchedAutomaticallyCoveDoesNotPromiseASearch()
    {
        await using var host = await WhisparrSyncHost.StartAsync();
        var scene = Waiting(host);
        scene["isAvailable"] = true;
        Searching(host, isOn: false);

        Assert.Equal(new(StuckNextSearch.NoIndexer, Text(scene, "title")!), await AfterRejectAsync(host));

        Searching(host, isOn: true);
        Assert.Equal(StuckNextSearch.Searches, (await AfterRejectAsync(host)).Search);
    }

    [Theory]
    [InlineData("GET history")]
    [InlineData("GET movie")]
    [InlineData("GET indexer")]
    [InlineData("GET config/downloadclient")]
    public async Task WhereWhisparrDoesNotSayItTheNextSearchIsUnknown(string lost)
    {
        await using var host = await WhisparrSyncHost.StartAsync();
        Assert.Equal(StuckAfterReject.Unknown, await AfterRejectAsync(host));

        var scene = Waiting(host);
        scene["isAvailable"] = true;
        Searching(host, isOn: true);
        Assert.Equal(StuckNextSearch.Searches, (await AfterRejectAsync(host)).Search);
        host.Whisparr.Answering = sent =>
            sent.ToString().StartsWith(lost, StringComparison.Ordinal) ? WhisparrDouble.Lost() : null;

        Assert.Equal(StuckAfterReject.Unknown, await AfterRejectAsync(host));
    }

    // Whisparr warns about every finished download of the client that is in no category, and those are
    // the user's own.
    [Fact]
    public async Task ADownloadWhisparrDidNotStartIsLeftOut()
    {
        await using var host = await WhisparrSyncHost.StartAsync();
        var foreign = host.Whisparr.WaitsWith(null, "FOREIGN", "holiday.mkv");
        foreign["trackedDownloadState"] = "downloading";
        foreign.Remove("indexer");
        var own = host.Whisparr.WaitsWith(null, "OWN", "unreadable.mkv");
        own["trackedDownloadState"] = "downloading";

        Assert.Equal("OWN", Assert.Single((await ListAsync(host)).Downloads).DownloadId);
        Assert.Equal(1, await CountAsync(host));
    }

    [Theory]
    [InlineData("status", "downloading")]
    [InlineData("trackedDownloadState", "importing")]
    public async Task ADownloadThatGoesOnByItselfIsLeftOut(string name, string value)
    {
        await using var host = await WhisparrSyncHost.StartAsync();
        Waiting(host);
        host.Whisparr.Queue[0]![name] = value;

        Assert.Equal(0, await CountAsync(host));
        Assert.Empty((await ListAsync(host)).Downloads);
    }

    [Fact]
    public async Task TheCountCoversEveryDownloadAndTheListOnlyTheFirstOnes()
    {
        await using var host = await WhisparrSyncHost.StartAsync();
        for (var one = 0; one < 25; one++)
        {
            host.Whisparr.WaitsWith(null, $"D{one}", $"{one}.mkv");
        }

        var view = await ListAsync(host);

        Assert.Equal(25, view.Count);
        Assert.Equal(Enumerable.Range(0, 20).Select(one => $"D{one}"), view.Downloads.Select(row => row.DownloadId));
        Assert.All(view.Downloads, row => Assert.False(row.MayImport));
    }

    // Otherwise a queue full of downloads for no scene would hide the ones Cove can import.
    [Fact]
    public async Task TheDownloadsCoveCanImportComeFirst()
    {
        await using var host = await WhisparrSyncHost.StartAsync();
        for (var one = 0; one < 20; one++)
        {
            host.Whisparr.WaitsWith(null, $"D{one}", $"{one}.mkv");
        }

        Waiting(host);

        Assert.Equal(
            Enumerable.Range(0, 19).Select(one => $"D{one}").Prepend(Download),
            (await ListAsync(host)).Downloads.Select(row => row.DownloadId));
    }

    [Theory]
    [InlineData(null, false, StuckImportState.NotImported)]
    [InlineData(null, true, StuckImportState.Imported)]
    [InlineData("queued", false, StuckImportState.Importing)]
    [InlineData("started", false, StuckImportState.Importing)]
    [InlineData("completed", false, StuckImportState.NotImported)]
    public async Task AnImportHasEndedOnlyWhereNoCommandForTheSceneIsLeft(
        string? command, bool hasFile, StuckImportState state)
    {
        await using var host = await WhisparrSyncHost.StartAsync();
        var scene = Waiting(host);
        var id = scene["id"]!.GetValue<int>();
        if (command is not null)
        {
            Importing(host, id, command);
        }

        if (hasFile)
        {
            host.Whisparr.HoldsFile(scene, "/config/library/held.mkv", 1);
        }

        Assert.Equal(state, await ProgressAsync(host, id));

        host.Whisparr.Unreachable = true;
        Assert.Equal(StuckImportState.NotRead, await ProgressAsync(host, id));
    }

    // Whisparr replaces a file the scene has.
    [Fact]
    public async Task ADownloadForASceneWithAFileIsNotOffered()
    {
        await using var host = await WhisparrSyncHost.StartAsync();
        var scene = host.Whisparr.Holds(host.Whisparr.Knows(Scene));
        host.Whisparr.HoldsFile(scene, "/config/library/held.mkv", 1);
        host.Whisparr.WaitsWith(scene, Download, FileName);

        var download = Assert.Single((await ListAsync(host)).Downloads);
        Assert.Equal((false, true), (download.MayImport, download.Scene!.HasFile));
    }

    [Fact]
    public async Task WhisparrsWordsNeedTheRightToReadFiles()
    {
        await using var host = await WhisparrSyncHost.StartSetUpAsync();
        var scene = Waiting(host);
        FileRow(host)["rejections"] = new JsonArray(WhisparrDouble.Rejection("Sample"));

        host.Caller = WhisparrSyncHost.CallerHolding(RoutePermissions.UseKey);
        Assert.Null(Assert.Single((await ListAsync(host)).Downloads).Reason);
        Assert.Equal((StuckImportOutcome.WhisparrObjects, null), Read(await ImportAsync(host, scene)));

        host.Caller = WhisparrSyncHost.CallerHolding(RoutePermissions.UseKey, Permissions.FilesRead);
        Assert.Equal(WhisparrDouble.MatchedById, Assert.Single((await ListAsync(host)).Downloads).Reason);
        Assert.Equal((StuckImportOutcome.WhisparrObjects, "Sample"), Read(await ImportAsync(host, scene)));
    }

    // Zero would say that nothing waits.
    [Fact]
    public async Task AQueueThatWasNotReadHasNoCount()
    {
        await using var connected = await WhisparrSyncHost.StartAsync();
        connected.Whisparr.Unreachable = true;
        Assert.Null(await CountAsync(connected));
        Assert.Null((await ListAsync(connected)).Count);

        await using var without = await WhisparrSyncHost.StartAsync(connected: false);
        Assert.Null(await CountAsync(without));
        Assert.Null((await ListAsync(without)).Count);
    }

    [Fact]
    public async Task AnImportSendsWhisparrsOwnReadingOfTheFileAndCopiesIt()
    {
        await using var host = await WhisparrSyncHost.StartSetUpAsync();
        var scene = Waiting(host);
        var file = FileRow(host).DeepClone();

        Assert.Equal((StuckImportOutcome.Sent, null), Read(await ImportAsync(host, scene)));

        var command = Assert.Single(host.Whisparr.Writes).Json!;
        Assert.Equal(("ManualImport", "copy"), (Text(command, "name"), Text(command, "importMode")));
        var sent = Assert.Single(command["files"]!.AsArray())!;
        Assert.Equal((Download, "/downloads/" + FileName), (Text(sent, "downloadId"), Text(sent, "path")));
        Assert.Equal(scene["id"]!.GetValue<int>(), sent["movieId"]!.GetValue<int>());
        Assert.All(["quality", "languages"], part => Assert.True(JsonNode.DeepEquals(file[part], sent[part]), part));
        Assert.Equal(0, await CountAsync(host));
    }

    [Theory]
    [InlineData("gone", StuckImportOutcome.NoLongerWaiting)]
    [InlineData("otherSceneInTheQueue", StuckImportOutcome.NoLongerWaiting)]
    [InlineData("otherSceneForTheFile", StuckImportOutcome.NoLongerWaiting)]
    [InlineData("goesOnByItself", StuckImportOutcome.NoLongerWaiting)]
    [InlineData("importing", StuckImportOutcome.AlreadyImporting)]
    [InlineData("severalFiles", StuckImportOutcome.SeveralFiles)]
    [InlineData("sceneHasFile", StuckImportOutcome.SceneHasFile)]
    [InlineData("objection", StuckImportOutcome.WhisparrObjects)]
    [InlineData("noFile", StuckImportOutcome.FileNotRead)]
    [InlineData("noQuality", StuckImportOutcome.FileNotRead)]
    [InlineData("noScene", StuckImportOutcome.FileNotRead)]
    public async Task NothingIsSentWhereTheFileCannotBeTakenForTheSceneTheUserSaw(
        string state, StuckImportOutcome outcome)
    {
        await using var host = await WhisparrSyncHost.StartSetUpAsync();
        var scene = Waiting(host);
        var other = Other(host);
        var row = host.Whisparr.Queue[0]!;
        var files = host.Whisparr.DownloadedFiles[Download];
        switch (state)
        {
            case "gone": host.Whisparr.Queue.Clear(); break;
            case "otherSceneInTheQueue": row["movieId"] = other["id"]!.GetValue<int>(); break;
            case "otherSceneForTheFile": files[0]!["movie"] = other.DeepClone(); break;
            case "goesOnByItself": row["trackedDownloadState"] = "importPending"; break;
            case "importing": Importing(host, scene["id"]!.GetValue<int>(), "started"); break;
            case "severalFiles": files.Add(files[0]!.DeepClone()); break;
            case "sceneHasFile": host.Whisparr.HoldsFile(scene, "/config/library/held.mkv", 1); break;
            case "objection": files[0]!["rejections"] = new JsonArray(WhisparrDouble.Rejection("Sample")); break;
            case "noFile": files.Clear(); break;
            case "noQuality": files[0]!.AsObject().Remove("quality"); break;
            case "noScene": files[0]!.AsObject().Remove("movie"); break;
            default: throw new ArgumentOutOfRangeException(nameof(state), state, null);
        }

        Assert.Equal(outcome, (await ImportAsync(host, scene)).Outcome);
        Assert.Empty(host.Whisparr.Writes);
    }

    // Whisparr would run both and keep the file of the second.
    [Fact]
    public async Task OfTwoDownloadsForOneSceneOnlyTheFirstIsSent()
    {
        await using var host = await WhisparrSyncHost.StartSetUpAsync();
        var scene = Waiting(host);
        host.Whisparr.WaitsWith(scene, "SECOND", "second.mkv");
        var secondSends = new TaskCompletionSource();
        var sends = 0;
        host.Whisparr.Arriving = async sent =>
        {
            if (!sent.Is(HttpMethod.Post, "command"))
            {
                return;
            }

            if (Interlocked.Increment(ref sends) > 1)
            {
                secondSends.SetResult();
                return;
            }

            // The first has made its checks. A second that does not wait for it arrives here in this time.
            await Task.WhenAny(secondSends.Task, Task.Delay(TimeSpan.FromSeconds(1), Ct));
        };

        var first = Task.Run(() => ImportAsync(host, scene), Ct);
        var second = Task.Run(() => ImportAsync(host, scene, "SECOND"), Ct);
        var outcomes = (await Task.WhenAll(first, second)).Select(result => result.Outcome).Order();

        Assert.Equal([StuckImportOutcome.Sent, StuckImportOutcome.SceneHasFile], outcomes);
        Assert.Single(host.Whisparr.Writes);
    }

    // Whisparr opens the file to read it, which gives another user time to reject the download.
    [Fact]
    public async Task ADownloadRejectedWhileItsFileIsReadIsNotImported()
    {
        await using var host = await WhisparrSyncHost.StartSetUpAsync();
        var scene = Waiting(host);
        host.Whisparr.Arriving = sent =>
        {
            if (sent.Is(HttpMethod.Get, "manualimport"))
            {
                host.Whisparr.Queue.Clear();
            }

            return Task.CompletedTask;
        };

        Assert.Equal(StuckImportOutcome.NoLongerWaiting, (await ImportAsync(host, scene)).Outcome);
        Assert.Empty(host.Whisparr.Writes);
    }

    [Theory]
    [InlineData("command")]
    [InlineData("movie")]
    public async Task NothingIsSentWhereItIsNotKnownWhetherTheSceneHasAFile(string route)
    {
        await using var host = await WhisparrSyncHost.StartSetUpAsync();
        var scene = Waiting(host);
        host.Whisparr.Answering = sent =>
            sent.Method == HttpMethod.Get && sent.ToString().StartsWith($"GET {route}", StringComparison.Ordinal)
                ? WhisparrDouble.Lost()
                : null;

        Assert.Equal(StuckImportOutcome.NotSent, (await ImportAsync(host, scene)).Outcome);
        Assert.Empty(host.Whisparr.Writes);
    }

    [Fact]
    public async Task AReadOrSendThatGotNoAnswerIsNotAnImport()
    {
        await using var host = await WhisparrSyncHost.StartSetUpAsync();
        var scene = Waiting(host);

        host.Whisparr.Answering = sent => sent.Is(HttpMethod.Get, "manualimport") ? WhisparrDouble.Lost() : null;
        Assert.Equal(RefusalKind.DidNotReachWhisparr, (await ImportAsync(host, scene)).Refusal);
        Assert.Empty(host.Whisparr.Writes);

        host.Whisparr.Answering = sent => sent.Is(HttpMethod.Post, "command") ? WhisparrDouble.Lost() : null;
        Assert.Equal(
            new StuckImportResult(StuckImportOutcome.NotSent, RefusalKind.InstanceDidNotReportTheChange, null),
            await ImportAsync(host, scene));
    }

    [Theory]
    [InlineData(null, 1)]
    [InlineData("", 1)]
    [InlineData(Download, null)]
    [InlineData(Download, 0)]
    public async Task ARequestThatNamesNoDownloadOrNoSceneIsRefused(string? downloadId, int? sceneId)
    {
        await using var host = await WhisparrSyncHost.StartSetUpAsync();
        host.Whisparr.Forget();

        using var answered = await host.PostRawAsync("downloads/stuck/import", new StuckImportRequest(downloadId, sceneId));

        Assert.Equal(HttpStatusCode.BadRequest, answered.StatusCode);
        Assert.DoesNotContain(host.Whisparr.Requests, sent => sent.Is(HttpMethod.Get, "queue"));
        Assert.Empty(host.Whisparr.Writes);
    }

    [Theory]
    [InlineData("reject", "false")]
    [InlineData("reject-and-delete", "true")]
    public async Task ARejectedDownloadIsBlockedAndItsFilesGoOnlyWhereAsked(string route, string deletes)
    {
        await using var host = await WhisparrSyncHost.StartSetUpAsync();
        var scene = Waiting(host);
        var queueId = host.Whisparr.Queue[0]!["id"];

        Assert.Equal(new(StuckRejectOutcome.Rejected, RefusalKind.None), await RejectAsync(host, scene, route));

        var sent = Assert.Single(host.Whisparr.Requests, sent => sent.Method == HttpMethod.Delete);
        Assert.StartsWith($"DELETE queue/{queueId}", sent.ToString(), StringComparison.Ordinal);
        Assert.Equal(
            (deletes, "true", "false"),
            (sent.Query("removeFromClient"), sent.Query("blocklist"), sent.Query("skipRedownload")));
        Assert.Equal(0, await CountAsync(host));
    }

    [Fact]
    public async Task ADownloadThatCannotBeImportedCanBeRejectedWhereWhisparrKnowsWhatItIsFor()
    {
        await using var host = await WhisparrSyncHost.StartSetUpAsync();
        var movie = host.Whisparr.HoldsMovie();
        host.Whisparr.WaitsWith(movie, "MOVIE", "the.paper.kite.mkv")["trackedDownloadStatus"] = "error";
        host.Whisparr.WaitsWith(null, "UNKNOWN", "unknown.mkv");

        // Whisparr blocks nothing for a download that the user added to the download client.
        host.Whisparr.WaitsWith(movie, "OWN", "own.mkv").Remove("indexer");
        Grabbed(host, movie, "UserInvokedSearch", "MOVIE");

        Assert.Equal(
            [("MOVIE", movie["id"]!.GetValue<int>()), ("UNKNOWN", (int?)null), ("OWN", null)],
            (await ListAsync(host)).Downloads.Select(row => (row.DownloadId, row.HeldId)));
        Assert.Equal(StuckRejectOutcome.Rejected, (await RejectAsync(host, movie, downloadId: "MOVIE")).Outcome);
        Assert.Equal(StuckRejectOutcome.NoLongerWaiting, (await RejectAsync(host, movie, downloadId: "UNKNOWN")).Outcome);
        Assert.Equal(StuckRejectOutcome.NoLongerWaiting, (await RejectAsync(host, movie, downloadId: "OWN")).Outcome);
        Assert.Equal(2, await CountAsync(host));
    }

    [Theory]
    [InlineData("gone", StuckRejectOutcome.NoLongerWaiting)]
    [InlineData("otherScene", StuckRejectOutcome.NoLongerWaiting)]
    [InlineData("withoutRecordOfTheRelease", StuckRejectOutcome.NoLongerWaiting)]
    [InlineData("goesOnByItself", StuckRejectOutcome.NoLongerWaiting)]
    [InlineData("importing", StuckRejectOutcome.Importing)]
    [InlineData("importingWhatItWasDownloadedFor", StuckRejectOutcome.Importing)]
    public async Task NothingIsRejectedThatIsNotWhatTheUserSaw(string state, StuckRejectOutcome outcome)
    {
        await using var host = await WhisparrSyncHost.StartSetUpAsync();
        var scene = Waiting(host);
        var row = host.Whisparr.Queue[0]!;
        switch (state)
        {
            case "gone": host.Whisparr.Queue.Clear(); break;
            case "otherScene": row["movieId"] = scene["id"]!.GetValue<int>() + 1; break;
            case "withoutRecordOfTheRelease": host.Whisparr.History.Clear(); break;
            case "goesOnByItself": row["trackedDownloadState"] = "importing"; break;
            case "importing": Importing(host, scene["id"]!.GetValue<int>(), "queued"); break;
            case "importingWhatItWasDownloadedFor":
                var searched = Other(host);
                Grabbed(host, searched, "UserInvokedSearch");
                Importing(host, searched["id"]!.GetValue<int>(), "queued");
                break;
            default: throw new ArgumentOutOfRangeException(nameof(state), state, null);
        }

        Assert.Equal(new(outcome, RefusalKind.None), await RejectAsync(host, scene, "reject-and-delete"));
        Assert.DoesNotContain(host.Whisparr.Requests, sent => sent.Method == HttpMethod.Delete);
    }

    [Theory]
    [InlineData("GET command", RefusalKind.DidNotReachWhisparr)]
    [InlineData("GET queue", RefusalKind.DidNotReachWhisparr)]
    [InlineData("GET history", RefusalKind.DidNotReachWhisparr)]
    [InlineData("DELETE queue", RefusalKind.InstanceDidNotReportTheChange)]
    public async Task AReadOrSendThatGotNoAnswerIsNotARejection(string lost, RefusalKind refusal)
    {
        await using var host = await WhisparrSyncHost.StartSetUpAsync();
        var scene = Waiting(host);
        host.Whisparr.Answering = sent =>
            sent.ToString().StartsWith(lost, StringComparison.Ordinal) ? WhisparrDouble.Lost() : null;

        Assert.Equal(new(StuckRejectOutcome.NotRejected, refusal), await RejectAsync(host, scene));
    }

    // Whisparr goes on listing a download for some seconds after its import.
    [Theory]
    [InlineData(false, StuckRejectOutcome.NoLongerWaiting)]
    [InlineData(true, StuckRejectOutcome.Rejected)]
    public async Task ADownloadThatWasJustImportedIsNotRejected(bool downloadedAgain, StuckRejectOutcome outcome)
    {
        await using var host = await WhisparrSyncHost.StartSetUpAsync();
        var scene = Waiting(host);
        host.Whisparr.Reports(Scene, "/config/library/held.mkv", 1, DateTimeOffset.UnixEpoch);
        host.Whisparr.History[0]!["downloadId"] = Download;
        if (downloadedAgain)
        {
            Grabbed(host, scene, "UserInvokedSearch");
        }

        Assert.Equal(new(outcome, RefusalKind.None), await RejectAsync(host, scene, "reject-and-delete"));
    }

    // Whisparr answers an error, and changes nothing, where the download client does not answer it.
    [Fact]
    public async Task ADownloadClientThatDoesNotAnswerIsARefusal()
    {
        await using var host = await WhisparrSyncHost.StartSetUpAsync();
        var scene = Waiting(host);
        host.Whisparr.Answering = sent =>
            sent.Method == HttpMethod.Delete ? new HttpResponseMessage(HttpStatusCode.InternalServerError) : null;

        Assert.Equal(
            new(StuckRejectOutcome.NotRejected, RefusalKind.InstanceRefused),
            await RejectAsync(host, scene, "reject-and-delete"));
    }

    [Fact]
    public async Task TheListSaysWhetherTheAccountMayDeleteFiles()
    {
        await using var host = await WhisparrSyncHost.StartAsync();
        host.Caller = WhisparrSyncHost.CallerHolding(RoutePermissions.UseKey);
        Assert.False((await ListAsync(host)).MayDeleteFiles);

        host.Caller = WhisparrSyncHost.CallerHolding(RoutePermissions.UseKey, Permissions.FilesDelete);
        Assert.True((await ListAsync(host)).MayDeleteFiles);
    }

    [Theory]
    [InlineData(null, 1)]
    [InlineData(Download, null)]
    [InlineData(Download, 0)]
    public async Task ARejectThatNamesNoDownloadOrNotWhatItIsForIsRefused(string? downloadId, int? heldId)
    {
        await using var host = await WhisparrSyncHost.StartSetUpAsync();
        host.Whisparr.Forget();

        using var answered = await host.PostRawAsync("downloads/stuck/reject", new StuckRejectRequest(downloadId, heldId));

        Assert.Equal(HttpStatusCode.BadRequest, answered.StatusCode);
        Assert.DoesNotContain(host.Whisparr.Requests, sent => sent.Is(HttpMethod.Get, "queue"));
    }

    private static JsonObject Waiting(WhisparrSyncHost host)
    {
        var scene = host.Whisparr.Holds(host.Whisparr.Knows(Scene));
        host.Whisparr.WaitsWith(scene, Download, FileName);
        Grabbed(host, scene, "UserInvokedSearch");
        host.Whisparr.Forget();
        return scene;
    }

    private static JsonObject Other(WhisparrSyncHost host)
        => host.Whisparr.Holds(host.Whisparr.Knows("0e2e0e2e-0000-4000-8000-000000000099"));

    private static void Searching(WhisparrSyncHost host, bool isOn)
        => host.Whisparr.HoldsIndexer("Indexer", isOn);

    private static void Grabbed(
        WhisparrSyncHost host, JsonObject held, string releaseSource, string downloadId = Download)
        => host.Whisparr.History.Insert(0, new JsonObject
        {
            ["eventType"] = "grabbed",
            ["date"] = "1970-01-01T00:00:00Z",
            ["downloadId"] = downloadId,
            ["movieId"] = held["id"]!.GetValue<int>(),
            ["data"] = new JsonObject { ["releaseSource"] = releaseSource },
        });

    private static void Importing(WhisparrSyncHost host, int sceneId, string status)
        => host.Whisparr.HoldsCommand("ManualImport", "files", 1, status)["body"]!["files"] =
            new JsonArray(new JsonObject { ["movieId"] = sceneId });

    private static async Task<StuckImportState> ProgressAsync(WhisparrSyncHost host, int sceneId)
        => (await host.GetAsync<StuckImportProgress>($"downloads/stuck/import/{sceneId}")).State;

    private static JsonObject FileRow(WhisparrSyncHost host)
        => host.Whisparr.DownloadedFiles[Download][0]!.AsObject();

    private static string? Text(JsonNode row, string name) => row[name]?.GetValue<string>();

    private static (StuckImportOutcome Outcome, string? Objection) Read(StuckImportResult result)
        => (result.Outcome, result.Objection);

    private static async Task<int?> CountAsync(WhisparrSyncHost host)
        => (await host.GetAsync<StuckDownloadCount>("downloads/stuck/count")).Count;

    private static Task<StuckDownloadsView> ListAsync(WhisparrSyncHost host)
        => host.GetAsync<StuckDownloadsView>("downloads/stuck");

    private static Task<StuckAfterReject> AfterRejectAsync(WhisparrSyncHost host)
        => host.GetAsync<StuckAfterReject>($"downloads/stuck/after-reject?downloadId={Download}");

    private static Task<StuckRejectResult> RejectAsync(
        WhisparrSyncHost host, JsonObject held, string route = "reject", string downloadId = Download)
        => host.PostAsync<StuckRejectResult>(
            $"downloads/stuck/{route}", new StuckRejectRequest(downloadId, held["id"]!.GetValue<int>()));

    private static Task<StuckImportResult> ImportAsync(
        WhisparrSyncHost host, JsonObject scene, string downloadId = Download)
        => host.PostAsync<StuckImportResult>(
            "downloads/stuck/import", new StuckImportRequest(downloadId, scene["id"]!.GetValue<int>()));
}
