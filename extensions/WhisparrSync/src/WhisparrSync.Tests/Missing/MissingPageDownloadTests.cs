using Microsoft.Extensions.Logging.Abstractions;
using WhisparrSync.Contracts;
using WhisparrSync.Tests.TestSupport;
using WhisparrSync.Whisparr;
using static WhisparrSync.Tests.TestSupport.MissingPlanning;

namespace WhisparrSync.Tests.Missing;

public sealed class MissingPageDownloadTests
{
    private static CancellationToken TestCt => TestContext.Current.CancellationToken;

    // Newest first, two to a page: the page holds the scene the instance numbers 11 and one it holds
    // no entry for, and the scene numbered 13 falls on the next page.
    private static RecordingWhisparrClient ListingThreeScenes()
        => new RecordingWhisparrClient().Listing(
            ListedEntity,
            [
                RecordingWhisparrClient.CatalogueScene("newest", monitored: true, date: "2024-03-01", instanceSceneId: 11),
                RecordingWhisparrClient.CatalogueScene("middle", date: "2024-02-01"),
                RecordingWhisparrClient.CatalogueScene("oldest", monitored: true, date: "2024-01-01", instanceSceneId: 13),
            ]);

    [Fact]
    public async Task OneQueueReadAsksForTheHeldScenesOnThePageAndEachCardCarriesItsStage()
    {
        var instance = ListingThreeScenes();
        instance.Downloads[11] = new SceneDownload(SceneDownloadStage.Queued, null);
        instance.Downloads[13] = new SceneDownload(SceneDownloadStage.Downloading, 50);

        var view = await PlannerOver().PlanAsync(
            Request(perPage: 2, menusAlreadyHeld: true), Context(instance), NullLogger.Instance, TestCt);

        Assert.Equal([11], Assert.Single(instance.DownloadReads));
        Assert.Equal(
            [("newest", new SceneDownload(SceneDownloadStage.Queued, null)), ("middle", null)],
            view.Cards.Select(card => (card.ProviderSceneId, card.Download)));
    }

    [Fact]
    public async Task AQueueThatDidNotAnswerLeavesThePageWholeAndStatesNoDownload()
    {
        var instance = ListingThreeScenes();
        instance.Downloads[11] = new SceneDownload(SceneDownloadStage.Queued, null);
        instance.Unreachable.Add(nameof(IWhisparrClient.ReadDownloadsAsync));

        var view = await PlannerOver().PlanAsync(
            Request(perPage: 2, menusAlreadyHeld: true), Context(instance), NullLogger.Instance, TestCt);

        Assert.Equal(MissingRefusalKind.None, view.Refusal);
        Assert.Equal(["newest", "middle"], view.Cards.Select(card => card.ProviderSceneId));
        Assert.All(view.Cards, card => Assert.Null(card.Download));
    }
}
