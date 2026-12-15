using Microsoft.Extensions.Logging.Abstractions;
using WhisparrSync.Tests.TestSupport;
using static WhisparrSync.Tests.TestSupport.MissingPlanning;

namespace WhisparrSync.Tests.Missing;

public sealed class MissingPageWhisparrUrlTests
{
    private static CancellationToken TestCt => TestContext.Current.CancellationToken;

    // Whisparr serves its web interface under the URL base its API is reached on.
    [Fact]
    public async Task ACardTheInstanceHoldsAnEntryForCarriesItsPageUnderTheUrlBaseOfTheAddress()
    {
        var instance = new RecordingWhisparrClient().Listing(
            ListedEntity,
            [
                RecordingWhisparrClient.CatalogueScene("held", date: "2024-03-01", instanceSceneId: 11),
                RecordingWhisparrClient.CatalogueScene("listed-only", date: "2024-02-01"),
            ]);

        var view = await PlannerOver().PlanAsync(
            Request(menusAlreadyHeld: true),
            Context(instance, address: "http://whisparr.invalid:6969/whisparr/"),
            NullLogger.Instance,
            TestCt);

        Assert.Equal(
            [("held", "http://whisparr.invalid:6969/whisparr/movie/11"), ("listed-only", null)],
            view.Cards.Select(card => (card.ProviderSceneId, card.WhisparrUrl)));
    }
}
