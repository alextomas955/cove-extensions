using System.Globalization;
using System.Net;
using Microsoft.Extensions.Logging.Abstractions;
using WhisparrSync.Contracts;
using WhisparrSync.Missing;
using WhisparrSync.Providers;
using WhisparrSync.Tests.TestSupport;
using WhisparrSync.Whisparr;
using static WhisparrSync.Tests.TestSupport.MissingPlanning;

namespace WhisparrSync.Tests.Missing;

public sealed class MissingPagePlannerTests
{
    // Transcribed from MissingPagePlanner, never read off it: a bound asserted against its own
    // declaration holds at every value, including one the size of a library.
    private const int ShippedOwnedQueryBatch = 500;

    private static CancellationToken TestCt => TestContext.Current.CancellationToken;

    [Fact]
    public async Task OnePageIsOneInstanceRead()
    {
        var instance = InstanceListing(ScenesNamed("a", "b", "c"));

        await PlannerOver()
            .PlanAsync(Request(), Context(instance), NullLogger.Instance, TestCt);

        Assert.Equal(1, CatalogueReads(instance));
    }

    // The count beside the tab and the page under it are the same read, so opening a tab costs the
    // instance one request rather than two.
    [Fact]
    public async Task TheCountAndThePageShareOneRead()
    {
        var instance = InstanceListing(ScenesNamed("a", "b"));
        var planner = PlannerOver();

        await planner.CountAsync(Request(), Context(instance), TestCt);
        await planner.PlanAsync(Request(), Context(instance), NullLogger.Instance, TestCt);

        Assert.Equal(1, CatalogueReads(instance));
    }

    // The figure is what is missing, not the size of a catalogue: what the library already holds has
    // left the set before anything is counted.
    [Fact]
    public async Task ScenesTheLibraryHoldsLeaveTheSetAndTheCount()
    {
        var instance = InstanceListing(
            ScenesNamed([.. Enumerable.Range(0, 40).Select(index => $"scene-{index}")]));
        var owned = new RecordingOwnedScenes("scene-0", "scene-1", "scene-2", "scene-3", "scene-4");
        var planner = PlannerOver(owned: owned);

        var view = await planner.PlanAsync(Request(), Context(instance), NullLogger.Instance, TestCt);
        var count = await planner.CountAsync(Request(), Context(instance), TestCt);

        Assert.Equal(35, view.Cards.Count);
        Assert.Equal(35, view.CatalogueSize);
        Assert.Equal(35, count.Count);
    }

    // The instance builds its catalogue over the minutes after an entity is added, so the two
    // figures differ while that runs. Neither is the missing set the cards came from.
    [Fact]
    public async Task ThePageCarriesWhatTheInstanceListsBesideWhatTheSourceCounts()
    {
        var catalogue = new RecordingCatalogue() { Counted = 1205 };
        var instance = InstanceListing(
            ScenesNamed([.. Enumerable.Range(0, 40).Select(index => $"scene-{index}")]));
        var owned = new RecordingOwnedScenes("scene-0", "scene-1", "scene-2", "scene-3", "scene-4");

        var view = await PlannerOver(catalogue, owned)
            .PlanAsync(Request(), Context(instance), NullLogger.Instance, TestCt);

        Assert.Equal(40, view.InstanceCatalogueCount);
        Assert.Equal(1205, view.ProviderCatalogueCount);
        Assert.Equal(35, view.CatalogueSize);
    }

    // A refresh reaches the instance rather than the list held from the page before. Any other page
    // turn reuses that list, however far short of the source's count it is: under a scope that
    // excludes older scenes it never catches up.
    [Theory]
    [InlineData(false, 1)]
    [InlineData(true, 2)]
    public async Task OnlyAFreshRequestReadsTheCatalogueAgain(bool fresh, int reads)
    {
        var catalogue = new RecordingCatalogue() { Counted = 1205 };
        var instance = InstanceListing(ScenesNamed("a", "b"));
        var planner = PlannerOver(catalogue);

        await planner.PlanAsync(Request(), Context(instance), NullLogger.Instance, TestCt);
        await planner.PlanAsync(
            Request() with { Fresh = fresh }, Context(instance), NullLogger.Instance, TestCt);

        Assert.Equal(reads, CatalogueReads(instance));
    }

