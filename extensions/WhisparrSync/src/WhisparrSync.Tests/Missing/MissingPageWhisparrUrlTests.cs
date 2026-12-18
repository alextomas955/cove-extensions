using Cove.Core.Auth;
using Microsoft.AspNetCore.Http.HttpResults;
using Microsoft.Extensions.Logging.Abstractions;
using WhisparrSync.Connection;
using WhisparrSync.Contracts;
using WhisparrSync.Missing;
using WhisparrSync.Options;
using WhisparrSync.Providers;
using WhisparrSync.Tests.TestSupport;
using WhisparrSync.Whisparr;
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
            [("held", "http://whisparr.invalid:6969/whisparr/movie/held"), ("listed-only", null)],
            view.Cards.Select(card => (card.ProviderSceneId, card.WhisparrUrl)));
    }

    [Fact]
    public async Task AStatedWhisparrWebAddressIsWhereTheCardsPageIsBuilt()
    {
        var options = new OptionsStore(new FakeStore(), NullLogger.Instance);
        await options.SaveAsync(
            new WhisparrSyncOptions { WhisparrWebAddress = "https://whisparr.example.net" },
            TestCt);
        var instance = new RecordingWhisparrClient()
            .ReadingStashDb()
            .Listing(ListedEntity, [RecordingWhisparrClient.CatalogueScene("held", instanceSceneId: 11)]);

        var answered = await WhisparrSync.ReadMissingPageAsync(
            new EntityRoute("studio", 7),
            new MissingNarrowing(1, 40, null, null, null, null, null),
            FakePrincipalAccessor.WithPermissions(Permissions.VideosRead),
            new WhisparrAccess(
                options,
                ExtensionTables.HoldingTheTestInstance(),
                TestWhisparrClient.SourceOf(instance),
                new MetadataSourcePort(NullLogger<MetadataSourcePort>.Instance),
                SetupHolds.HoldingNothing(),
                NullLogger.Instance),
            new ProviderEndpointPort(TestProviderCatalogues.Configured("https://stashdb.org/graphql")),
            PlannerOver(identity: ListedEntity),
            TestCt);

        var page = Assert.IsType<Ok<MissingPageView>>(answered.Result).Value!;
        Assert.Equal(MissingRefusalKind.None, page.Refusal);
        var card = Assert.Single(page.Cards);
        Assert.Equal("https://whisparr.example.net/movie/held", card.WhisparrUrl);
    }
}
