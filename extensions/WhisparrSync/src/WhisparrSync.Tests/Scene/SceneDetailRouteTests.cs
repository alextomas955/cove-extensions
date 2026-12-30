using System.Net;
using System.Text.Json.Nodes;
using Cove.Core.Auth;
using WhisparrSync.Contracts;
using WhisparrSync.Tests.TestSupport;

namespace WhisparrSync.Tests.Scene;

public sealed class SceneDetailRouteTests
{
    private const string PageInWhisparr = "http://whisparr:6969/movie/" + ExampleLibrary.OwnedScene;

    private const string Leaf = """{"quality":{"id":3,"name":"WEBDL-1080p"},"items":[],"allowed":true}""";

    private const string Group =
        """
        {"id":1000,"name":"WEB 1080p","items":[{"quality":{"id":3,"name":"WEBDL-1080p"},"items":[],"allowed":true}],"allowed":true}
        """;

    // A cutoff is an id on the profile, of one quality or of a group. Whisparr keeps the id on a
    // profile that allows no upgrades and does not use it there.
    [Theory]
    [InlineData(Leaf, 3, true, "WEBDL-1080p")]
    [InlineData(Group, 1000, true, "WEB 1080p")]
    [InlineData(Leaf, 3, false, null)]
    [InlineData(Leaf, 99, true, null)]
    public async Task ASceneWithAFileSaysItsQualityItsProfileAndWhereTheProfileStops(
        string quality, int cutoff, bool upgradeAllowed, string? cutoffName)
    {
        await using var host = await ExampleLibrary.StartAsync(held: true);
        host.Whisparr.HoldsFile(host.Whisparr.SceneRow(ExampleLibrary.OwnedScene), "/data/elsewhere/scene.mp4", 10);
        var profile = host.Whisparr.QualityProfiles[0]!;
        profile["items"] = new JsonArray(JsonNode.Parse(quality));
        profile["cutoff"] = cutoff;
        profile["upgradeAllowed"] = upgradeAllowed;

        Assert.Equal(
            new SceneDetailView(
                RefusalKind.None, WhisparrEntityState.Monitored, "WEBDL-1080p", "Any", cutoffName,
                ProfileReadDidNotComplete: false, Source: null, CoveFileNotInWhisparr: false,
                QualityProfileId: 1, WhisparrUrl: PageInWhisparr),
            await ReadAsync(host));
    }

    // Whisparr downloads a monitored scene again where it has no file for it.
    [Theory]
    [InlineData(true, true, false, true)]
    [InlineData(false, true, false, true)]
    [InlineData(true, false, false, false)]
    [InlineData(true, true, true, false)]
    public async Task AFileInCoveIsSaidToBeMissingFromWhisparrOnlyWhereItsSceneThereHasNone(
        bool monitored, bool coveHasAFile, bool whisparrHasAFile, bool missing)
    {
        await using var host = await ExampleLibrary.StartAsync(held: true, monitored);
        if (whisparrHasAFile)
        {
            host.Whisparr.HoldsFile(host.Whisparr.SceneRow(ExampleLibrary.OwnedScene), "/data/elsewhere/scene.mp4", 10);
        }

        var scene = coveHasAFile ? 1 : await host.Library.SceneAsync(ExampleLibrary.OtherScene);

        var view = await ReadAsync(host, scene);

        Assert.Equal(monitored ? WhisparrEntityState.Monitored : WhisparrEntityState.Unmonitored, view.State);
        Assert.Equal(missing, view.CoveFileNotInWhisparr);
    }

    [Fact]
    public async Task ASceneThatIsNotInWhisparrHasNoProfileAndNoPageThere()
    {
        await using var host = await ExampleLibrary.StartAsync(held: false);

        Assert.Equal(
            new SceneDetailView(
                RefusalKind.None, WhisparrEntityState.NotAdded, null, null, null,
                ProfileReadDidNotComplete: false, Source: null, CoveFileNotInWhisparr: false),
            await ReadAsync(host));
    }

    // The scene's own row does not say it, and the list names other scenes too.
    [Theory]
    [InlineData(ExampleLibrary.OwnedScene, WhisparrEntityState.Excluded)]
    [InlineData(ExampleLibrary.OtherScene, WhisparrEntityState.Monitored)]
    public async Task ASceneOnTheExclusionListIsSaidToBeExcluded(string excluded, WhisparrEntityState state)
    {
        await using var host = await ExampleLibrary.StartAsync(held: true);
        host.Whisparr.Excludes(excluded);

        Assert.Equal(state, (await ReadAsync(host)).State);
    }

    // An exclusion list that was not read cannot say that the scene is not on it.
    [Theory]
    [InlineData("movie", 500, "nope")]
    [InlineData("movie", 200, "{not json")]
    [InlineData("movie", 0, "")]
    [InlineData("exclusions", 500, "nope")]
    [InlineData("exclusions", 200, "{not json")]
    [InlineData("exclusions", 0, "")]
    public async Task AReadThatFailedIsNotShownAsAnyStateOfTheScene(string route, int status, string body)
    {
        await using var host = await ExampleLibrary.StartAsync(held: true);
        AnswerWith(host, route, status, body);

        Assert.Equal(
            new SceneDetailView(
                RefusalKind.DidNotReachWhisparr, WhisparrEntityState.StatusUnknown, null, null, null,
                ProfileReadDidNotComplete: false, Source: null, CoveFileNotInWhisparr: false),
            await ReadAsync(host));
    }