    // The figures state how large the entity's catalogue is on each side, so the source is counted
    // for the page's own entity whatever narrowing the page carries.
    [Fact]
    public async Task TheSourceIsCountedForThePagesOwnEntity()
    {
        var catalogue = new RecordingCatalogue() { Counted = 12 };
        var instance = InstanceListing(ScenesNamed("alpha", "beta"));

        await PlannerOver(catalogue).PlanAsync(
            Request() with
            {
                Page = 2,
                TitleSearch = "a",
                Filters = new Dictionary<string, string> { ["tag"] = "t-1" },
            },
            Context(instance),
            NullLogger.Instance,
            TestCt);

        Assert.Equal(
            new ProviderCatalogueRequest(WhisparrEntityKind.Studio, "a-studio"),
            catalogue.SizeRequest);
    }

    // A source that answered no figure and one that lists nothing are different answers, and the
    // page is served either way.
    [Theory]
    [InlineData(null)]
    [InlineData(0)]
    public async Task ASourceThatCountedNothingIsHeldApartFromOneThatAnsweredNoFigure(int? counted)
    {
        var catalogue = new RecordingCatalogue() { Counted = counted };
        var instance = InstanceListing(ScenesNamed("a", "b"));

        var view = await PlannerOver(catalogue)
            .PlanAsync(Request(), Context(instance), NullLogger.Instance, TestCt);

        Assert.Equal(counted, view.ProviderCatalogueCount);
        Assert.Equal(2, view.InstanceCatalogueCount);
        Assert.Equal(2, view.Cards.Count);
        Assert.Equal(MissingRefusalKind.None, view.Refusal);
    }

    // An entity the instance has never been told about is a different answer from one it holds and
    // lists nothing under.
    [Fact]
    public async Task AnEntityTheInstanceDoesNotHoldSaysSoRatherThanListingNothing()
    {
        var instance = new RecordingWhisparrClient();

        var view = await PlannerOver()
            .PlanAsync(Request(), Context(instance), NullLogger.Instance, TestCt);

        Assert.Equal(MissingRefusalKind.EntityNotInWhisparr, view.Refusal);
        Assert.Empty(view.Cards);
    }

    // An instance that did not answer is never read as an empty catalogue: the size stays at zero
    // rather than being reported as a measurement.
    [Fact]
    public async Task AnInstanceThatDidNotAnswerIsHeldApartFromAnEntityItDoesNotHold()
    {
        var instance = new RecordingWhisparrClient();
        instance.Unreachable.Add(nameof(IWhisparrClient.ReadEntityCatalogueAsync));

        var view = await PlannerOver()
            .PlanAsync(Request(), Context(instance), NullLogger.Instance, TestCt);

        Assert.Equal(MissingRefusalKind.WhisparrCatalogueNotRead, view.Refusal);
        Assert.Empty(view.Cards);
        Assert.Equal(0, view.CatalogueSize);
    }

    [Fact]
    public async Task AnInstanceThatAnsweredNothingWithinTheBoundIsHeldApartTheSameWay()
    {
        var instance = new RecordingWhisparrClient();
        instance.TimingOut.Add(nameof(IWhisparrClient.ReadEntityCatalogueAsync));

        var view = await PlannerOver()
            .PlanAsync(Request(), Context(instance), NullLogger.Instance, TestCt);

        Assert.Equal(MissingRefusalKind.WhisparrCatalogueNotRead, view.Refusal);
        Assert.Empty(view.Cards);
    }

