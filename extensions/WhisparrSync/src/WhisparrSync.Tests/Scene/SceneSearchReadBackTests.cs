using System.Net.Http.Json;
using WhisparrSync.Contracts;
using WhisparrSync.Tests.TestSupport;
using WhisparrSync.Whisparr;

namespace WhisparrSync.Tests.Scene;

// A success status is not the evidence. The command's identifier is taken off the answer to the
// post and read back off the instance, and only that read licenses the sentence saying the instance
// holds the search. The command bodies below carry the member set the pinned instance's command
// resource declares, read from that server's source. Which status a just-posted command reports is
// not measured, so confirmation is identifier equality alone.
public sealed class SceneSearchReadBackTests
{
    private const string SceneId = "3c0a6b21-9f7d-4c58-a3e2-71b0d4f5e8a9";

    private const int SceneOnTheInstance = 812;

    private const int CommandOnTheInstance = 9001;

    private const string Search = "search";

    private static string HeldSceneRow(bool monitored)
        => $$"""[{"id":{{SceneOnTheInstance}},"monitored":{{(monitored ? "true" : "false")}}}]""";

    private static string CommandRow(int commandId)
        => $$"""
        {"id":{{commandId}},"name":"MoviesSearch","commandName":"Movies Search","priority":"normal","status":"queued","result":"unknown","trigger":"manual","queued":"2026-01-01T00:00:00Z"}
        """;

    // A success carrying no identifier a caller could ask about afterwards.
    private const string CommandRowWithNoReadableId =
        """{"name":"MoviesSearch","status":"queued"}""";

    // An unmonitored scene is searched too: the instance runs a search posted through its API
    // whether or not it monitors the scene.
    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public async Task ThePostedCommandIsWhatIsAskedAboutAndTheSceneIsWhatIsSearchedFor(bool monitored)
    {
        await using var host = await MonitorHost.CreateAsync();
        var coveId = await SeedSceneAsync(host, HeldSceneRow(monitored));
        Confirming(host, CommandOnTheInstance);

        var result = await host.SceneActionAsync(coveId, Search);

        // The whole answer, so a member claiming a file, a release or a queue would have to be
        // added here as well as declared.
        Assert.Equal(new SceneActionResult(SceneRefusalKind.None, true), result);

        var searched = Assert.Single(host.Client.Acting);
        Assert.Equal(nameof(IWhisparrClient.SearchScenesAsync), searched.Verb);
        Assert.Equal([SceneOnTheInstance], searched.EntityIds);

        var asked = Assert.Single(
            host.Client.IdAndBodyCalls,
            call => call.Verb == nameof(IWhisparrClient.ReadCommandAsync));
        Assert.Equal(CommandOnTheInstance, asked.Id);
    }

    // The instance answers a whole command resource under a success, so a status assertion cannot
    // tell this case from the confirmed one.
    [Fact]
    public async Task AReadBackNamingAnotherCommandIsNeitherConfirmedNorARefusal()
    {
        await using var host = await MonitorHost.CreateAsync();
        var coveId = await SeedSceneAsync(host, HeldSceneRow(monitored: true));
        host.Client
            .Answering(
                nameof(IWhisparrClient.SearchScenesAsync),
                RecordingWhisparrClient.Json(201, CommandRow(CommandOnTheInstance)))
            .Answering(
                nameof(IWhisparrClient.ReadCommandAsync),
                RecordingWhisparrClient.Json(200, CommandRow(CommandOnTheInstance + 1)));

        var result = await host.SceneActionAsync(coveId, Search);

        Assert.Equal(new SceneActionResult(SceneRefusalKind.None, SearchIsWithWhisparr: false), result);
    }

