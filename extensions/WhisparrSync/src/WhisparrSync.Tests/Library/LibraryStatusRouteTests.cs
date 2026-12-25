using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using Cove.Core.Auth;
using WhisparrSync.Contracts;
using WhisparrSync.Identity;
using WhisparrSync.Providers;
using WhisparrSync.Tests.TestSupport;
using WhisparrSync.Whisparr;

namespace WhisparrSync.Tests.Library;

// Driven through the shipped registration rather than by calling the handler. A handler called
// directly agrees with a route mounted at the wrong pattern, bound to a body the browser cannot
// send, or reachable by a caller the declaration excludes.
public sealed class LibraryStatusRouteTests
{
    // An identifier a scene is stored under in the StashDB namespace.
    private const string FirstScene = "023bacff-8d1d-4f27-bac5-bdaf833f5616";

    private static CancellationToken TestCt => TestContext.Current.CancellationToken;

    private static string Asking(params int[] coveIds) => JsonSerializer.Serialize(new { coveIds });

    private static async Task<LibraryStatusView> ReadAsync(HttpResponseMessage answered)
    {
        answered.EnsureSuccessStatusCode();
        return (await answered.Content.ReadFromJsonAsync<LibraryStatusView>(TestCt))!;
    }

    // An identifier below one names no Cove entity, and an empty body asks nothing.
    [Fact]
    public async Task ABodyThisRouteCannotExpressIsRefused()
    {
        await using var host = await MonitorHost.CreateAsync();

        string[] refused = [Asking(), Asking(0), Asking(-1)];

        foreach (var body in refused)
        {
            var answered = await host.PostLibraryStatusAsync("studio", body);
            Assert.Equal(HttpStatusCode.BadRequest, answered.StatusCode);
        }

        Assert.Empty(host.Client.Acting);
    }

    // Both halves are asserted, because a remainder reported on its own also holds for a route
    // that answers no page whole.
    [Fact]
    public async Task ABodyOverOnePageIsAnsweredAsFarAsThePageReaches()
    {
        await using var host = await MonitorHost.CreateAsync();

        var whole = await ReadAsync(await host.PostLibraryStatusAsync(
            "studio", Asking([.. Enumerable.Range(1, 40)])));
        var overIt = await ReadAsync(await host.PostLibraryStatusAsync(
            "studio", Asking([.. Enumerable.Range(1, 41)])));

        Assert.False(whole.MoreNotAnswered);
        Assert.Equal(40, whole.Rows.Count);

        Assert.True(overIt.MoreNotAnswered);
        Assert.Equal([.. Enumerable.Range(1, 40)], overIt.Rows.Select(row => row.CoveId));
    }

    [Theory]
    [InlineData("studio", LibraryCardKind.Studio)]
    [InlineData("performer", LibraryCardKind.Performer)]
    [InlineData("video", LibraryCardKind.Video)]
    public async Task TheAnswerNamesTheKindTheRouteSegmentAsked(string segment, LibraryCardKind kind)
    {
        await using var host = await MonitorHost.CreateAsync();

        var answered = await ReadAsync(await host.PostLibraryStatusAsync(segment, Asking(1)));

        Assert.Equal(kind, answered.Kind);
    }

    [Theory]
    [InlineData("tag")]
    [InlineData("7")]
    [InlineData("studios")]
    public async Task AKindThisRouteDoesNotAnswerForIsARefusedRequest(string kind)
    {
        await using var host = await MonitorHost.CreateAsync();

        var answered = await host.PostLibraryStatusAsync(kind, Asking(1));

        Assert.Equal(HttpStatusCode.BadRequest, answered.StatusCode);
    }

