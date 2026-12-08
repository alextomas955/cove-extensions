using System.Net;
using Microsoft.Extensions.Logging.Abstractions;
using WhisparrSync.Contracts;
using WhisparrSync.Missing;
using WhisparrSync.Providers;
using WhisparrSync.Tests.TestSupport;
using WhisparrSync.Whisparr;
using static WhisparrSync.Tests.TestSupport.MissingPlanning;

namespace WhisparrSync.Tests.Missing;

// An absence has to say which absence it is. A catalogue that was never read, an entity the instance
// has not been told about and an entity the source names no identifier for send a reader somewhere
// different, so none of them may collapse into an empty page.
public sealed class MissingAbstentionTests
{
    private const string StashDb = "https://stashdb.org/graphql";

    private static CancellationToken TestCt => TestContext.Current.CancellationToken;

    // A transport failure reaching the instance is contained here, so the tab states it and offers a
    // retry rather than the request failing outright.
    [Fact]
    public async Task AFailureReachingTheInstanceIsContained()
    {
        var view = await PlannerOver(identity: "an-entity")
            .PlanAsync(
                Request(menusAlreadyHeld: true),
                Context(Failing()),
                NullLogger.Instance,
                TestCt);

        Assert.Equal(MissingRefusalKind.WhisparrCatalogueNotRead, view.Refusal);
        Assert.Empty(view.Cards);
    }

    [Fact]
    public async Task ASourceThatRefusedTheNameLookupIsNeverReadAsAnEntityItHasNoIdFor()
    {
        var catalogue = RefusingCatalogue();

        var view = await PlannerOver(
                catalogue, identity: null, names: new StubEntityNames(new EntityName("Brazzers", [])))
            .PlanAsync(
                Request(menusAlreadyHeld: true),
                Context(new RecordingWhisparrClient()),
                NullLogger.Instance,
                TestCt);

        Assert.Equal(MissingRefusalKind.ProviderUnreachable, view.Refusal);
        Assert.Empty(view.Cards);
    }

    [Fact]
    public async Task ASourceThatNamesNoSuchEntityIsStillTheEntityRefusal()
    {
        var catalogue = new StubProviderCatalogue();

        var view = await PlannerOver(
                catalogue, identity: null, names: new StubEntityNames(new EntityName("Brazzers", [])))
            .PlanAsync(
                Request(menusAlreadyHeld: true),
                Context(new RecordingWhisparrClient()),
                NullLogger.Instance,
                TestCt);

        Assert.Equal(MissingRefusalKind.NoProviderIdForEntity, view.Refusal);
        Assert.Empty(view.Cards);
    }

    // Answers nothing at all, as a transport that dropped does.
    private static RecordingWhisparrClient Failing()
    {
        var instance = new RecordingWhisparrClient();
        instance.Unreachable.Add(nameof(IWhisparrClient.ReadEntityCatalogueAsync));
        return instance;
    }

    // The shipped catalogue over a transport that refuses the credential. A stub could report a
    // failure the shipped catalogue never reports, leaving this file asserting the stub.
    private static StashDbCatalogue RefusingCatalogue()
        => TestProviderCatalogues.StashDbCatalogueOver(
            new HttpClient(BodyRecordingHandler.Answering(HttpStatusCode.Unauthorized, "{}"))
            {
                BaseAddress = new Uri(StashDb),
            },
            StashDb);
}