    [Theory]
    [InlineData(500, "nope")]
    [InlineData(200, "{not json")]
    [InlineData(0, "")]
    public async Task ProfilesThatWereNotReadAreSaidSoAndTheRestOfTheSceneIsShown(int status, string body)
    {
        await using var host = await ExampleLibrary.StartAsync(held: true);
        host.Whisparr.HoldsFile(host.Whisparr.SceneRow(ExampleLibrary.OwnedScene), "/data/elsewhere/scene.mp4", 10);
        AnswerWith(host, "qualityprofile", status, body);

        Assert.Equal(
            new SceneDetailView(
                RefusalKind.None, WhisparrEntityState.Monitored, "WEBDL-1080p", null, null,
                ProfileReadDidNotComplete: true, Source: null, CoveFileNotInWhisparr: false,
                QualityProfileId: 1, WhisparrUrl: PageInWhisparr),
            await ReadAsync(host));
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public async Task TheDownloadOfTheSceneIsShownWhereTheQueueAnswers(bool answers)
    {
        await using var host = await ExampleLibrary.StartAsync(held: true);
        host.Whisparr.Queue.Add(new JsonObject
        {
            ["id"] = 1,
            ["movieId"] = host.Whisparr.SceneRow(ExampleLibrary.OwnedScene)["id"]!.GetValue<int>(),
            ["status"] = "downloading",
            ["trackedDownloadStatus"] = "ok",
            ["trackedDownloadState"] = "downloading",
            ["size"] = 100,
            ["sizeleft"] = 55,
        });
        if (!answers)
        {
            AnswerWith(host, "queue/details", 0, "");
        }

        var view = await ReadAsync(host);

        Assert.Equal((RefusalKind.None, WhisparrEntityState.Monitored), (view.Refusal, view.State));
        Assert.Equal(answers ? new SceneDownload(SceneDownloadStage.Downloading, 45) : null, view.Download);
    }

    [Theory]
    [InlineData("downloadFailed", "Manually marked as failed", true)]
    [InlineData("downloadFailed", null, false)]
    [InlineData("downloadIgnored", "Manually ignored", false)]
    [InlineData("downloadFolderImported", null, false)]
    [InlineData("diskScanImported", null, false)]
    public async Task ASceneWhoseLastDownloadFailedSaysWhyUntilALaterOneSucceeds(
        string newest, string? message, bool shown)
    {
        await using var host = await ExampleLibrary.StartAsync(held: true);
        var scene = IdOfTheOwnedScene(host);
        host.Whisparr.History.Add(Ended(scene + 1, "downloadFailed", "Of another scene", day: 21));
        host.Whisparr.History.Add(Ended(scene, "grabbed", "Only started", day: 20));
        host.Whisparr.History.Add(Ended(scene, newest, message, day: 19));
        host.Whisparr.History.Add(Ended(scene, "downloadFailed", "An older one", day: 18));

        Assert.Equal(
            shown
                ? new SceneDownloadFailure(new DateTimeOffset(2026, 12, 19, 20, 0, 0, TimeSpan.Zero), message!)
                : null,
            (await ReadAsync(host)).LastDownloadFailure);
        Assert.Equal(
            $"/api/v5/history/movie?movieId={scene}",
            Assert.Single(host.Whisparr.Requests, AsksForHistory).Address.PathAndQuery);
    }

    // A query value that a build of Whisparr does not know is ignored, and the answer then has the rows of
    // every scene. A row that names no scene is no scene's.
    [Fact]
    public async Task RowsThatAreNotOfTheSceneAreNotShownAsItsOwn()
    {
        await using var host = await ExampleLibrary.StartAsync(held: true);
        var scene = IdOfTheOwnedScene(host);
        var unnamed = Ended(scene, "downloadFailed", "Of no scene", day: 20);
        unnamed.Remove("movieId");
        host.Whisparr.Answering = sent => sent.Route switch
        {
            "queue/details" => WhisparrDouble.Json(
                HttpStatusCode.OK, $$"""[{"movieId":{{scene + 1}},"status":"queued"},{"status":"queued"}]"""),
            "history/movie" => WhisparrDouble.Json(
                HttpStatusCode.OK,
                new JsonArray(
                    Ended(scene + 1, "downloadFailed", "Of another scene", day: 21),
                    unnamed,
                    Ended(scene, "downloadFailed", "Its own", day: 19)).ToJsonString()),
            _ => null,
        };

        var view = await ReadAsync(host);

        Assert.Equal((null, "Its own"), (view.Download, view.LastDownloadFailure?.Reason));
    }

    // Whisparr's own text can hold a path on its disk.
    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public async Task WhisparrsReasonIsOnlyForAnAccountThatMayReadFiles(bool mayReadFiles)
    {
        await using var host = await ExampleLibrary.StartAsync(held: true);
        host.Caller = WhisparrSyncHost.CallerHolding(
            mayReadFiles ? [Permissions.VideosRead, Permissions.FilesRead] : [Permissions.VideosRead]);
        var scene = IdOfTheOwnedScene(host);
        host.Whisparr.History.Add(Ended(scene, "downloadFailed", "Access to '/media/x' is denied.", day: 19));

        Assert.Equal(mayReadFiles, (await ReadAsync(host)).LastDownloadFailure is not null);

        host.Whisparr.Queue.Add(WhisparrDouble.Blocked(scene, "Access to '/media/x' is denied."));

        Assert.Equal(
            new SceneDownload(
                SceneDownloadStage.ImportBlocked, null, mayReadFiles ? "Access to '/media/x' is denied." : null),
            (await ReadAsync(host)).Download);
    }

    // A queue that was not read can hold a newer download of the scene.
    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public async Task AnEarlierFailureIsNotShownWhereTheSceneIsOrCanBeInTheQueue(bool queueAnswers)
    {
        await using var host = await ExampleLibrary.StartAsync(held: true);
        var scene = IdOfTheOwnedScene(host);
        host.Whisparr.History.Add(Ended(scene, "downloadFailed", "An older one", day: 19));
        host.Whisparr.Queue.Add(new JsonObject { ["id"] = 1, ["movieId"] = scene, ["status"] = "queued" });
        if (!queueAnswers)
        {
            AnswerWith(host, "queue/details", 0, "");
        }

        Assert.Null((await ReadAsync(host)).LastDownloadFailure);
        Assert.DoesNotContain(host.Whisparr.Requests, AsksForHistory);
    }

    [Theory]
    [InlineData(500, "nope", "its history of a scene (answered 500)")]
    [InlineData(200, "{not json", null)]
    [InlineData(0, "", "its history of a scene (HttpRequestException)")]
    public async Task AHistoryThatWasNotReadLeavesTheRestOfTheSceneShown(int status, string body, string? logged)
    {
        await using var host = await ExampleLibrary.StartAsync(held: true);
        AnswerWith(host, "history/movie", status, body);

        var view = await ReadAsync(host);

        Assert.Equal((WhisparrEntityState.Monitored, PageInWhisparr), (view.State, view.WhisparrUrl));
        Assert.Null(view.LastDownloadFailure);
        var lines = host.Log.Lines.Where(line => line.Message.Contains("history", StringComparison.Ordinal)).ToList();
        if (logged is null)
        {
            Assert.Empty(lines);
        }
        else
        {
            Assert.Contains(logged, Assert.Single(lines).Message, StringComparison.Ordinal);
        }
    }

    // A browser cannot open an address with no scheme, so the page stays on the address Cove uses.
    [Theory]
    [InlineData("https://whisparr.example.test/base/", "https://whisparr.example.test/base/movie/" + ExampleLibrary.OwnedScene)]
    [InlineData("whisparr.example.test", PageInWhisparr)]
    public async Task ThePageIsOnTheAddressStatedForABrowserWhereThatIsAWholeAddress(string stated, string page)
    {
        await using var host = await ExampleLibrary.StartAsync(held: true);
        await host.StoreOptionsAsync(await host.StoredOptionsAsync() with { WhisparrWebAddress = stated });

        Assert.Equal(page, (await ReadAsync(host)).WhisparrUrl);
    }

    [Fact]
    public async Task ASceneLinkedOnlyInTheOtherSourceNamesTheSourceWhisparrUses()
    {
        await using var host = await ExampleLibrary.StartAsync(held: true);
        var scene = await host.Library.SceneAsync(ExampleLibrary.OtherScene, endpoint: "theporndb.net/graphql");

        var view = await ReadAsync(host, scene);

        Assert.Equal(
            (RefusalKind.NoIdentityInThisNamespace, MetadataSource.StashDb), (view.Refusal, view.Source));
    }

    private static int IdOfTheOwnedScene(WhisparrSyncHost host)
        => host.Whisparr.SceneRow(ExampleLibrary.OwnedScene)["id"]!.GetValue<int>();

    private static bool AsksForHistory(SentRequest sent) => sent.Is(HttpMethod.Get, "history/movie");

    private static JsonObject Ended(int scene, string eventType, string? message, int day)
        => new()
        {
            ["movieId"] = scene,
            ["eventType"] = eventType,
            ["date"] = $"2026-12-{day}T20:00:00Z",
            ["data"] = message is null ? new JsonObject() : new JsonObject { ["message"] = message },
        };

    private static Task<SceneDetailView> ReadAsync(WhisparrSyncHost host, int scene = 1)
        => host.GetAsync<SceneDetailView>($"scene/{scene}");

    // A status of zero is a connection lost before any answer.
    private static void AnswerWith(WhisparrSyncHost host, string route, int status, string body)
        => host.Whisparr.Answering = sent =>
        {
            if (!sent.Is(HttpMethod.Get, route))
            {
                return null;
            }

            return status == 0
                ? WhisparrDouble.Lost()
                : WhisparrDouble.Json((HttpStatusCode)status, body);
        };
}
