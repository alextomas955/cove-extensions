using WhisparrSync.Contracts;
using WhisparrSync.Tests.TestSupport;

namespace WhisparrSync.Tests.Invariants;

// The invariant each case carries as a trait, so a run can be filtered to one of them.
internal static class SafetyInvariant
{
    public const string Trait = "Invariant";

    public const string NothingMovedOrDeleted = "nothing moved or deleted in a Whisparr root";

    public const string NoAutoRetriedGrab = "a grab verb is never auto-retried";

    public const string OnlyAnExplicitSearchGrabs = "only an explicit search grabs";

    public const string NothingGrowsWithTheLibrary = "nothing stored or returned grows with the library";
}

// What holds for this product whatever it is asked to do. Which of its requests search is in
// SearchRuleTests.
public sealed class SafetyInvariantTests
{
    // Whisparr goes on reading each file where it put it. A file is taken in from its own folder and from
    // the one Cove keeps for links, and by both channels. The others are turned down.
    [Fact]
    [Trait(SafetyInvariant.Trait, SafetyInvariant.NothingMovedOrDeleted)]
    public async Task AnImportWritesNothingToWhisparrAndLeavesEachOfItsFilesWhereItIs()
    {
        const string Root = WhisparrDouble.RootFolder;
        var now = new DateTimeOffset(2026, 12, 12, 9, 30, 0, TimeSpan.Zero);
        await using var host = await WhisparrSyncHost.StartSetUpAsync(new MovableClock(now));
        var library = host.LibraryFolder;
        var another = host.AddLibraryFolder("/another");
        await using var worker = await RunningWorker.StartWithAPassAsync(host);
        string[] taken = ["/studio/scene.mp4", "/.wsync/a/scene.mp4", "/history/scene.mp4", "/twice/scene.mp4"];
        var deliveries = taken
            .Select((below, at) => host.Whisparr.Downloads("scene-" + at, Root + below, host.Clock.GetUtcNow()))
            .ToList();
        Directory.CreateDirectory(another + "/twice");
        File.Copy(library + "/twice/scene.mp4", another + "/twice/scene.mp4");
        host.Whisparr.Forget();

        await host.DeliverTakenAsync(deliveries[0]);
        await host.DeliverTakenAsync(deliveries[1]);
        await host.DeliverTakenAsync(deliveries[3]);
        await host.DeliverTakenAsync(
            host.Whisparr.Reports("outside", "/elsewhere/scene.mp4", 20, host.Clock.GetUtcNow()));
        await host.DeliverTakenAsync(
            host.Whisparr.Reports("absent", Root + "/absent/scene.mp4", 20, host.Clock.GetUtcNow()));
        await worker.PassAsync();

        Assert.Equal(3, host.Scans.Imported.Count);
        Assert.Equal(
            [
                ImportRefusalCause.NotFoundUnderAnyRoot,
                ImportRefusalCause.AmbiguousCandidates,
                ImportRefusalCause.OutsideWhisparrRootFolders,
            ],
            (await host.RefusedAsync()).Select(refused => refused.Cause).Order());
        Assert.NotEmpty(host.Whisparr.Requests);
        Assert.Empty(host.Whisparr.Writes);
        foreach (var below in taken)
        {
            Assert.Equal(
                "an invented download, first at " + Root + below,
                await File.ReadAllTextAsync(library + below, TestContext.Current.CancellationToken));
        }
    }

    // Whisparr lists every scene of a studio at once and has no page of them. A read for each card would
    // send one request more for each scene it lists. The last request asks StashDB for its scene count.
    [Fact]
    [Trait(SafetyInvariant.Trait, SafetyInvariant.NothingGrowsWithTheLibrary)]
    public async Task APageCostsOneReadOfEachListAndNoneForACard()
    {
        await using var host = await ExampleLibrary.StartAsync(held: false);
        var scenes = Enumerable.Range(0, 40).Select(at => $"scene-{at}").ToList();
        host.Whisparr.HoldsStudio(ExampleLibrary.Studio);
        foreach (var scene in scenes)
        {
            host.Whisparr.Holds(host.Whisparr.Knows(scene, ExampleLibrary.Studio));
        }

        foreach (var owned in scenes.Take(10))
        {
            await host.Library.SceneAsync(owned, studioId: 1);
        }

        foreach (var excluded in scenes.Skip(10).Take(7))
        {
            host.Whisparr.Excludes(excluded);
        }

        // The checks of the setup are read once and held, so they are no cost of the page.
        await host.GetAsync<SetupCheckView>("setup");
        host.Whisparr.Forget();

        var page = await host.MissingPageAsync();

        Assert.Equal(scenes.Skip(17).Order(), page.Cards.Select(card => card.ProviderSceneId).Order());
        Assert.Equal(
            ["GET exclusions", "GET queue", $"GET studio/{ExampleLibrary.Studio}/works", "POST /graphql"],
            host.Whisparr.Requests.Select(sent => sent.ToString()).Order());
    }
}