    [Fact]
    public async Task APostNamingNoReadableCommandIdIsRefusedAndNothingIsAskedAbout()
    {
        await using var host = await MonitorHost.CreateAsync();
        var coveId = await SeedSceneAsync(host, HeldSceneRow(monitored: true));
        host.Client.Answering(
            nameof(IWhisparrClient.SearchScenesAsync),
            RecordingWhisparrClient.Json(201, CommandRowWithNoReadableId));

        var result = await host.SceneActionAsync(coveId, Search);

        Assert.Equal(SceneRefusalKind.InstanceRefused, result.Refusal);
        Assert.False(result.SearchIsWithWhisparr);
        Assert.DoesNotContain(nameof(IWhisparrClient.ReadCommandAsync), host.Client.Verbs);
    }

    // The status arrived and only the body is past the read limit, so a success status still says
    // that the instance took the command.
    [Theory]
    [InlineData(201, SceneRefusalKind.None)]
    [InlineData(400, SceneRefusalKind.InstanceRefused)]
    public async Task APostAnsweredTooLargeToReadIsRefusedOnlyWhereItsStatusSaysSo(
        int status, SceneRefusalKind expected)
    {
        await using var host = await MonitorHost.CreateAsync();
        var coveId = await SeedSceneAsync(host, HeldSceneRow(monitored: true));
        host.Client.Answering(
            nameof(IWhisparrClient.SearchScenesAsync),
            RecordingWhisparrClient.TooLargeToRead() with { StatusCode = status });

        var result = await host.SceneActionAsync(coveId, Search);

        Assert.Equal(new SceneActionResult(expected, SearchIsWithWhisparr: false), result);
        Assert.DoesNotContain(nameof(IWhisparrClient.ReadCommandAsync), host.Client.Verbs);
    }

    [Fact]
    public async Task AReadBackThatNeverArrivesIsNeitherConfirmedNorARefusal()
    {
        await using var host = await MonitorHost.CreateAsync();
        var coveId = await SeedSceneAsync(host, HeldSceneRow(monitored: true));
        host.Client.Answering(
            nameof(IWhisparrClient.SearchScenesAsync),
            RecordingWhisparrClient.Json(201, CommandRow(CommandOnTheInstance)));
        host.Client.Unreachable.Add(nameof(IWhisparrClient.ReadCommandAsync));

        var result = await host.SceneActionAsync(coveId, Search);

        Assert.Equal(new SceneActionResult(SceneRefusalKind.None, SearchIsWithWhisparr: false), result);
    }

    // The calls are counted rather than read off the result, because a loop that settles after one
    // iteration produces the same result as a single read.
    [Fact]
    public async Task OneCommandReadPerSearchAndNoSecond()
    {
        await using var host = await MonitorHost.CreateAsync();
        var coveId = await SeedSceneAsync(host, HeldSceneRow(monitored: true));
        Confirming(host, CommandOnTheInstance);

        await host.SceneActionAsync(coveId, Search);

        Assert.Equal(
            [
                nameof(IWhisparrClient.ReadMetadataSourceAsync),
                nameof(IWhisparrClient.ReadSceneByRemoteIdAsync),
                nameof(IWhisparrClient.FindSceneExclusionAsync),
                nameof(IWhisparrClient.SearchScenesAsync),
                nameof(IWhisparrClient.ReadCommandAsync),
            ],
            host.Client.Verbs);
    }

    // The Missing tab's cases sit here rather than beside the card's, so the two surfaces' evidence
    // for one verb is stated in one place and a divergence is visible.
    [Fact]
    public async Task TheMissingTabsSearchConfirmsFromTheSameReadBack()
    {
        await using var host = await MonitorHost.CreateAsync();
        var studioId = await host.SeedIdentifiedStudioAsync();
        SceneAnswering(host, HeldSceneRow(monitored: true));
        Confirming(host, CommandOnTheInstance);

        var result = await MissingSearchAsync(host, studioId);

        Assert.Equal(MissingSceneActionRefusal.None, result.Refusal);
        var asked = Assert.Single(
            host.Client.IdAndBodyCalls,
            call => call.Verb == nameof(IWhisparrClient.ReadCommandAsync));
        Assert.Equal(CommandOnTheInstance, asked.Id);
    }