    // A retry answers the same list again, so this is held apart from an answer that did not arrive,
    // and the next page asks for no second copy of it.
    [Fact]
    public async Task AnEntityListingMoreScenesThanOneReadHoldsIsRefusedForThatCauseAfterOneRead()
    {
        var rows = string.Join(',', Enumerable.Range(0, WhisparrInstance.MaxCatalogueScenes + 1)
            .Select(at => "{\"foreignId\":\"s" + at.ToString(CultureInfo.InvariantCulture) + "\"}"));
        var answer = (HttpStatusCode.OK, "[" + rows + "]");
        var handler = BodyRecordingHandler.AnsweringInTurn(answer, answer);
        var context = Context(TestWhisparrClient.Over(handler));
        var planner = PlannerOver();

        var view = await planner.PlanAsync(Request(), context, NullLogger.Instance, TestCt);
        var again = await planner.PlanAsync(Request(), context, NullLogger.Instance, TestCt);

        Assert.Equal(MissingRefusalKind.WhisparrCatalogueTooLarge, view.Refusal);
        Assert.Empty(view.Cards);
        Assert.Equal(MissingRefusalKind.WhisparrCatalogueTooLarge, again.Refusal);
        Assert.Single(handler.Requests);
    }

    [Fact]
    public async Task AnEmptyCatalogueIsAMeasurementAndNotARefusal()
    {
        var instance = InstanceListing([]);

        var view = await PlannerOver()
            .PlanAsync(Request(), Context(instance), NullLogger.Instance, TestCt);

        Assert.Equal(MissingRefusalKind.None, view.Refusal);
        Assert.Empty(view.Cards);
        Assert.Equal(0, view.CatalogueSize);
    }

    // The state is the instance's own flag on the row the card came from, so no status is asked for
    // afterwards and no card can carry one read for a different scene.
    [Fact]
    public async Task ACardCarriesTheMonitoredFlagOffItsOwnRow()
    {
        var instance = InstanceListing(
        [
            Scene("a", monitored: true),
            Scene("b", monitored: false),
        ]);

        var view = await PlannerOver()
            .PlanAsync(Request(), Context(instance), NullLogger.Instance, TestCt);

        Assert.Equal(
            [MissingSceneState.Monitored, MissingSceneState.Unmonitored],
            view.Cards.Select(card => card.State));
    }

    [Fact]
    public async Task AnUnresolvedIdentityRefusesAndAsksTheInstanceNothing()
    {
        var instance = InstanceListing(ScenesNamed("a"));

        var view = await PlannerOver(identity: null)
            .PlanAsync(Request(), Context(instance), NullLogger.Instance, TestCt);

        Assert.Equal(MissingRefusalKind.NoProviderIdForEntity, view.Refusal);
        Assert.Empty(view.Cards);
        Assert.Equal(0, CatalogueReads(instance));
    }

    [Fact]
    public async Task AnUnresolvableEntitysCountIsNullRatherThanZero()
    {
        var instance = InstanceListing(ScenesNamed("a"));

        var count = await PlannerOver(identity: null)
            .CountAsync(Request(), Context(instance), TestCt);

        Assert.Null(count.Count);
        Assert.Equal(0, CatalogueReads(instance));
    }

    [Fact]
    public async Task AHostNamingNoProviderRefusesWithoutAskingAnything()
    {
        var instance = InstanceListing(ScenesNamed("a"));

        var view = await PlannerOver()
            .PlanAsync(
                Request(), Context(instance, withProvider: false), NullLogger.Instance, TestCt);

        Assert.Equal(MissingRefusalKind.NoMetadataProviderConfigured, view.Refusal);
        Assert.Equal(0, CatalogueReads(instance));
    }

    [Fact]
    public async Task MenusComeOffTheScenesAndAreOmittedWhenTheCallerHoldsThem()
    {
        var instance = InstanceListing(
        [
            Scene("a", performer: "Ada Byron", tag: "Drama"),
            Scene("b", performer: "Ada Byron", tag: "Comedy"),
        ]);
        var planner = PlannerOver();

        var view = await planner.PlanAsync(Request(), Context(instance), NullLogger.Instance, TestCt);
        var held = await planner.PlanAsync(
            Request() with { MenusAlreadyHeld = true },
            Context(instance),
            NullLogger.Instance,
            TestCt);

        Assert.Equal(["performer", "tag"], view.Facets.Select(menu => menu.Key));
        Assert.Equal(["Ada Byron"], view.Facets[0].Values.Select(value => value.Label));
        Assert.Equal(["Comedy", "Drama"], view.Facets[1].Values.Select(value => value.Label));
        Assert.Empty(held.Facets);
    }

