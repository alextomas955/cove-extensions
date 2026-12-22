using Cove.Core.Interfaces;
using WhisparrSync.Options;
using WhisparrSync.Tests.TestSupport;
using WhisparrSync.Whisparr;

namespace WhisparrSync.Tests.Monitoring;

// Driven through the reflect-owned route and its enqueued run. The studio's catalogue holds one
// scene the library owns and one it does not. Performers a, b and c are hidden on the instance,
// and d, credited on the owned scene, is already listed.
public sealed class PerformerListingTests
{
    private const string OwnedScene = "0c1f7a52-3b8e-4d6a-9e21-5f4b8c7d2a10";

    private const string UnownedScene = "7e9d2b14-6a3c-4f85-b0e7-2d1c9a8f6b35";

    private static CancellationToken TestCt => TestContext.Current.CancellationToken;

    [Theory]
    [InlineData(PerformersInWhisparr.InScenesYouOwn, new[] { 11, 12 }, "0 imported by Whisparr, 2 performers listed in Whisparr.")]
    [InlineData(PerformersInWhisparr.InEveryScene, new[] { 11, 12, 13 }, "0 imported by Whisparr, 3 performers listed in Whisparr.")]
    [InlineData(PerformersInWhisparr.HiddenByWhisparr, new int[0], "0 imported by Whisparr.")]
    public async Task EachChoiceListsAndRefreshesOnlyTheHiddenPerformersItCovers(
        PerformersInWhisparr choice, int[] listed, string summary)
    {
        var (host, studioId) = await CataloguedHost(choice);

        await using var owned = host;
        var progress = await RunAsync(host, studioId);

        Assert.Equal(listed.Length == 0 ? [] : [listed], SentIds(host, nameof(IWhisparrClient.ListPerformersAsync)));
        Assert.Equal(listed.Length == 0 ? [] : [listed], SentIds(host, nameof(IWhisparrClient.RefreshPerformersAsync)));
        Assert.Equal(summary, progress.Summaries[^1]);
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task ACatalogueThatCannotBeReadListsNothingAndTheRunStillReportsIt(bool unreachable)
    {
        var (host, studioId) = await CataloguedHost(PerformersInWhisparr.InEveryScene);
        if (unreachable)
        {
            host.Client.Unreachable.Add(nameof(IWhisparrClient.ReadEntityCatalogueAsync));
        }
        else
        {
            host.Client.EntityCatalogues.Remove(MonitorHost.StudioRemoteIdValue);
        }

        await using var owned = host;
        var progress = await RunAsync(host, studioId);

        Assert.Contains(nameof(IWhisparrClient.ReadEntityCatalogueAsync), host.Client.Verbs);
        Assert.DoesNotContain(nameof(IWhisparrClient.ReadHeldEntitiesAsync), host.Client.Verbs);
        Assert.DoesNotContain(nameof(IWhisparrClient.ListPerformersAsync), host.Client.Verbs);
        Assert.Equal(
            "Cove could not list every performer in Whisparr. The next Link my files run tries again.",
            progress.Summaries[^1]);
    }

    // Chunked in catalogue order, so the first chunk holds a and the already listed d.
    [Fact]
    public async Task PerformersAreReadListedAndRefreshedOneChunkAtATime()
    {
        var (host, studioId) = await CataloguedHost(PerformersInWhisparr.InEveryScene);
        host.Extension.PerformerListChunk = 2;

        await using var owned = host;
        var progress = await RunAsync(host, studioId);

        Assert.Equal([[11], [12, 13]], SentIds(host, nameof(IWhisparrClient.ListPerformersAsync)));
        Assert.Equal([[11], [12, 13]], SentIds(host, nameof(IWhisparrClient.RefreshPerformersAsync)));
        Assert.Equal("0 imported by Whisparr, 3 performers listed in Whisparr.", progress.Summaries[^1]);
    }

    // Whisparr recounts every written performer's scenes before it answers, so one write naming all
    // that one list read answered outlives its time limit on a studio of hundreds.
    [Fact]
    public async Task OneListReadIsWrittenAndRefreshedInSmallerWrites()
    {
        var (host, studioId) = await CataloguedHost(PerformersInWhisparr.InEveryScene);
        host.Extension.PerformerWriteChunk = 2;

        await using var owned = host;
        var progress = await RunAsync(host, studioId);

        Assert.Single(host.Client.Verbs, nameof(IWhisparrClient.ReadHeldEntitiesAsync));
        Assert.Equal([[11, 12], [13]], SentIds(host, nameof(IWhisparrClient.ListPerformersAsync)));
        Assert.Equal([[11, 12], [13]], SentIds(host, nameof(IWhisparrClient.RefreshPerformersAsync)));
        Assert.Equal("0 imported by Whisparr, 3 performers listed in Whisparr.", progress.Summaries[^1]);
    }

    private static async Task<(MonitorHost Host, int StudioId)> CataloguedHost(PerformersInWhisparr choice)
    {
        var host = await MonitorHost.CreateAsync(
            libraryConfig: new CoveConfiguration { CovePaths = [new CovePath { Path = "/config/library" }] });
        host.Client
            .AnsweringThatScenesAreHeldElsewhere()
            .Answering(nameof(IWhisparrClient.ListPerformersAsync), RecordingWhisparrClient.Json(202, "[]"))
            .Answering(nameof(IWhisparrClient.RefreshPerformersAsync), RecordingWhisparrClient.Json(201, "{}"));
        await host.Options.SaveAsync(
            await host.Options.LoadAsync(TestCt) with { PerformersInWhisparr = choice }, TestCt);

        var studioId = await host.SeedIdentifiedStudioAsync();
        await host.SeedStudioSceneAsync(studioId, MonitorHost.StoredEndpoint, OwnedScene);
        host.Client.Listing(
            MonitorHost.StudioRemoteIdValue,
            [Scene(OwnedScene, "performer-a", "performer-d", "performer-b"), Scene(UnownedScene, "performer-b", "performer-c")]);
        host.Client.HeldEntityCards["performer-a"] = new WhisparrHeldCard(false, null, 11, Hidden: true);
        host.Client.HeldEntityCards["performer-b"] = new WhisparrHeldCard(false, null, 12, Hidden: true);
        host.Client.HeldEntityCards["performer-c"] = new WhisparrHeldCard(false, null, 13, Hidden: true);
        host.Client.HeldEntityCards["performer-d"] = new WhisparrHeldCard(false, null, 14, Hidden: false);
        return (host, studioId);
    }

    private static async Task<RecordingJobProgress> RunAsync(MonitorHost host, int studioId)
    {
        Assert.NotNull((await host.ReflectOwnedViewAsync("studio", studioId)).JobId);
        var progress = new RecordingJobProgress();
        await host.Jobs.RunLastAsync(progress, TestCt);
        return progress;
    }

    private static WhisparrCatalogueScene Scene(string id, params string[] performers)
        => RecordingWhisparrClient.CatalogueScene(id) with
        {
            Performers = [.. performers.Select(performer => new WhisparrCataloguePerformer(performer, performer, null))],
        };

    private static List<int[]> SentIds(MonitorHost host, string verb)
        => [.. host.Client.Acting.Where(call => call.Verb == verb).Select(call => call.EntityIds!.Order().ToArray())];
}
