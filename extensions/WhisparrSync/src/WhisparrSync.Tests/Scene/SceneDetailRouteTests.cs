using System.Net;
using System.Text.Json.Nodes;
using WhisparrSync.Contracts;
using WhisparrSync.Identity;
using WhisparrSync.Tests.TestSupport;

namespace WhisparrSync.Tests.Scene;

// What the scene's own tab reads.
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
        host.Whisparr.HoldsFile(OwnedIn(host), "/data/elsewhere/scene.mp4", 10);
        var profile = host.Whisparr.QualityProfiles[0]!;
        profile["items"] = new JsonArray(JsonNode.Parse(quality));
        profile["cutoff"] = cutoff;
        profile["upgradeAllowed"] = upgradeAllowed;

        Assert.Equal(
            new SceneDetailView(
                SceneRefusalKind.None, WhisparrEntityState.Monitored, "WEBDL-1080p", "Any", cutoffName,
                ProfileReadDidNotComplete: false, Source: null, CoveFileNotInWhisparr: false,
                WhisparrUrl: PageInWhisparr),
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
            host.Whisparr.HoldsFile(OwnedIn(host), "/data/elsewhere/scene.mp4", 10);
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
                SceneRefusalKind.None, WhisparrEntityState.NotAdded, null, null, null,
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
                SceneRefusalKind.DidNotReachWhisparr, WhisparrEntityState.StatusUnknown, null, null, null,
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
        host.Whisparr.HoldsFile(OwnedIn(host), "/data/elsewhere/scene.mp4", 10);
        AnswerWith(host, "qualityprofile", status, body);

        Assert.Equal(
            new SceneDetailView(
                SceneRefusalKind.None, WhisparrEntityState.Monitored, "WEBDL-1080p", null, null,
                ProfileReadDidNotComplete: true, Source: null, CoveFileNotInWhisparr: false,
                WhisparrUrl: PageInWhisparr),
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
            ["movieId"] = OwnedIn(host)["id"]!.GetValue<int>(),
            ["status"] = "downloading",
            ["trackedDownloadStatus"] = "ok",
            ["trackedDownloadState"] = "downloading",
            ["size"] = 100,
            ["sizeleft"] = 55,
        });
        if (!answers)
        {
            AnswerWith(host, "queue", 0, "");
        }

        var view = await ReadAsync(host);

        Assert.Equal((SceneRefusalKind.None, WhisparrEntityState.Monitored), (view.Refusal, view.State));
        Assert.Equal(answers ? new SceneDownload(SceneDownloadStage.Downloading, 45) : null, view.Download);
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

    // The reader is told which source the link is missing from.
    [Fact]
    public async Task ASceneLinkedOnlyInTheOtherSourceNamesTheSourceWhisparrUses()
    {
        await using var host = await ExampleLibrary.StartAsync(held: true);
        var scene = await host.Library.SceneAsync(ExampleLibrary.OtherScene, endpoint: "theporndb.net/graphql");

        var view = await ReadAsync(host, scene);

        Assert.Equal(
            (SceneRefusalKind.NoIdentityInThisNamespace, MetadataSource.StashDb), (view.Refusal, view.Source));
    }

    private static Task<SceneDetailView> ReadAsync(WhisparrSyncHost host, int scene = 1)
        => host.GetAsync<SceneDetailView>($"scene/{scene}");

    private static JsonObject OwnedIn(WhisparrSyncHost host)
        => host.Whisparr.Scenes.Single(row => row["foreignId"]!.GetValue<string>() == ExampleLibrary.OwnedScene);

    // A status of zero is a connection lost before any answer.
    private static void AnswerWith(WhisparrSyncHost host, string route, int status, string body)
        => host.Whisparr.Answering = sent =>
        {
            if (!sent.Is(HttpMethod.Get, route))
            {
                return null;
            }

            return status == 0
                ? throw new HttpRequestException("The connection was lost.")
                : WhisparrDouble.Json((HttpStatusCode)status, body);
        };
}