    // The narrowing applies before paging, so the size counts only the scenes in the state picked.
    [Fact]
    public async Task AStatusNarrowingKeepsOnlyScenesInThatStateAcrossTheWholeSet()
    {
        var instance = InstanceListing(
        [
            Scene("a", monitored: true),
            Scene("b", monitored: false),
            Scene("c", monitored: true),
            Scene("d", monitored: false),
            Scene("e", monitored: false),
        ]);
        var planner = PlannerOver();

        var unmonitored = await planner.PlanAsync(
            Request() with
            {
                PerPage = 2,
                Filters = new Dictionary<string, string> { ["status"] = "unmonitored" },
            },
            Context(instance),
            NullLogger.Instance,
            TestCt);
        var monitored = await planner.PlanAsync(
            Request() with { Filters = new Dictionary<string, string> { ["status"] = "monitored" } },
            Context(instance),
            NullLogger.Instance,
            TestCt);

        Assert.Equal(3, unmonitored.CatalogueSize);
        Assert.Equal(["b", "d"], unmonitored.Cards.Select(card => card.ProviderSceneId));
        Assert.Equal(["a", "c"], monitored.Cards.Select(card => card.ProviderSceneId));
    }

    [Fact]
    public async Task TheStatusMenuIsOfferedOnlyWhereBothStatesAreListed()
    {
        var mixed = InstanceListing([Scene("a", monitored: true), Scene("b", monitored: false)]);
        var allUnmonitored = InstanceListing(ScenesNamed("a", "b"));

        var offered = await PlannerOver()
            .PlanAsync(Request(), Context(mixed), NullLogger.Instance, TestCt);
        var withheld = await PlannerOver()
            .PlanAsync(Request(), Context(allUnmonitored), NullLogger.Instance, TestCt);

        Assert.Equal(["status"], offered.Facets.Select(menu => menu.Key));
        Assert.Equal(
            ["monitored", "unmonitored"], offered.Facets[0].Values.Select(value => value.Value));
        Assert.Empty(withheld.Facets);
    }

    [Fact]
    public async Task APageUnderNoNamedOrderingLeadsWithTheNewestScene()
    {
        var instance = InstanceListing(
        [
            Scene("older", date: "2021-01-01"),
            Scene("newer", date: "2024-06-01"),
            Scene("undated"),
        ]);

        var view = await PlannerOver()
            .PlanAsync(Request(), Context(instance), NullLogger.Instance, TestCt);

        Assert.Equal(["newer", "older", "undated"], view.Cards.Select(card => card.ProviderSceneId));
    }

    [Theory]
    [InlineData(InstanceCatalogueLogic.TitleAscending, "a-scene", "b-scene")]
    [InlineData(InstanceCatalogueLogic.TitleDescending, "b-scene", "a-scene")]
    public async Task AnOrderingTheCallerNamedIsTheOneApplied(
        string ordering, string first, string second)
    {
        var instance = InstanceListing(
        [
            Scene("b-scene", date: "2021-01-01"),
            Scene("a-scene", date: "2024-06-01"),
        ]);

        var view = await PlannerOver().PlanAsync(
            Request() with { Sort = ordering },
            Context(instance),
            NullLogger.Instance,
            TestCt);

        Assert.Equal([first, second], view.Cards.Select(card => card.ProviderSceneId));
    }

    [Fact]
    public async Task APageTurnMovesThroughTheSetWithoutRepeatingIt()
    {
        var instance = InstanceListing(ScenesNamed("a", "b", "c", "d", "e"));
        var planner = PlannerOver();

        var first = await planner.PlanAsync(
            Request() with { PerPage = 2 }, Context(instance), NullLogger.Instance, TestCt);
        var second = await planner.PlanAsync(
            Request() with { Page = 2, PerPage = 2 }, Context(instance), NullLogger.Instance, TestCt);
        var past = await planner.PlanAsync(
            Request() with { Page = 9, PerPage = 2 }, Context(instance), NullLogger.Instance, TestCt);

        Assert.Equal(2, first.Cards.Count);
        Assert.Empty(
            first.Cards.Select(card => card.ProviderSceneId)
                .Intersect(second.Cards.Select(card => card.ProviderSceneId)));
        Assert.Empty(past.Cards);
    }

