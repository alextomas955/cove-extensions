using System.Net;
using Cove.Core.Interfaces;
using Microsoft.Extensions.Logging.Abstractions;
using WhisparrSync.Contracts;
using WhisparrSync.Identity;
using WhisparrSync.Missing;
using WhisparrSync.Monitoring;
using WhisparrSync.Options;
using WhisparrSync.Providers;
using WhisparrSync.Tests.TestSupport;
using WhisparrSync.Whisparr;

namespace WhisparrSync.Tests.Missing;

// An absence has to say which absence it is. A catalogue that was never read, an entity the instance
// has not been told about and an entity the source names no identifier for send a reader somewhere
// different, so none of them may collapse into an empty page.
public sealed class MissingAbstentionTests
{
    private const string SomeKey = "0e2e0e2e0e2e0e2e0e2e0e2e0e2e0e2e";
    private const string StashDb = "https://stashdb.org/graphql";

    private static Uri SomeInstance => new("http://whisparr.invalid:6969");

    private static CancellationToken TestCt => TestContext.Current.CancellationToken;

    // A transport failure reaching the instance is contained here, so the tab states it and offers a
    // retry rather than the request failing outright.
    [Fact]
    public async Task AFailureReachingTheInstanceIsContained()
    {
        var view = await PlannerOver()
            .PlanAsync(
                Request(),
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

        var view = await new MissingPagePlanner(
            new MissingIdentityResolver(
                new StubEntityIdentities(IdentityResolution.Unmatched),
                TestProviderCatalogues.Naming(catalogue),
                new StubEntityNames(new EntityName("Brazzers", []))),
            TestProviderCatalogues.Naming(catalogue),
            new StubOwnedScenes(),
            new InstanceCatalogueCache(TimeProvider.System))
            .PlanAsync(Request(), Context(new RecordingWhisparrClient()), NullLogger.Instance, TestCt);

        Assert.Equal(MissingRefusalKind.ProviderUnreachable, view.Refusal);
        Assert.Empty(view.Cards);
    }

    [Fact]
    public async Task ASourceThatNamesNoSuchEntityIsStillTheEntityRefusal()
    {
        var catalogue = new StubProviderCatalogue();

        var view = await new MissingPagePlanner(
            new MissingIdentityResolver(
                new StubEntityIdentities(IdentityResolution.Unmatched),
                TestProviderCatalogues.Naming(catalogue),
                new StubEntityNames(new EntityName("Brazzers", []))),
            TestProviderCatalogues.Naming(catalogue),
            new StubOwnedScenes(),
            new InstanceCatalogueCache(TimeProvider.System))
            .PlanAsync(Request(), Context(new RecordingWhisparrClient()), NullLogger.Instance, TestCt);

        Assert.Equal(MissingRefusalKind.NoProviderIdForEntity, view.Refusal);
        Assert.Empty(view.Cards);
    }

    private static MissingPageRequest Request()
        => new(
            WhisparrEntityKind.Studio,
            7,
            Page: 1,
            PerPage: 40,
            Sort: null,
            TitleSearch: null,
            Filters: new Dictionary<string, string>(),
            MenusAlreadyHeld: true);

    private static MissingPageContext Context(RecordingWhisparrClient instance)
        => new(
            new WhisparrBinding(SomeInstance, SomeKey),
            MetadataSource.StashDb,
            new ResolvedProvider(StashDb, "a-key", 240),
            instance);

    // Answers nothing at all, as a transport that dropped does.
    private static RecordingWhisparrClient Failing()
    {
        var instance = new RecordingWhisparrClient();
        instance.Unreachable.Add(nameof(IWhisparrClient.ReadEntityCatalogueAsync));
        return instance;
    }

    private static MissingPagePlanner PlannerOver()
        => new(
            new MissingIdentityResolver(
                new StubEntityIdentities("an-entity"),
                TestProviderCatalogues.Naming(new StubProviderCatalogue()),
                new StubEntityNames()),
            TestProviderCatalogues.Naming(new StubProviderCatalogue()),
            new StubOwnedScenes(),
            new InstanceCatalogueCache(TimeProvider.System));

    // The shipped catalogue over a transport that refuses the credential. A stub could report a
    // failure the shipped catalogue never reports, leaving this file asserting the stub.
    private static StashDbCatalogue RefusingCatalogue()
    {
        var config = new CoveConfiguration();
        config.Scraping.MetadataServers.Add(
            new MetadataServerInstance
            {
                Endpoint = StashDb,
                ApiKey = SomeKey,
                Name = "stashdb",

                // Zero paces nothing, so this does not wait on a limiter to answer a refusal.
                MaxRequestsPerMinute = 0,
            });

        return new StashDbCatalogue(
            new HttpClient(BodyRecordingHandler.Answering(HttpStatusCode.Unauthorized, "{}"))
            {
                BaseAddress = new Uri(StashDb),
            },
            new ProviderEndpointPort(config),
            new OptionsStore(new FakeStore()),
            new ProviderPacer(),
            NullLogger.Instance);
    }
}