    // The row count is the caller's own. A route answering one row per entity the instance holds
    // would grow with the library whatever the caller asked about.
    [Fact]
    public async Task TheAnswerCarriesOneRowPerRequestedIdInTheOrderRequested()
    {
        await using var host = await MonitorHost.CreateAsync();
        var first = await host.SeedIdentifiedStudioAsync();
        var second = await host.SeedStudioAsync(MonitorHost.StoredEndpoint, null);

        var view = await ReadAsync(await host.PostLibraryStatusAsync("studio", Asking(second, first)));

        Assert.Equal([second, first], view.Rows.Select(row => row.CoveId));
    }

    [Fact]
    public async Task AStudioWithNoUsableLinkCarriesNoReading()
    {
        await using var host = await MonitorHost.CreateAsync();
        var unlinked = await host.SeedStudioAsync(MonitorHost.StoredEndpoint, null);

        var view = await ReadAsync(await host.PostLibraryStatusAsync("studio", Asking(unlinked)));

        Assert.Null(Assert.Single(view.Rows).Reading);
        Assert.Equal(MetadataSource.StashDb, view.Source);
    }

    // The exclusion read is asked once for the whole set and the status read once per identified
    // scene, so an unidentified card costs nothing and carries no reading.
    [Fact]
    public async Task TheVideoKindAnswersOneRowPerRequestedIdAndSpeaksOnlyForTheIdentifiedOnes()
    {
        await using var host = await MonitorHost.CreateAsync();
        host.Client.HeldSceneCards[FirstScene] = new WhisparrHeldCard(true, null);
        var studioId = await host.SeedStudioAsync(null, null);
        var identified = await host.SeedStudioSceneAsync(
            studioId, MonitorHost.StoredEndpoint, FirstScene);
        var unidentified = await host.SeedStudioSceneAsync(studioId, null, null);

        var view = await ReadAsync(
            await host.PostLibraryStatusAsync("video", Asking(unidentified, identified)));

        Assert.Equal([unidentified, identified], view.Rows.Select(row => row.CoveId));
        Assert.Null(view.Rows[0].Reading);
        Assert.Equal(new LibraryCardReading(WhisparrEntityState.Monitored), view.Rows[1].Reading);
        Assert.Equal([FirstScene], Assert.Single(host.Client.ExclusionReads));

        // The page costs one batch read naming only the identified scene, and no scene is read on
        // its own.
        Assert.Equal([FirstScene], Assert.Single(host.Client.SceneBatchReads));
        Assert.Empty(host.Client.SceneStatuses);
    }

    // The instance answers a not-found for the same scene, so this pins the order the two reads
    // are folded in.
    [Fact]
    public async Task AnExcludedSceneIsNotReportedAsAnAbsence()
    {
        await using var host = await MonitorHost.CreateAsync();
        host.Client.Excluded[FirstScene] = 1;
        host.Client.Answering(
            nameof(IWhisparrClient.ReadSceneByRemoteIdAsync), RecordingWhisparrClient.Json(404, ""));
        var videoId = await host.SeedStudioSceneAsync(
            await host.SeedStudioAsync(null, null), MonitorHost.StoredEndpoint, FirstScene);

        var view = await ReadAsync(await host.PostLibraryStatusAsync("video", Asking(videoId)));

        Assert.Equal(
            new LibraryCardReading(WhisparrEntityState.Excluded, false), Assert.Single(view.Rows).Reading);
    }

    [Fact]
    public async Task NothingConnectedIsStatedOnceForThePage()
    {
        await using var host = await MonitorHost.CreateAsync(apiKey: null);
        await host.SeedIdentifiedStudioAsync();

        var view = await ReadAsync(await host.PostLibraryStatusAsync("studio", Asking(1)));

        Assert.Empty(view.Rows);
        Assert.Equal(LibraryStatusRefusalKind.NoInstanceConnected, view.Refusal);
    }