    // The tab moves a reader on a page past the end to the last page, which it works out from the
    // size.
    [Fact]
    public async Task APagePastTheEndKeepsTheSize()
    {
        var instance = InstanceListing(ScenesNamed("a", "b", "c", "d", "e"));

        var past = await PlannerOver().PlanAsync(
            Request() with { Page = 9, PerPage = 2 }, Context(instance), NullLogger.Instance, TestCt);

        Assert.Empty(past.Cards);
        Assert.Equal(5, past.CatalogueSize);
    }

    [Fact]
    public async Task ACardCarriesTheAddressTheSourceNamedForItsScene()
    {
        var catalogue = new RecordingCatalogue()
        {
            Address = id => $"https://a.source.invalid/scenes/{id}",
        };
        var instance = InstanceListing([Scene("a"), Scene("b")]);

        var view = await PlannerOver(catalogue)
            .PlanAsync(Request(), Context(instance), NullLogger.Instance, TestCt);

        Assert.Equal(
            ["https://a.source.invalid/scenes/a", "https://a.source.invalid/scenes/b"],
            view.Cards.Select(card => card.SceneUrl));
    }

    [Fact]
    public async Task ACardFromASourceThatNamesNoAddressCarriesNone()
    {
        var instance = InstanceListing(ScenesNamed("a"));

        var view = await PlannerOver(new RecordingCatalogue())
            .PlanAsync(Request(), Context(instance), NullLogger.Instance, TestCt);

        Assert.Null(Assert.Single(view.Cards).SceneUrl);
    }

    [Fact]
    public async Task ACardTheInstanceNamedNoCoverForTakesTheSourcesPoster()
    {
        var catalogue = new CoverReadingCatalogue()
        {
            Cover = id => $"https://a.source.invalid/{id}.jpg",
        };
        var instance = InstanceListing(ScenesNamed("a", "b"));

        var view = await PlannerOver(catalogue)
            .PlanAsync(Request(), Context(instance), NullLogger.Instance, TestCt);

        Assert.Equal(
            ["https://a.source.invalid/a.jpg", "https://a.source.invalid/b.jpg"],
            view.Cards.Select(card => card.CoverUrl));
    }

    [Fact]
    public async Task ACardTheInstanceAlreadyCoveredKeepsItAndIsNotAskedAbout()
    {
        var catalogue = new CoverReadingCatalogue() { Cover = _ => "https://a.source.invalid/other.jpg" };
        var instance = InstanceListing(
        [
            Scene("a", cover: "https://an.instance.invalid/a.jpg"),
            Scene("b"),
        ]);

        var view = await PlannerOver(catalogue)
            .PlanAsync(Request(), Context(instance), NullLogger.Instance, TestCt);

        Assert.Equal(
            ["https://an.instance.invalid/a.jpg", "https://a.source.invalid/other.jpg"],
            view.Cards.Select(card => card.CoverUrl));
        Assert.Equal(["b"], catalogue.CoverReads);
    }

    [Fact]
    public async Task ASourceHoldingNoCoverRoleLeavesEveryCardBareAndIssuesNoRead()
    {
        var catalogue = new RecordingCatalogue() { Cover = _ => "https://a.source.invalid/a.jpg" };
        var instance = InstanceListing(ScenesNamed("a", "b"));

        var view = await PlannerOver(catalogue)
            .PlanAsync(Request(), Context(instance), NullLogger.Instance, TestCt);

        Assert.All(view.Cards, card => Assert.Null(card.CoverUrl));
        Assert.Empty(catalogue.CoverReads);
    }

