using WhisparrSync.Contracts;
using WhisparrSync.Tests.TestSupport;

namespace WhisparrSync.Tests.Whisparr;

// What one read of several scenes says of each. The cards of Cove's library and the job that adds the
// whole library both use it.
public sealed class HeldSceneCardTests
{
    private const string ThePornDbScene = "5f2a8c41-93d7-4b0e-a6c2-7e19d4b05a83";

    // Whisparr answers 400 to a body that puts the identifiers under a member.
    [Fact]
    public async Task EachSceneIsAnsweredForFromOneReadOfABareArrayOfIdentifiers()
    {
        await using var host = await ExampleLibrary.StartAsync(held: true);
        await host.Library.SceneAsync(ExampleLibrary.OtherScene);
        await host.Library.SceneAsync("33333333-3333-4333-8333-333333333339");
        host.Whisparr.HoldsFile(host.Whisparr.Scenes[0], "/config/library/scenes/one.mp4", 41);
        host.Whisparr.Scenes[1]["monitored"] = false;

        var rows = await ReadAsync(host, 1, 2, 3);

        Assert.Equal(
            [
                new LibraryCardReading(WhisparrEntityState.Monitored, true),
                new LibraryCardReading(WhisparrEntityState.Unmonitored, false),
                new LibraryCardReading(WhisparrEntityState.NotAdded, false),
            ],
            rows);
        Assert.Equal(
            $"""["{ExampleLibrary.OwnedScene}","{ExampleLibrary.OtherScene}","33333333-3333-4333-8333-333333333339"]""",
            Assert.Single(host.Whisparr.Requests, AsksForScenes).Body);
    }

    // Whisparr answers an empty list, which is an answer and not a failure to answer.
    [Fact]
    public async Task AWhisparrThatHoldsNoneOfThemIsNotOneThatCouldNotBeRead()
    {
        await using var host = await ExampleLibrary.StartAsync(held: false);

        Assert.Equal([new LibraryCardReading(WhisparrEntityState.NotAdded, false)], await ReadAsync(host, 1));
    }

    // Cove and Whisparr can store one identifier in different letter case.
    [Fact]
    public async Task AnExcludedSceneIsShownAsExcludedHoweverItsIdentifierIsSpelled()
    {
        const string Lower = "5f2a8c41-93d7-4b0e-a6c2-7e19d4b05a83";
        await using var host = await ExampleLibrary.StartAsync(held: false);
        await host.Library.SceneAsync(Lower.ToUpperInvariant());
        host.Whisparr.Exclusions.Add(new() { ["id"] = 7, ["foreignId"] = Lower, ["reason"] = "manual" });

        Assert.Equal(WhisparrEntityState.Excluded, (await ReadAsync(host, 2))[0]!.State);
    }

    // A row without the member states nothing, and Cove does not state it for Whisparr.
    [Fact]
    public async Task ARowThatDoesNotSayWhetherItHasAFileIsNotReadAsHavingNone()
    {
        await using var host = await ExampleLibrary.StartAsync(held: true);
        host.Whisparr.Scenes[0].Remove("hasFile");

        Assert.Equal([new LibraryCardReading(WhisparrEntityState.Monitored)], await ReadAsync(host, 1));
    }

    // Whisparr keeps its movie and jav items under the same routes as its scenes.
    [Theory]
    [InlineData("movie")]
    [InlineData("jav")]
    public async Task AnItemThatIsNoSceneIsNeitherOnACardNorOnAPage(string itemType)
    {
        await using var host = await ExampleLibrary.StartAsync(held: true);
        await host.Library.SceneAsync(ExampleLibrary.OtherScene);
        host.Whisparr.Scenes[1]["itemType"] = itemType;

        Assert.Equal(WhisparrEntityState.NotAdded, (await ReadAsync(host, 2))[0]!.State);
        Assert.Equal(1, (await PageAsync(host)).InstanceCatalogueCount);
    }