    [Fact]
    public async Task TheMissingTabsSearchIsRefusedWhenThePostNamesNoReadableCommandId()
    {
        await using var host = await MonitorHost.CreateAsync();
        var studioId = await host.SeedIdentifiedStudioAsync();
        SceneAnswering(host, HeldSceneRow(monitored: true));
        host.Client.Answering(
            nameof(IWhisparrClient.SearchScenesAsync),
            RecordingWhisparrClient.Json(201, CommandRowWithNoReadableId));

        var result = await MissingSearchAsync(host, studioId);

        Assert.Equal(MissingSceneActionRefusal.InstanceRefused, result.Refusal);
        Assert.DoesNotContain(nameof(IWhisparrClient.ReadCommandAsync), host.Client.Verbs);
    }

    [Fact]
    public async Task TheMissingTabsSearchIsNotConfirmedWhenTheReadBackNeverArrives()
    {
        await using var host = await MonitorHost.CreateAsync();
        var studioId = await host.SeedIdentifiedStudioAsync();
        SceneAnswering(host, HeldSceneRow(monitored: true));
        host.Client.Answering(
            nameof(IWhisparrClient.SearchScenesAsync),
            RecordingWhisparrClient.Json(201, CommandRow(CommandOnTheInstance)));
        host.Client.Unreachable.Add(nameof(IWhisparrClient.ReadCommandAsync));

        var result = await MissingSearchAsync(host, studioId);

        Assert.Equal(
            new MissingSceneActionResult(
                MissingSceneState.Monitored, MissingSceneActionRefusal.SearchNotConfirmed),
            result);
    }

    // Asserted per route rather than once. The two answer in different vocabularies, and a
    // read-back added to one and not the other is the inconsistency this pairing catches.
    [Fact]
    public async Task NeitherSurfaceReportsASearchWhisparrDoesNotHoldAsASuccess()
    {
        await using var host = await MonitorHost.CreateAsync();
        var studioId = await host.SeedIdentifiedStudioAsync();
        var coveId = await host.SeedStudioSceneAsync(
            studioId, MonitorHost.StoredEndpoint, SceneId);
        SceneAnswering(host, HeldSceneRow(monitored: true));
        host.Client
            .Answering(
                nameof(IWhisparrClient.SearchScenesAsync),
                RecordingWhisparrClient.Json(201, CommandRow(CommandOnTheInstance)))
            .Answering(
                nameof(IWhisparrClient.ReadCommandAsync),
                RecordingWhisparrClient.Json(404, ""));

        var onTheSceneTab = await host.SceneActionAsync(coveId, Search);
        var onTheMissingTab = await MissingSearchAsync(host, studioId);

        Assert.False(onTheSceneTab.SearchIsWithWhisparr);
        Assert.Equal(MissingSceneActionRefusal.SearchNotConfirmed, onTheMissingTab.Refusal);
    }

    // A post and a read-back that both name the same command.
    private static void Confirming(MonitorHost host, int commandId)
        => host.Client
            .Answering(
                nameof(IWhisparrClient.SearchScenesAsync),
                RecordingWhisparrClient.Json(201, CommandRow(commandId)))
            .Answering(
                nameof(IWhisparrClient.ReadCommandAsync),
                RecordingWhisparrClient.Json(200, CommandRow(commandId)));

    private static void SceneAnswering(MonitorHost host, string row)
        => host.Client.Answering(
            nameof(IWhisparrClient.ReadSceneByRemoteIdAsync),
            RecordingWhisparrClient.Json(200, row));

    private static async Task<int> SeedSceneAsync(MonitorHost host, string row)
    {
        SceneAnswering(host, row);
        return await host.SeedSceneUnderIdentifiedStudioAsync(MonitorHost.StoredEndpoint, SceneId);
    }

    private static async Task<MissingSceneActionResult> MissingSearchAsync(
        MonitorHost host, int studioId)
    {
        var answered = await host.PostRawAsync(
            "studio", studioId, $"missing/{SceneId}/search", "{}");
        answered.EnsureSuccessStatusCode();
        return (await answered.Content.ReadFromJsonAsync<MissingSceneActionResult>(
            TestContext.Current.CancellationToken))!;
    }
}