    [Fact]
    public async Task ASceneTheSourceNamedNoCoverForKeepsNoneWhileTheRestOfThePageFills()
    {
        var catalogue = new CoverReadingCatalogue()
        {
            Cover = id => id == "b" ? null : $"https://a.source.invalid/{id}.jpg",
        };
        var instance = InstanceListing(ScenesNamed("a", "b", "c"));

        var view = await PlannerOver(catalogue)
            .PlanAsync(Request(), Context(instance), NullLogger.Instance, TestCt);

        Assert.Equal(
            ["https://a.source.invalid/a.jpg", null, "https://a.source.invalid/c.jpg"],
            view.Cards.Select(card => card.CoverUrl));
        Assert.Equal(MissingRefusalKind.None, view.Refusal);
    }

    [Fact]
    public async Task ThePageCostsOneCoverReadPerCardAndNoneForTheCatalogueBehindIt()
    {
        var catalogue = new CoverReadingCatalogue()
        {
            Cover = id => $"https://a.source.invalid/{id}.jpg",
        };
        var instance = InstanceListing(
            ScenesNamed([.. Enumerable.Range(0, 90).Select(index => $"scene-{index}")]));

        var view = await PlannerOver(catalogue).PlanAsync(
            Request() with { PerPage = 5 }, Context(instance), NullLogger.Instance, TestCt);

        Assert.Equal(5, view.Cards.Count);
        Assert.Equal(90, view.CatalogueSize);
        Assert.Equal(5, catalogue.CoverReads.Count);
    }

    // The source holds every caller to a number of requests a minute, so a large page takes the
    // covers of its first scenes and leaves the rest without one.
    [Fact]
    public async Task ALargePageReadsTheCoversOfItsFirstFortyBareCardsAndNoMore()
    {
        var catalogue = new CoverReadingCatalogue()
        {
            Cover = id => $"https://a.source.invalid/{id}.jpg",
        };
        var instance = InstanceListing(
            [Scene("covered", cover: "https://an.instance.invalid/a.jpg"), .. ScenesNamed([.. Many(90)])]);

        var view = await PlannerOver(catalogue)
            .PlanAsync(Request(perPage: 91), Context(instance), NullLogger.Instance, TestCt);

        Assert.Equal(91, view.Cards.Count);
        Assert.Equal(40, catalogue.CoverReads.Count);
        Assert.Equal(
            [.. view.Cards.Where(card => card.ProviderSceneId != "covered").Take(40)
                .Select(card => card.ProviderSceneId)],
            catalogue.CoverReads);
        Assert.Equal(50, view.Cards.Count(card => card.CoverUrl is null));
    }

    // The identifiers travel as a query parameter list, so a catalogue-sized one is a query whose
    // length grows with the library.
    [Fact]
    public async Task TheShippedBatchIsFiveHundredIdentifiersPerQuery()
    {
        var instance = InstanceListing(ScenesNamed([.. Many(ShippedOwnedQueryBatch + 1)]));
        var owned = new RecordingOwnedScenes();

        await PlannerOver(owned: owned)
            .PlanAsync(Request(), Context(instance), NullLogger.Instance, TestCt);

        Assert.Equal(ShippedOwnedQueryBatch, owned.Asked[0].Count);
        Assert.Single(owned.Asked[^1]);
    }

    [Fact]
    public async Task APageAnswersNoMoreCardsThanAskedForHoweverLargeTheCatalogue()
    {
        var instance = InstanceListing(ScenesNamed([.. Many(25)]));

        var view = await PlannerOver(owned: new RecordingOwnedScenes())
            .PlanAsync(Request(perPage: 6), Context(instance), NullLogger.Instance, TestCt);

        Assert.Equal(6, view.Cards.Count);
        Assert.Equal(25, view.CatalogueSize);
    }

    // The reduction is applied per batch now, so a scene the library holds in the last batch is
    // removed by that batch's own answer rather than by a set carried across all of them.
    [Fact]
    public async Task ASceneTheLibraryHoldsInALaterBatchStillLeavesTheSet()
    {
        var instance = InstanceListing(ScenesNamed([.. Many(ShippedOwnedQueryBatch + 1)]));
        var owned = new RecordingOwnedScenes("scene-00", "scene-500");

        var view = await PlannerOver(owned: owned)
            .PlanAsync(Request(), Context(instance), NullLogger.Instance, TestCt);

        Assert.Equal(2, owned.Asked.Count);
        Assert.Equal(499, view.CatalogueSize);
    }

