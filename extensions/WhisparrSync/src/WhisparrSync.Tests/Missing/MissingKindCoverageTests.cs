using Microsoft.Extensions.Logging.Abstractions;
using WhisparrSync.Contracts;
using WhisparrSync.Missing;
using WhisparrSync.Providers;
using WhisparrSync.Tests.TestSupport;
using WhisparrSync.Whisparr;
using static WhisparrSync.Tests.TestSupport.MissingPlanning;

namespace WhisparrSync.Tests.Missing;

public sealed class MissingKindCoverageTests
{

    private static CancellationToken TestCt => TestContext.Current.CancellationToken;

    public static TheoryData<WhisparrEntityKind> EveryKind =>
        [WhisparrEntityKind.Studio, WhisparrEntityKind.Performer, WhisparrEntityKind.Tag];

    [Theory]
    [MemberData(nameof(EveryKind))]
    public async Task AnIdentifiedEntityOfEveryKindAnswersWithCards(WhisparrEntityKind kind)
    {
        var catalogue = new StubProviderCatalogue(catalogueSize: 2);
        var names = new StubEntityNames();

        var instance = new RecordingWhisparrClient().Listing("an-entity", "one", "two");

        var view = await PlannerOver(catalogue, identity: "an-entity", names: names)
            .PlanAsync(Request(kind, menusAlreadyHeld: true), Context(instance), NullLogger.Instance, TestCt);

        Assert.Equal(MissingRefusalKind.None, view.Refusal);
        Assert.Equal(2, view.Cards.Count);
        Assert.Equal(1, catalogue.SizeReads);
        Assert.Equal(
            [nameof(IWhisparrClient.ReadEntityCatalogueAsync), nameof(IWhisparrClient.ReduceExclusionsAsync)],
            instance.Verbs);

        // The library already named it, so the name lookup is not the step that answered.
        Assert.Empty(names.Reads);
    }

    [Theory]
    [MemberData(nameof(EveryKind))]
    public async Task AnEntityWithNoStoredIdentifierReachesTheNameLookup(WhisparrEntityKind kind)
    {
        var catalogue = new StubProviderCatalogue(
            catalogueSize: 1, ProviderIdentityLookup.Matched("looked-up"));
        var names = new StubEntityNames(new EntityName("Vixen", ["Vixen Media"]));

        var view = await PlannerOver(catalogue, identity: null, names: names)
            .PlanAsync(Request(kind, menusAlreadyHeld: true), Context(new RecordingWhisparrClient().Listing("looked-up", "one")), NullLogger.Instance, TestCt);

        Assert.Equal(MissingRefusalKind.None, view.Refusal);
        Assert.Single(view.Cards);

        var looked = Assert.Single(catalogue.Lookups);
        Assert.Equal(kind, looked.Kind);
        Assert.Equal("Vixen", looked.Name);
        Assert.Equal(["Vixen Media"], looked.Aliases);
    }

    [Theory]
    [MemberData(nameof(EveryKind))]
    public async Task AnUnresolvableEntityRefusesAndReadsNoCatalogue(WhisparrEntityKind kind)
    {
        var catalogue = new StubProviderCatalogue(catalogueSize: 1);

        var view = await PlannerOver(catalogue, identity: null, names: new StubEntityNames())
            .PlanAsync(Request(kind, menusAlreadyHeld: true), Context(new RecordingWhisparrClient()), NullLogger.Instance, TestCt);

        Assert.Equal(MissingRefusalKind.NoProviderIdForEntity, view.Refusal);
        Assert.Empty(view.Cards);
        Assert.Equal(0, catalogue.SizeReads);
    }

    [Theory]
    [MemberData(nameof(EveryKind))]
    public async Task TwoExactMatchesCountAsNoIdentifier(WhisparrEntityKind kind)
    {
        var catalogue = new StubProviderCatalogue(
            catalogueSize: 1, ProviderIdentityLookup.Ambiguous);
        var names = new StubEntityNames(new EntityName("Vixen", []));

        var view = await PlannerOver(catalogue, identity: null, names: names)
            .PlanAsync(Request(kind, menusAlreadyHeld: true), Context(new RecordingWhisparrClient()), NullLogger.Instance, TestCt);

        Assert.Equal(MissingRefusalKind.NoProviderIdForEntity, view.Refusal);
        Assert.Equal(0, catalogue.SizeReads);
    }
}