    [Fact]
    public async Task ASceneWithNoIdentifierIsNotAskedAbout()
    {
        await using var host = await ExampleLibrary.StartAsync(held: true);
        await host.Library.SceneAsync();

        Assert.Equal([null], await ReadAsync(host, 2));

        Assert.DoesNotContain(host.Whisparr.Requests, AsksForScenes);
    }

    // Such a Whisparr puts the ThePornDB identifier in foreignId and still fills stashId with the one
    // StashDB gave. Read by stashId, a held scene would be shown as one Whisparr does not hold.
    [Fact]
    public async Task AWhisparrThatReadsThePornDbAnswersByTheForeignId()
    {
        await using var host = await WhisparrSyncHost.StartAsync();
        host.TakeScenesFromThePornDb();
        var studio = await host.Library.StudioAsync(ExampleLibrary.Studio, "theporndb.net/graphql");
        await host.Library.SceneAsync(ThePornDbScene, studio, endpoint: "theporndb.net/graphql");
        var held = host.Whisparr.Holds(host.Whisparr.Knows(ThePornDbScene, ExampleLibrary.Studio));
        held["stashId"] = ExampleLibrary.OwnedScene;

        Assert.Equal(WhisparrEntityState.Monitored, (await ReadAsync(host, 1))[0]!.State);

        await host.Library.SceneAsync(ExampleLibrary.OtherScene, studio, endpoint: "theporndb.net/graphql");
        held["foreignId"] = "5f2a8c41-93d7-4b0e-a6c2-7e19d4b05a84";
        Assert.Equal("5f2a8c41-93d7-4b0e-a6c2-7e19d4b05a84", Assert.Single((await PageAsync(host)).Cards).ProviderSceneId);
    }

    // The row has the scene's id and folder too, so the job asks for a held scene once.
    [Fact]
    public async Task AddMyScenesMovesAHeldSceneFromWhatTheRowSaysOfIt()
    {
        await using var host = await ExampleLibrary.StartAsync(held: true);

        await host.PostAsync<SyncEnqueued>("sync/run", new { alsoMonitor = false });
        await host.RunJobsAsync();

        Assert.Equal(
            WhisparrDouble.RootFolder + "/.wsync/" + ExampleLibrary.OwnedScene,
            host.Whisparr.Scenes[0]["path"]!.GetValue<string>());
        Assert.DoesNotContain(host.Whisparr.Requests, sent => sent.Is(HttpMethod.Get, "movie"));
    }

    // One studio is added and wants every scene, the other is held only for its list.
    [Fact]
    public async Task AStudioHeldOnlyForItsListIsNotShownAsMonitored()
    {
        const string Tracked = "11111111-1111-4111-8111-111111111112";
        await using var host = await ExampleLibrary.StartAsync(held: true);
        await host.Library.StudioAsync(Tracked);
        host.Whisparr.HoldsStudio(Tracked)["whisparrMonitorNewItems"] = false;

        Assert.Equal(
            [WhisparrEntityState.Monitored, WhisparrEntityState.Unmonitored],
            (await ReadAsync(host, "studio", 1, 2)).Select(reading => reading!.State));
    }

    private static Task<IReadOnlyList<LibraryCardReading?>> ReadAsync(WhisparrSyncHost host, params int[] coveIds)
        => ReadAsync(host, "video", coveIds);

    private static async Task<IReadOnlyList<LibraryCardReading?>> ReadAsync(
        WhisparrSyncHost host, string kind, params int[] coveIds)
    {
        host.Whisparr.Forget();
        var view = await host.PostAsync<LibraryStatusView>($"library/{kind}/status", new { coveIds });
        return [.. view.Rows.Select(row => row.Reading)];
    }

    private static Task<MissingPageView> PageAsync(WhisparrSyncHost host)
        => host.GetAsync<MissingPageView>("entity/studio/1/missing");

    private static bool AsksForScenes(SentRequest sent) => sent.Is(HttpMethod.Post, "movie/list");
}