    // An answer that is not a list of entities establishes nothing. Read as an absence it would draw
    // a badge saying the instance holds no such entity, on a body that named none.
    [Fact]
    public async Task AnAnswerThatIsNotAListOfEntitiesEstablishesNeitherMember()
    {
        await using var host = await MonitorHost.CreateAsync(
            bytes: BodyRecordingHandler.Answering(
                HttpStatusCode.OK, """{"message":"not a list"}"""));
        var studioId = await host.SeedIdentifiedStudioAsync();

        var view = await ReadAsync(await host.PostLibraryStatusAsync("studio", Asking(studioId)));

        Assert.Equal(new LibraryCardReading(WhisparrEntityState.StatusUnknown), Assert.Single(view.Rows).Reading);
        Assert.Equal(LibraryStatusRefusalKind.InstanceRefused, view.Refusal);
    }

    // The instance answers its headers and then stops sending, so the read is contained rather
    // than answered. Without this case a rule that never stated a reason would also pass.
    [Theory]
    [InlineData("studio")]
    [InlineData("video")]
    public async Task AReadThatNeverCameBackIsStatedAsTheUnreachableReason(string kind)
    {
        await using var host = await MonitorHost.CreateAsync(
            bytes: BodyRecordingHandler.AnsweringWithABodyThatStopsPartWay());
        var coveId = await SeedCardAsync(host, kind);

        var view = await ReadAsync(await host.PostLibraryStatusAsync(kind, Asking(coveId)));

        Assert.Equal(new LibraryCardReading(WhisparrEntityState.StatusUnknown), Assert.Single(view.Rows).Reading);
        Assert.Equal(LibraryStatusRefusalKind.InstanceUnreachable, view.Refusal);
    }

    // Each reason sends the reader to a different place: the key, Whisparr's own log, or Whisparr
    // itself. A failed answer reads as none, because the same read can succeed later.
    [Theory]
    [InlineData("studio", HttpStatusCode.Unauthorized, "keyRejected")]
    [InlineData("video", HttpStatusCode.Forbidden, "keyRejected")]
    [InlineData("studio", HttpStatusCode.BadRequest, "instanceRefused")]
    [InlineData("video", HttpStatusCode.BadRequest, "instanceRefused")]
    [InlineData("studio", HttpStatusCode.InternalServerError, "instanceUnreachable")]
    [InlineData("video", HttpStatusCode.InternalServerError, "instanceUnreachable")]
    public async Task AReadWhisparrTurnedDownIsStatedByWhatItAnswered(
        string kind, HttpStatusCode status, string expected)
    {
        await using var host = await MonitorHost.CreateAsync(
            bytes: BodyRecordingHandler.Answering(status, string.Empty));

        Assert.Equal(expected, await RefusalOnTheWireAsync(host, kind));
    }

    [Theory]
    [InlineData(401, "keyRejected")]
    [InlineData(400, "instanceRefused")]
    [InlineData(500, "instanceUnreachable")]
    public async Task ASourceReadWhisparrTurnedDownIsStatedByWhatItAnswered(
        int status, string expected)
    {
        await using var host = await MonitorHost.CreateAsync();
        host.Client.Answering(
            nameof(IWhisparrClient.ReadMetadataSourceAsync), RecordingWhisparrClient.Json(status, ""));

        Assert.Equal(expected, await RefusalOnTheWireAsync(host, "studio"));
    }

    // One of a video page's two reads is enough to leave every card unestablished, and an answer to
    // either one shows that Whisparr is running.
    [Theory]
    [InlineData(HttpStatusCode.Unauthorized, false, "keyRejected")]
    [InlineData(HttpStatusCode.Unauthorized, true, "keyRejected")]
    [InlineData(HttpStatusCode.OK, false, "instanceRefused")]
    public async Task AnExclusionListWhisparrAnsweredWithoutGivingIsStatedAsTheRefusal(
        HttpStatusCode exclusions, bool sceneReadStops, string expected)
    {
        await using var host = await MonitorHost.CreateAsync(
            bytes: BodyRecordingHandler.AnsweringEachAndStoppingPartWayOn(
                (_, path) => IsExclusions(path)
                    ? (exclusions, "<!doctype html><html></html>")
                    : (HttpStatusCode.OK, "[]"),
                (_, path) => sceneReadStops && !IsExclusions(path)));

        Assert.Equal(expected, await RefusalOnTheWireAsync(host, "video"));
    }