    private static IEnumerable<string> Many(int count)
        => Enumerable.Range(0, count).Select(index => $"scene-{index:00}");

    private static List<WhisparrCatalogueScene> ScenesNamed(params string[] ids)
        => [.. ids.Select(id => Scene(id))];

    [Fact]
    public async Task EveryPageNamesTheSourceItWasReadFrom()
    {
        var catalogue = new CoverReadingCatalogue() { ProviderName = "ThePornDB" };
        var instance = InstanceListing(ScenesNamed("a"));

        var answered = await PlannerOver(catalogue)
            .PlanAsync(Request(), Context(instance), NullLogger.Instance, TestCt);
        var refused = await PlannerOver(catalogue, identity: null)
            .PlanAsync(Request(), Context(instance), NullLogger.Instance, TestCt);

        Assert.Equal("ThePornDB", answered.ProviderName);
        Assert.Equal(MissingRefusalKind.NoProviderIdForEntity, refused.Refusal);
        Assert.Equal("ThePornDB", refused.ProviderName);
    }

    // The figure beside the tab and the list under it are one derivation. A scene excluded on the
    // instance leaves both, so a reader is never given a count their own list cannot account for.
    [Fact]
    public async Task ScenesExcludedOnTheInstanceLeaveTheSetAndTheCount()
    {
        var instance = InstanceListing(ScenesNamed("a", "b", "c"));
        var planner = PlannerOver();
        instance.Excluded["b"] = 1;
        var context = Context(instance);

        var view = await planner.PlanAsync(Request(), context, NullLogger.Instance, TestCt);
        var count = await planner.CountAsync(Request(), context, TestCt);

        Assert.Equal(["a", "c"], view.Cards.Select(card => card.ProviderSceneId));
        Assert.Equal(2, view.CatalogueSize);
        Assert.Equal(2, count.Count);
        Assert.Equal(1, view.ExcludedCount);
    }

    // A figure beside the tab reads as the whole answer. Whisparr lists only some of the scenes of a
    // studio it does not monitor, so the figure stands only where the list reaches the source's count.
    [Theory]
    [InlineData(true, 154, 1)]
    [InlineData(false, 154, null)]
    [InlineData(false, null, null)]
    [InlineData(false, 2, 1)]
    public async Task AnIncompleteListIsNotCounted(bool reads, int? counted, int? expected)
    {
        var instance = InstanceListing(ScenesNamed("a", "b"));
        instance.Answering(
            nameof(IWhisparrClient.ReadStudioAsync),
            RecordingWhisparrClient.Json(
                200, $$"""{"id":4,"monitored":{{(reads ? "true" : "false")}}}"""));

        var count = await PlannerOver(
                new RecordingCatalogue() { Counted = counted }, new RecordingOwnedScenes("a"))
            .CountAsync(Request(), Context(instance), TestCt);

        Assert.Equal(expected, count.Count);
    }

    [Fact]
    public async Task ThePageCarriesTheVideosThatCannotBeMatched()
    {
        var instance = InstanceListing(ScenesNamed("a"));
        var owned = new RecordingOwnedScenes
        {
            WithoutSourceId = new VideosWithoutSourceId(40, 153),
        };

        var view = await PlannerOver(owned: owned)
            .PlanAsync(Request(), Context(instance), NullLogger.Instance, TestCt);

        Assert.Equal(
            new MissingUnmatchedVideos(40, 153, "stashdb.org"), view.UnmatchedVideos);
    }