    [Fact]
    public async Task ARefusedSceneReadIsStatedOverAnExclusionListThatNeverArrived()
    {
        await using var host = await MonitorHost.CreateAsync(
            bytes: BodyRecordingHandler.AnsweringEachAndStoppingPartWayOn(
                (_, path) => (
                    IsExclusions(path) ? HttpStatusCode.OK : HttpStatusCode.Unauthorized,
                    string.Empty),
                (_, path) => IsExclusions(path)));

        Assert.Equal("keyRejected", await RefusalOnTheWireAsync(host, "video"));
    }

    private static bool IsExclusions(string path)
        => path.EndsWith("/exclusions", StringComparison.Ordinal);

    private static async Task<int> SeedCardAsync(MonitorHost host, string kind)
    {
        var studioId = await host.SeedIdentifiedStudioAsync();
        return kind == "video"
            ? await host.SeedStudioSceneAsync(studioId, MonitorHost.StoredEndpoint, FirstScene)
            : studioId;
    }

    private static async Task<string?> RefusalOnTheWireAsync(MonitorHost host, string kind)
    {
        var answered = await host.PostLibraryStatusAsync(
            kind, Asking(await SeedCardAsync(host, kind)));

        answered.EnsureSuccessStatusCode();
        using var body = JsonDocument.Parse(await answered.Content.ReadAsStringAsync(TestCt));
        return body.RootElement.GetProperty("refusal").GetString();
    }

    // The route sits at the read tier, the tier a library viewer already holds.
    [Fact]
    public async Task AReadingCallerIsServedAndACallerHoldingNothingIsRefused()
    {
        await using (var reading = await MonitorHost.CreateAsync(
            FakePrincipalAccessor.WithPermissions(Permissions.VideosRead)))
        {
            var studioId = await reading.SeedIdentifiedStudioAsync();
            var answered = await reading.PostLibraryStatusAsync("studio", Asking(studioId));
            Assert.Equal(HttpStatusCode.OK, answered.StatusCode);
        }

        await using var nothing = await MonitorHost.CreateAsync(
            FakePrincipalAccessor.WithPermissions());
        var refused = await nothing.PostLibraryStatusAsync("studio", Asking(1));

        Assert.Equal(HttpStatusCode.Forbidden, refused.StatusCode);
    }

    // The provider throws on every member, so a reach fails here rather than answering unnoticed.
    // Each card is named by the library's own stored row, so there is no lookup to make.
    [Fact]
    public async Task ReadingAStatusReachesNoMetadataProvider()
    {
        await using var host = await MonitorHost.CreateAsync(catalogue: new ThrowingCatalogue());
        var studioId = await host.SeedIdentifiedStudioAsync();

        var view = await ReadAsync(await host.PostLibraryStatusAsync("studio", Asking(studioId)));

        Assert.Single(view.Rows);
        Assert.Equal(LibraryStatusRefusalKind.None, view.Refusal);
    }

    private sealed class ThrowingCatalogue : IProviderCatalogue
    {
        public string? SceneAddress(string providerSceneId) => throw Reached();

        public string ProviderName => throw Reached();

        public Task<int?> ReadCatalogueSizeAsync(
            ProviderCatalogueRequest request, CancellationToken ct) => throw Reached();

        public Task<ProviderIdentityLookup> LookUpByNameAsync(
            WhisparrEntityKind kind, string name, IReadOnlyList<string> aliases, CancellationToken ct)
            => throw Reached();

        private static InvalidOperationException Reached()
            => new("A library card status read reached a metadata provider.");
    }
}