    // An exclusion list that did not arrive whole leaves the scenes this reader excluded in the set.
    // The catalogue was read and only the subtraction was lost, so the list is still answered, under
    // the refusal naming what could not be read. The figure counts what the list carries, so the two
    // still agree.
    [Fact]
    public async Task AnExclusionListThatDidNotArriveIsListedUnderItsOwnRefusal()
    {
        var instance = InstanceListing(ScenesNamed("a", "b"));
        var planner = PlannerOver();
        instance.ExclusionListDoesNotArrive = true;
        var context = Context(instance);

        var view = await planner.PlanAsync(Request(), context, NullLogger.Instance, TestCt);
        var count = await planner.CountAsync(Request(), context, TestCt);

        Assert.Equal(MissingRefusalKind.WhisparrExclusionsNotRead, view.Refusal);
        Assert.Equal(["a", "b"], view.Cards.Select(card => card.ProviderSceneId));
        Assert.Equal(2, count.Count);
    }

    // The held catalogue carries the row ids the instance addresses its own scenes by, and a mark
    // taken from this page sends one of them. A second instance is asked for its own rather than
    // answered the first one's, however quickly the connection was changed.
    [Fact]
    public async Task ACatalogueHeldFromOneInstanceIsNotAnsweredForAnother()
    {
        var planner = PlannerOver();
        var first = InstanceListing(ScenesNamed("a"));
        var second = InstanceListing(ScenesNamed("a"));

        await planner.PlanAsync(
            Request(), Context(first, address: "http://whisparr-a.invalid:6969"),
            NullLogger.Instance, TestCt);
        await planner.PlanAsync(
            Request(), Context(second, address: "http://whisparr-b.invalid:6969"),
            NullLogger.Instance, TestCt);

        Assert.Equal(1, CatalogueReads(first));
        Assert.Equal(1, CatalogueReads(second));
    }

    private static WhisparrCatalogueScene Scene(
        string id,
        bool monitored = false,
        string? date = null,
        string? performer = null,
        string? tag = null,
        string? cover = null)
        => new(
            id,
            id,
            date,
            cover,
            null,
            null,
            performer is null ? [] : [new WhisparrCataloguePerformer(performer, performer, null)],
            tag is null ? [] : [tag],
            monitored,
            HasFile: false,
            InstanceSceneId: 0);

    // The source that does read a cover, named by the cases about the cover fill.
    private sealed class CoverReadingCatalogue : RecordingCatalogue, IReadsSceneCover
    {
        public Task<string?> ReadSceneCoverAsync(string providerSceneId, CancellationToken ct)
        {
            CoverReads.Add(providerSceneId);
            return Task.FromResult(Cover(providerSceneId));
        }
    }

    private static RecordingWhisparrClient InstanceListing(IReadOnlyList<WhisparrCatalogueScene> scenes)
        => new RecordingWhisparrClient()
            .Listing(ListedEntity, scenes)
            .Answering(
                nameof(IWhisparrClient.ReadStudioAsync),
                RecordingWhisparrClient.Json(200, """{"id":4,"monitored":true}"""));

    private static int CatalogueReads(RecordingWhisparrClient instance)
        => instance.Verbs.Count(verb => verb == nameof(IWhisparrClient.ReadEntityCatalogueAsync));

    // Reads no cover, which is what a source holding none looks like to the planner. The variant
    // below is the one that does.
    private class RecordingCatalogue : IProviderCatalogue
    {
        public int SizeReads { get; private set; }

        // Null is the default because it is what a source states nothing with, so a case wanting a
        // figure has to supply one.
        public int? Counted { get; init; }

        public ProviderCatalogueRequest? SizeRequest { get; private set; }

        public Func<string, string?> Address { get; init; } = _ => null;

        public string ProviderName { get; init; } = "StashDB";

        public Func<string, string?> Cover { get; init; } = _ => null;

        public List<string> CoverReads { get; } = [];

        public string? SceneAddress(string providerSceneId) => Address(providerSceneId);

        public Task<int?> ReadCatalogueSizeAsync(
            ProviderCatalogueRequest request, CancellationToken ct)
        {
            SizeReads++;
            SizeRequest = request;
            return Task.FromResult(Counted);
        }

        public Task<ProviderIdentityLookup> LookUpByNameAsync(
            WhisparrEntityKind kind,
            string name,
            IReadOnlyList<string> aliases,
            CancellationToken ct)
            => Task.FromResult(ProviderIdentityLookup.Unmatched);
    }
}
