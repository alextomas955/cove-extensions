using System.Globalization;
using System.Text.Json;
using System.Text.Json.Nodes;
using Cove.Core.Auth;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Logging.Abstractions;
using WhisparrSync.Connection;
using WhisparrSync.Contracts;
using WhisparrSync.Import;
using WhisparrSync.Options;
using WhisparrSync.Providers;
using WhisparrSync.Renaming;
using WhisparrSync.Tests.TestSupport;
using WhisparrSync.Whisparr;

namespace WhisparrSync.Tests.Import;

// Every instance under test has a past. Against an empty one the assertions below would all hold
// with the walk deleted.
public sealed class BackstopPassTests
{
    private const string Address = "http://whisparr:6969";
    private const string MovedAddress = "http://whisparr-elsewhere:6969";
    private const string ApiKey = "0e2e0e2e0e2e0e2e0e2e0e2e0e2e0e2e";
    private const string ImportedPath = "/whisparr-media/scene.mp4";
    private const int ImportRefusedEventId = 2103;
    private const int BackstopPassHeldEventId = 2150;
    private const int BackstopPassRefusedEventId = 2107;
    private const int MetadataSourceReadContainedEventId = 2137;
    private const int BackstopPassReadAgainEventId = 2151;

    private const string SceneIdentifier = "4b1c3e2a-9d8f-4e6b-a1c2-3d4e5f607182";

    private const int NewestRecordId = 1000;

    private static readonly DateTimeOffset Noon = new(2026, 8, 30, 12, 0, 0, TimeSpan.Zero);

    // The instance holds records the pass could have imported, so the mark advancing is what tells
    // "imported nothing" from "read nothing".
    [Fact]
    public async Task TheFirstPassRecordsWhereHistoryEndsAndImportsNothing()
    {
        using var pass = new Pass(mark: null);
        pass.Answering(Page(Descending(3)));

        var result = await pass.RunAsync();

        Assert.Equal(BackstopPassOutcome.FirstConnect, result.Outcome);
        Assert.Empty(pass.Library.Imported);
        Assert.Equal(Noon, (await pass.StoredAsync()).Connection?.BackstopWatermarkUtc);
        Assert.Equal([1], pass.Client.Histories.Select(call => call.Page));
    }

    // Without a mark written here, every later pass would be another first connect and the backstop
    // would never import anything.
    [Fact]
    public async Task AFirstPassOverAnEmptyHistoryStillWritesAMark()
    {
        using var pass = new Pass(mark: null);
        pass.Answering(Page([]));

        await pass.RunAsync();

        Assert.Equal(Pass.Now, (await pass.StoredAsync()).Connection?.BackstopWatermarkUtc);
    }

    // Five pages exist and the mark sits inside the third. A walk that read to the end would ask for
    // all five, and the records past the mark are already imported.
    [Fact]
    public async Task TheWalkStopsAtThePageHoldingTheMark()
    {
        using var pass = new Pass(mark: Noon.AddMinutes(-125));
        pass.Answering(FullPage(0), FullPage(1), FullPage(2), FullPage(3), FullPage(4));

        await pass.RunAsync();

        Assert.Equal([1, 2, 3], pass.Client.Histories.Select(call => call.Page));
        Assert.Equal((2 * BackstopPass.PageSize) + 26, pass.Library.Imported.Count);
    }

    [Fact]
    public async Task TheMarkMovesToTheNewestRecordTheWalkSaw()
    {
        using var pass = new Pass(mark: Noon.AddMinutes(-2));
        pass.Answering(Page(Descending(3)));

        var result = await pass.RunAsync();

        Assert.Equal(Noon, result.Watermark);
        Assert.Equal(Noon, (await pass.StoredAsync()).Connection?.BackstopWatermarkUtc);
    }

    // A connecting save sets the mark at the save, so history from before the connection is all
    // older than it. Writing that history's newest date back would let the next pass take records
    // from before Cove connected.
    [Theory]
    [InlineData(0)]
    [InlineData(3)]
    public async Task APassOverNoHistoryAfterTheMarkLeavesTheMarkWhereItWas(int olderRecords)
    {
        var mark = Noon.AddMinutes(30);
        using var pass = new Pass(mark);
        pass.Answering(Page(Descending(olderRecords)));

        await pass.RunAsync();

        Assert.Empty(pass.Library.Imported);
        Assert.Equal(mark, (await pass.StoredAsync()).Connection?.BackstopWatermarkUtc);
    }

    // A save that moves the address starts a new instance's history at the save. Writing the instant
    // read from the old instance onto the new record would put every older record out of reach, with
    // nothing observable happening.
    [Fact]
    public async Task APassWhoseAddressMovedUnderItDoesNotMarkTheNewInstance()
    {
        using var pass = new Pass(mark: Noon.AddMinutes(-5));
        pass.Answering(Page(Descending(3)));
        pass.SavingDuringTheWalk(Aiming(MovedAddress));

        var result = await pass.RunAsync();

        var stored = await pass.StoredAsync();
        Assert.Equal(Noon, result.Watermark);
        Assert.Equal(Pass.Now, stored.Connection?.BackstopWatermarkUtc);
    }

    // A connection this reader has just configured has a record holding nothing, and on an upgrade
    // it may have no record at all. The first pass has to leave a mark either way: a pass that could
    // not write one would be a first connect again on the next run, and every run after it.
    [Fact]
    public async Task AFirstPassWithNoStoredConnectionRecordStillLeavesTheMark()
    {
        using var pass = new Pass(mark: null);
        pass.WithoutTheStoredRecord();
        pass.Answering(Page(Descending(3)));

        var result = await pass.RunAsync();

        Assert.Equal(BackstopPassOutcome.FirstConnect, result.Outcome);
        Assert.NotNull((await pass.StoredAsync()).Connection?.BackstopWatermarkUtc);
    }

    // The address is stored once, in the row an outbound request is built from, so a mark that is
    // present belongs to the instance that row names: a save that moves the address clears the
    // record the mark sits in. The ordinary shape, and a pass that read every walk as a move would
    // never advance.
    [Fact]
    public async Task ARowNamingTheStoredAddressWalksFromTheStoredMark()
    {
        using var pass = new Pass(mark: Noon.AddMinutes(-5), rowAddress: Address);
        pass.Answering(Page(Descending(3)));

        var result = await pass.RunAsync();

        Assert.Equal(BackstopPassOutcome.Walked, result.Outcome);
        Assert.Equal(3, pass.Library.Imported.Count);
        Assert.Equal(Noon, (await pass.StoredAsync()).Connection?.BackstopWatermarkUtc);
    }

    // Control for the moved-address case above: a refusal keyed on a write having met the pass,
    // rather than on the instance having changed, would satisfy it and stop the backstop advancing
    // at all.
    [Fact]
    public async Task APassWhoseAddressStayedRecordsItsMarkThroughACompetingSave()
    {
        using var pass = new Pass(mark: Noon.AddMinutes(-5));
        pass.Answering(Page(Descending(3)));
        pass.SavingDuringTheWalk(Aiming(Address) with { UpgradeBehavior = UpgradeBehavior.Replace });

        await pass.RunAsync();

        var stored = await pass.StoredAsync();
        Assert.Equal(UpgradeBehavior.Replace, stored.UpgradeBehavior);
        Assert.Equal(Noon, stored.Connection?.BackstopWatermarkUtc);
    }

    // The host's enqueue deduplicates nothing and defaults to exclusive, so one scan per record would
    // serialise three library scans behind each other.
    [Fact]
    public async Task APassThatImportedThreeFilesStartsOneScanCoveringAllThree()
    {
        using var pass = new Pass(mark: Noon.AddMinutes(-5));
        pass.Answering(PageOfDistinctPaths(3));

        await pass.RunAsync();

        Assert.Equal(3, pass.Library.Imported.Count);
        Assert.Equal(
            pass.Library.Imported.Select(import => import.Path).Order(),
            Assert.Single(pass.Library.Scans).Order());
    }

    // The scan reads where the files are when it starts, so it waits for the renames the pass caused.
    [Fact]
    public async Task WithRenamerActiveAPassLeavesTheScanToTheQuietPeriod()
    {
        using var pass = new Pass(mark: Noon.AddMinutes(-5)) { RenamerIsActive = true };
        pass.Answering(Page([]));
        await pass.FollowUp.NoteImportedAsync(
            pass.Library.Adds("/data/scene.mp4"), pass.Library, TestContext.Current.CancellationToken);

        await pass.RunAsync();

        Assert.Empty(pass.Library.Scans);
        await pass.FollowUp.FlushAsync(pass.Library, TestContext.Current.CancellationToken);
        Assert.Single(pass.Library.Scans);
    }

    // The record at the mark is read again by every pass. A scan for it each time would keep an
    // exclusive job in Cove's queue for as long as nothing newer arrives.
    [Fact]
    public async Task ALaterPassOverTheSameNewestRecordStartsNoSecondScan()
    {
        using var pass = new Pass(mark: Noon.AddMinutes(-5));
        pass.Answering(PageOf([Record(Noon, id: NewestRecordId)]));
        await pass.RunAsync();
        pass.Library.Holds("/data/scene.mp4", 1);

        await pass.RunAsync();

        Assert.Equal(2, pass.Client.Histories.Count);
        Assert.Single(pass.Library.Scans);
    }

    [Fact]
    public async Task ALaterPassOverTheSameNewestRecordDoesNotListItsFileAgainAfterADismiss()
    {
        using var pass = new Pass(mark: Noon.AddMinutes(-5));
        pass.Answering(PageOf([Record(Noon, id: NewestRecordId)]));
        pass.Paths.Absent.Add("/data/scene.mp4");
        await pass.RunAsync();
        Assert.Single((await pass.StoredAsync()).InstanceSettings.ImportRefusals);
        await pass.DismissAsync();

        await pass.RunAsync();

        Assert.Empty((await pass.StoredAsync()).InstanceSettings.ImportRefusals);
    }

    [Fact]
    public async Task ALaterPassOverAFileThatIsStillListedGivesItTheReasonFoundThen()
    {
        using var pass = new Pass(mark: Noon.AddMinutes(-5));
        pass.Answering(PageOf([Record(Noon, id: NewestRecordId)]));
        pass.Paths.Absent.Add("/data/scene.mp4");
        await pass.RunAsync();
        pass.Roots = InstanceRoots.Of("/whisparr-elsewhere");

        await pass.RunAsync();

        var line = Assert.Single((await pass.StoredAsync()).InstanceSettings.ImportRefusals);
        Assert.Equal(1, line.CountSinceLastSuccess);
        Assert.Equal(
            ImportRefusalCause.OutsideWhisparrRootFolders, Assert.Single(line.NewestPaths).Cause);
    }

    // Whisparr dates its history to the second, so a file can arrive under the mark's own date after
    // the pass that set the mark.
    [Fact]
    public async Task AFileRecordedInTheMarksOwnSecondAfterThePassIsListed()
    {
        var read = Record(Noon, PathOf(1), id: 1);
        using var pass = new Pass(mark: Noon.AddMinutes(-5));
        pass.Answering(PageOf([read]), PageOf([Record(Noon, PathOf(2), id: 2), read.DeepClone().AsObject()]));
        pass.Paths.Absent.UnionWith([LibraryPathOf(1), LibraryPathOf(2)]);
        await pass.RunAsync();
        await pass.DismissAsync();

        await pass.RunAsync();

        Assert.Equal(
            [PathOf(2)],
            Assert.Single((await pass.StoredAsync()).InstanceSettings.ImportRefusals)
                .NewestPaths.Select(entry => entry.Path));
    }

    // The first pass marks the newest record without importing it.
    [Fact]
    public async Task TheRecordAFirstPassMarkedIsListedWhenTheNextPassCannotImportIt()
    {
        using var pass = new Pass(mark: null);
        pass.Answering(PageOf([Record(Noon, id: NewestRecordId)]));
        pass.Paths.Absent.Add("/data/scene.mp4");
        await pass.RunAsync();
        Assert.Empty((await pass.StoredAsync()).InstanceSettings.ImportRefusals);

        await pass.RunAsync();

        Assert.Single((await pass.StoredAsync()).InstanceSettings.ImportRefusals);
    }

    // A success clears the refusals listed for its root. The record at the mark is the oldest of the
    // three and is already in the library, so it says nothing about the two that came after it.
    [Fact]
    public async Task FilesThatDidNotArriveStayListedPastAnOlderFileThatIsInTheLibrary()
    {
        using var pass = new Pass(mark: Noon.AddMinutes(-2));
        pass.Answering(PageOfDistinctPaths(3));
        pass.Paths.Absent.UnionWith(["/data/scene0.mp4", "/data/scene1.mp4"]);
        pass.Library.Holds("/data/scene2.mp4", 1);

        await pass.RunAsync();

        Assert.Equal(
            [PathOf(0), PathOf(1)],
            Assert.Single((await pass.StoredAsync()).InstanceSettings.ImportRefusals)
                .NewestPaths.Select(entry => entry.Path));
    }

    // Whisparr answers its newest history first, so the older page is read after the file was refused.
    [Fact]
    public async Task AFileThatDidNotArriveStaysListedPastAnOlderPageWhoseFilesDid()
    {
        using var pass = new Pass(mark: Noon.AddMinutes(-BackstopPass.PageSize));
        pass.Answering(
            PageOfDistinctPaths(BackstopPass.PageSize),
            PageOf([Record(Noon.AddMinutes(-BackstopPass.PageSize), PathOf(BackstopPass.PageSize))]));
        pass.Paths.Absent.Add("/data/scene0.mp4");

        await pass.RunAsync();

        Assert.Equal(BackstopPass.PageSize, pass.Library.Imported.Count);
        Assert.Equal(
            [PathOf(0)],
            Assert.Single((await pass.StoredAsync()).InstanceSettings.ImportRefusals)
                .NewestPaths.Select(entry => entry.Path));
    }

    // An answer nobody got says nothing about the files, so moving the mark would skip them for good.
    [Fact]
    public async Task APassThatCannotReadTheRootFoldersKeepsTheMarkAndTheNextTakesTheFilesIn()
    {
        var mark = Noon.AddMinutes(-5);
        var unreachable = new RecordingWhisparrClient();
        unreachable.Unreachable.Add(nameof(IWhisparrClient.ReadRootFoldersAsync));
        using var pass = new Pass(mark) { Roots = InstanceRoots.ReadFrom(unreachable) };
        pass.Answering(PageOfDistinctPaths(3), PageOfDistinctPaths(3));

        var first = await pass.RunAsync();

        Assert.Equal(BackstopPassOutcome.RefusedUnreachable, first.Outcome);
        Assert.Equal(mark, (await pass.StoredAsync()).Connection?.BackstopWatermarkUtc);

        pass.Roots = InstanceRoots.Of("/whisparr-media");
        await pass.RunAsync();

        Assert.Equal(3, pass.Library.Imported.Count);
        Assert.Empty((await pass.StoredAsync()).InstanceSettings.ImportRefusals);
    }

    // Control for the test above: without it, a pass that started a scan on every run would satisfy the
    // same "exactly one scan" assertion.
    [Fact]
    public async Task APassThatImportedNothingStartsNoScan()
    {
        using var pass = new Pass(mark: Noon.AddMinutes(-30));
        pass.Answering(Page([]));

        await pass.RunAsync();

        Assert.Empty(pass.Library.Scans);
    }

    // This is what lets an arrival through this channel re-point onto the item a webhook arrival for
    // the same scene would have found.
    [Fact]
    public async Task ARecordNamingASceneReachesTheCoreCarryingItsIdentifier()
    {
        // The record embeds the movie it imported, whose foreign id is the identifier in the source
        // the instance reads.
        var record = Record(Noon);
        record["movie"] = new JsonObject { ["foreignId"] = SceneIdentifier };
        using var pass = new Pass(mark: Noon.AddMinutes(-5));
        pass.Answering(PageOf([record]));

        await pass.RunAsync();

        Assert.Single(pass.Library.Imported);
        Assert.Equal(SceneIdentifier, Assert.Single(pass.Library.Stamped).RemoteId);
    }

    // A file imported while Cove has no metadata server would keep the scene bare for good, so the
    // pass takes nothing and leaves the mark where the records it held still lie ahead of it.
    [Fact]
    public async Task WithNoMetadataServerEachPassImportsNothingKeepsTheMarkAndOnlyTheFirstLogsAtInformation()
    {
        var mark = Noon.AddMinutes(-5);
        using var pass = new Pass(mark) { Providers = new ProviderEndpointPort(null) };
        pass.Answering(Page(Descending(3)), Page(Descending(3)));

        var first = await pass.RunAsync();
        var second = await pass.RunAsync();

        Assert.Equal(
            [BackstopPassOutcome.HeldForMetadataServer, BackstopPassOutcome.HeldForMetadataServer],
            [first.Outcome, second.Outcome]);
        Assert.Empty(pass.Library.Imported);
        Assert.Empty(pass.Library.Stamped);
        Assert.Equal(mark, (await pass.StoredAsync()).Connection?.BackstopWatermarkUtc);
        Assert.Equal(
            [(LogLevel.Information, BackstopPassHeldEventId), (LogLevel.Debug, BackstopPassHeldEventId)],
            pass.Log.Entries.Select(entry => (entry.Level, entry.EventId)));
    }

    [Fact]
    public async Task ThePassAfterTheServerIsAddedTakesTheHeldRecordsInWithTheirDetails()
    {
        var mark = Noon.AddMinutes(-5);
        using var pass = new Pass(mark) { Providers = new ProviderEndpointPort(null) };
        pass.Answering(PageOf([NamingTheScene()]), PageOf([NamingTheScene()]));
        await pass.RunAsync();

        pass.Providers = TestProviderCatalogues.EverySource();
        var result = await pass.RunAsync();

        Assert.Equal(BackstopPassOutcome.Walked, result.Outcome);
        Assert.Single(pass.Library.Imported);
        Assert.Equal(SceneIdentifier, Assert.Single(pass.Library.Enriched).RemoteId);
        Assert.Equal(Noon, (await pass.StoredAsync()).Connection?.BackstopWatermarkUtc);

        static JsonObject NamingTheScene()
        {
            var record = Record(Noon);
            record["movie"] = new JsonObject { ["foreignId"] = SceneIdentifier };
            return record;
        }
    }

    // A record from before saves set the mark has none. Its first pass imports nothing either way,
    // so a missing server does not stop it recording where history ends.
    [Fact]
    public async Task WithNoMetadataServerTheFirstPassStillRecordsWhereHistoryEnds()
    {
        using var pass = new Pass(mark: null) { Providers = new ProviderEndpointPort(null) };
        pass.Answering(Page(Descending(3)));

        var result = await pass.RunAsync();

        Assert.Equal(BackstopPassOutcome.FirstConnect, result.Outcome);
        Assert.Equal(Noon, (await pass.StoredAsync()).Connection?.BackstopWatermarkUtc);
    }

    // Every record is identified in the source the instance reads, so a pass that could not learn it
    // would import every record under no identifier. It reads no history and the mark stays put.
    [Fact]
    public async Task AnInstanceNamingNoSourceIsReadForNoHistoryAndKeepsTheMark()
    {
        var mark = Noon.AddMinutes(-5);
        using var pass = new Pass(mark);
        pass.Client.Answering(
            nameof(IWhisparrClient.ReadMetadataSourceAsync),
            RecordingWhisparrClient.Json(200, """{"sceneMetadataSource":"somewhereElse"}"""));
        pass.Answering(Page(Descending(3)));

        var result = await pass.RunAsync();

        Assert.Equal(BackstopPassOutcome.RefusedUnreachable, result.Outcome);
        Assert.Empty(pass.Client.Histories);
        Assert.Equal(mark, (await pass.StoredAsync()).Connection?.BackstopWatermarkUtc);
    }

    // Control for the case above: a file an instance never matched is still one to register.
    [Fact]
    public async Task ARecordNamingNoSceneStillReachesTheCore()
    {
        using var pass = new Pass(mark: Noon.AddMinutes(-5));
        pass.Answering(Page(Descending(1)));

        await pass.RunAsync();

        Assert.Single(pass.Library.Imported);
        Assert.Empty(pass.Library.Stamped);
    }

    [Fact]
    public async Task TwoRecordsSharingOneInstantAreBothProjected()
    {
        using var pass = new Pass(mark: Noon.AddMinutes(-1));
        pass.Answering(Page([Noon, Noon]));

        await pass.RunAsync();

        Assert.Equal(2, pass.Library.Imported.Count);
    }

    // Importing from an order the walk does not understand is how a bulk replay starts, so the pass
    // refuses and keeps its place rather than reading on.
    [Fact]
    public async Task AnAscendingPageRefusesThePassAndImportsNothing()
    {
        var mark = Noon.AddMinutes(-30);
        using var pass = new Pass(mark);
        pass.Answering(Page([Noon.AddMinutes(-5), Noon]));

        var result = await pass.RunAsync();

        Assert.Equal(BackstopPassOutcome.RefusedPageOrder, result.Outcome);
        Assert.Empty(pass.Library.Imported);
        Assert.Null(result.Watermark);
        Assert.Equal(mark, (await pass.StoredAsync()).Connection?.BackstopWatermarkUtc);
    }

    // The order is read across the page boundary as well as within a page, so a second page starting
    // newer than the first one ended is the same refusal as a page that ascends.
    [Fact]
    public async Task ARouteThatDoesNotPageRefusesRatherThanWalkingForever()
    {
        using var pass = new Pass(mark: Noon.AddYears(-1));
        pass.Answering(FullPage(0));

        var result = await pass.RunAsync();

        Assert.Equal(BackstopPassOutcome.RefusedPageOrder, result.Outcome);
        Assert.Equal(2, pass.Client.Histories.Count);
    }

    // A repeated page starts newer than the previous one ended unless every record carries the same
    // instant, so this shape is the only one the across-page order check passes. These records
    // carry no id, so the repeat is read off the shared range. The read count is bounded, so a rule
    // that stops terminating raises rather than running until the suite dies.
    [Fact]
    public async Task ARouteAnsweringOnePageOfOneInstantRefusesRatherThanWalkingForever()
    {
        var mark = Noon.AddYears(-1);
        using var pass = new Pass(mark, requestBudget: 8);
        pass.Answering(Page(Enumerable.Repeat(Noon, BackstopPass.PageSize)));

        var result = await pass.RunAsync();

        Assert.Equal(BackstopPassOutcome.RefusedPageOrder, result.Outcome);
        Assert.Equal(2, pass.Client.Histories.Count);
        Assert.Equal(mark, (await pass.StoredAsync()).Connection?.BackstopWatermarkUtc);
    }

    // The same page answered again is the one shape a walk cannot read its way out of, and the records
    // past it are only reachable through a route that will not serve them.
    [Fact]
    public async Task ARouteAnsweringOnePageOfIdentifiedRecordsRefusesRatherThanWalkingForever()
    {
        var mark = Noon.AddYears(-1);
        using var pass = new Pass(mark, requestBudget: 8);
        pass.Answering(PageOf(AtOneInstant(NewestRecordId, BackstopPass.PageSize)));

        var result = await pass.RunAsync();

        Assert.Equal(BackstopPassOutcome.RefusedPageOrder, result.Outcome);
        Assert.Equal(2, pass.Client.Histories.Count);
        Assert.Equal(mark, (await pass.StoredAsync()).Connection?.BackstopWatermarkUtc);
    }

    // The route is offset-paged, so records arriving mid-walk push the window back and the next page
    // begins inside the one already read. A long catch-up while the instance is still importing is
    // exactly when the pass has to keep going.
    [Fact]
    public async Task RecordsAddedAtTheHeadDuringTheWalkDoNotRefuseThePass()
    {
        using var pass = new Pass(mark: Noon.AddMinutes(-60));
        pass.Answering(
            PageOf(History(0, BackstopPass.PageSize)),
            PageOf(History(BackstopPass.PageSize - 3, BackstopPass.PageSize)));

        var result = await pass.RunAsync();

        Assert.Equal(BackstopPassOutcome.Walked, result.Outcome);
        Assert.Equal(Noon, (await pass.StoredAsync()).Connection?.BackstopWatermarkUtc);
        Assert.Equal(
            [.. Enumerable.Range(0, 61).Select(offset => LibraryPathOf(NewestRecordId - offset)).Order()],
            pass.Library.Imported.Select(import => import.Path).Order());
    }

    // A bulk import of more than one page of records at one instant produces two pages with the same
    // newest and oldest instant and no record in common, which is a continuing run rather than a page
    // answered twice.
    [Fact]
    public async Task ATieRunSpanningAPageBoundaryIsWalkedThrough()
    {
        using var pass = new Pass(mark: Noon.AddYears(-1), requestBudget: 8);
        pass.Answering(
            PageOf(AtOneInstant(NewestRecordId, BackstopPass.PageSize)),
            PageOf(AtOneInstant(NewestRecordId - BackstopPass.PageSize, BackstopPass.PageSize)),
            Page([]));

        var result = await pass.RunAsync();

        Assert.Equal(BackstopPassOutcome.Walked, result.Outcome);
        Assert.Equal(2 * BackstopPass.PageSize, pass.Library.Imported.Count);
    }

    [Theory]
    [InlineData("not json at all")]
    [InlineData("[]")]
    public async Task AnAnswerThatIsNotAPageRefusesThePass(string body)
    {
        using var pass = new Pass(mark: Noon.AddMinutes(-30));
        pass.Answering(RecordingWhisparrClient.Json(200, body));

        var result = await pass.RunAsync();

        Assert.Equal(BackstopPassOutcome.RefusedUnreadableAnswer, result.Outcome);
        Assert.Empty(pass.Library.Imported);
    }

    // The mark means history up to here has been read, so a record that could not be taken is not a
    // page that was not read. A walk ending in the throw would leave the mark where it was, and
    // every later pass would fail on the same record for ever. Asserted on the stored mark, not a
    // call count: a write that ran and wrote nothing would satisfy a count.
    [Fact]
    public async Task ARecordWhoseIngestThrowsDoesNotAbortTheWalkOrFreezeTheMark()
    {
        var mark = Noon.AddMinutes(-5);
        using var pass = new Pass(mark);
        pass.Answering(PageOfDistinctPaths(3));
        pass.Paths.ThrowFor("/data/scene1.mp4", new InvalidOperationException());

        var result = await pass.RunAsync();

        Assert.Equal(BackstopPassOutcome.Walked, result.Outcome);
        Assert.Equal(
            ["/data/scene0.mp4", "/data/scene2.mp4"],
            pass.Library.Imported.Select(import => import.Path).Order());
        Assert.Equal(1, result.Contained);
        Assert.Equal(Noon, result.Watermark);
        Assert.Equal(Noon, (await pass.StoredAsync()).Connection?.BackstopWatermarkUtc);
    }

    // The pages were read either way, which is what the mark records; leaving it behind would make
    // the next pass re-read the records that already failed. The stored count is asserted with it,
    // because without it the aggregate reports a pass that reached the instance and found nothing to
    // take.
    [Fact]
    public async Task AWalkWhoseEveryRecordFailedStillAdvancesTheMark()
    {
        using var pass = new Pass(mark: Noon.AddMinutes(-5));
        pass.Answering(PageOfDistinctPaths(3));
        pass.Paths.ThrowForEverything(new FileNotFoundException());

        var result = await pass.RunAsync();

        Assert.Equal(BackstopPassOutcome.Walked, result.Outcome);
        Assert.Equal(3, result.Contained);
        var stored = await pass.StoredAsync();
        Assert.Equal(Noon, stored.Connection?.BackstopWatermarkUtc);
        Assert.Equal(3, stored.ImportHealth.RecordsContained);
        Assert.Empty(pass.Library.Scans);
    }

    // Control for the case above. A fold writing the count whatever the walk contained satisfies that
    // one, and every clean pass then reads as one that skipped records.
    [Fact]
    public async Task AWalkThatTookEveryRecordRecordsNoContainment()
    {
        using var pass = new Pass(mark: Noon.AddMinutes(-5));
        pass.Answering(PageOfDistinctPaths(3));

        var result = await pass.RunAsync();

        Assert.Equal(3, pass.Library.Imported.Count);
        Assert.Equal(0, result.Contained);
        Assert.Equal(0, (await pass.StoredAsync()).ImportHealth.RecordsContained);
    }

    // Every counted record is one the mark has already moved past, so no later pass has anything to
    // clear and a total that reset would report the backlog as smaller than it is.
    [Fact]
    public async Task TheContainmentTotalCarriesAcrossPasses()
    {
        using var pass = new Pass(mark: Noon.AddMinutes(-5));
        pass.Answering(PageOfDistinctPaths(3), Page([Noon.AddMinutes(2), Noon.AddMinutes(1)]));
        pass.Paths.ThrowForEverything(new FileNotFoundException());

        var first = await pass.RunAsync();
        var second = await pass.RunAsync();

        Assert.Equal(3, first.Contained);
        Assert.Equal(2, second.Contained);
        Assert.Equal(5, (await pass.StoredAsync()).ImportHealth.RecordsContained);
    }

    [Fact]
    public async Task ARecordThatKeepsFailingAtTheMarkIsCountedOnce()
    {
        using var pass = new Pass(mark: Noon.AddMinutes(-5));
        pass.Answering(PageOf([Record(Noon, id: NewestRecordId)]));
        pass.Paths.ThrowForEverything(new FileNotFoundException());

        var first = await pass.RunAsync();
        var second = await pass.RunAsync();

        Assert.Equal(1, first.Contained);
        Assert.Equal(0, second.Contained);
        Assert.Equal(1, (await pass.StoredAsync()).ImportHealth.RecordsContained);
    }

    // Logged as the webhook logs the same shape: a record this product handles and could not read
    // is a refusal, which a reader has to be able to tell apart from an event nothing handles.
    [Fact]
    public async Task ARecordWithNoReadablePathIsPassedOverAndLoggedAsRefused()
    {
        using var pass = new Pass(mark: Noon.AddMinutes(-1));
        pass.Answering(Page([Noon], path: null));

        var result = await pass.RunAsync();

        Assert.Equal(BackstopPassOutcome.Walked, result.Outcome);
        Assert.Empty(pass.Library.Imported);
        Assert.Single(pass.Log.Entries, entry => entry.EventId == ImportRefusedEventId);
    }

    [Theory]
    [InlineData(nameof(IWhisparrClient.ReadMetadataSourceAsync))]
    [InlineData(nameof(IWhisparrClient.ReadHistoryAsync))]
    public async Task AKeyTheInstanceTurnsDownRefusesThePassAsARejectedKey(string verb)
    {
        var mark = Noon.AddMinutes(-5);
        using var pass = new Pass(mark);
        pass.Answering(Page(Descending(3)));
        pass.Client.Answering(verb, RecordingWhisparrClient.Json(401, ""));

        var result = await pass.RunAsync();

        Assert.Equal(BackstopPassOutcome.RefusedKeyRejected, result.Outcome);
        Assert.Equal(mark, (await pass.StoredAsync()).Connection?.BackstopWatermarkUtc);
    }

    // The interval is minutes long and an instance can stay down for days, so a refusal is a warning
    // when it starts and debug while it repeats. Every pass still logs one line for what it swallowed.
    [Fact]
    public async Task ARepeatedRefusalWarnsOnceAndTheFirstPassThatReadsAgainSaysSo()
    {
        using var pass = new Pass(Noon.AddMinutes(-5));
        pass.Answering(Page(Descending(3)));
        pass.Client.Unreachable.Add(nameof(IWhisparrClient.ReadMetadataSourceAsync));

        await pass.RunAsync();
        await pass.RunAsync();
        pass.Client.Unreachable.Clear();
        var readAgain = await pass.RunAsync();
        await pass.RunAsync();
        pass.Client.Unreachable.Add(nameof(IWhisparrClient.ReadHistoryAsync));
        await pass.RunAsync();

        Assert.Equal(BackstopPassOutcome.Walked, readAgain.Outcome);
        Assert.Equal(
            [LogLevel.Warning, LogLevel.Debug],
            pass.SourceLog.Entries.Where(entry => entry.EventId == MetadataSourceReadContainedEventId)
                .Select(entry => entry.Level));
        Assert.Equal(
            [LogLevel.Warning, LogLevel.Debug, LogLevel.Warning],
            pass.Log.Entries.Where(entry => entry.EventId == BackstopPassRefusedEventId)
                .Select(entry => entry.Level));
        Assert.Single(pass.Log.Entries, entry => entry.EventId == BackstopPassReadAgainEventId);
    }

    // A connection cleared and set again is a new start, so the same refusal at the same host warns
    // again rather than staying at debug.
    [Fact]
    public async Task ARefusalAfterTheKeyWasClearedAndSetAgainWarnsAgain()
    {
        using var pass = new Pass(Noon.AddMinutes(-5));
        pass.Client.Unreachable.Add(nameof(IWhisparrClient.ReadHistoryAsync));

        await pass.RunAsync();
        await pass.SavingAsync(Keyed(KeyWriteSignal.Clear, null));
        var cleared = await pass.RunAsync();
        await pass.SavingAsync(Keyed(KeyWriteSignal.Replace, ApiKey));
        await pass.RunAsync();

        Assert.Equal(BackstopPassOutcome.NotConfigured, cleared.Outcome);
        Assert.Equal(
            [LogLevel.Warning, LogLevel.Warning],
            pass.Log.Entries.Where(entry => entry.EventId == BackstopPassRefusedEventId)
                .Select(entry => entry.Level));
    }

    [Fact]
    public async Task AnUnconfiguredConnectionMakesNoRequest()
    {
        using var pass = new Pass(mark: null, address: "");

        var result = await pass.RunAsync();

        Assert.Equal(BackstopPassOutcome.NotConfigured, result.Outcome);
        Assert.Empty(pass.Client.Verbs);
    }

    // Asserted as the set of verbs the pass did use rather than as a list of the ones it avoided: a verb
    // added to the seam and then called here is a failure rather than an omission from a list.
    [Fact]
    public async Task TheWholePassMakesOnlyTheSourceReadAndHistoryReads()
    {
        using var pass = new Pass(mark: Noon.AddMinutes(-125));
        pass.Answering(FullPage(0), FullPage(1), FullPage(2));

        await pass.RunAsync();

        Assert.Equal(nameof(IWhisparrClient.ReadMetadataSourceAsync), pass.Client.Verbs[0]);
        Assert.Equal(
            [
                nameof(IWhisparrClient.ReadHistoryAsync),
                nameof(IWhisparrClient.ReadHistoryAsync),
                nameof(IWhisparrClient.ReadHistoryAsync),
            ],
            pass.Client.Verbs.Skip(1));
    }

    // The walk may be linear in time. What it hands back must not be.
    [Fact]
    public async Task AThousandRecordsLeaveAnAnswerOfTheSameSizeAsThree()
    {
        var pages = new WhisparrResponse[21];
        for (var page = 0; page < 20; page++)
        {
            pages[page] = FullPage(page);
        }

        pages[20] = Page([]);

        using var many = new Pass(mark: Noon.AddYears(-1));
        many.Answering(pages);
        var overAThousand = await many.RunAsync();

        using var few = new Pass(mark: Noon.AddYears(-1));
        few.Answering(Page(Descending(3)));
        var overThree = await few.RunAsync();

        Assert.Equal(20 * BackstopPass.PageSize, many.Library.Imported.Count);
        Assert.Equal(3, few.Library.Imported.Count);
        Assert.Equal(Serialized(overThree), Serialized(overAThousand));
    }

    // A record's own ToString renders a collection member as its type name, which is the same length
    // whatever the member holds, so a result that accumulated the library would render at the size of
    // one that accumulated nothing.
    private static string Serialized(BackstopPassResult result) => JsonSerializer.Serialize(result);

    private static WhisparrSyncSettingsSaveRequest Aiming(string address)
        => new(new WhisparrSyncConnectionSaveRequest(address, KeyWriteSignal.Keep, null));

    private static WhisparrSyncSettingsSaveRequest Keyed(KeyWriteSignal signal, string? key)
        => new(new WhisparrSyncConnectionSaveRequest(Address, signal, key));

    private static DateTimeOffset[] Descending(int count)
        => [.. Enumerable.Range(0, count).Select(index => Noon.AddMinutes(-index))];

    // One record per minute with ids descending alongside the instants, so a page read after records
    // arrived at the head is the same run read from a later offset.
    private static JsonObject[] History(int from, int count)
        => [.. Enumerable
            .Range(from, count)
            .Select(offset => Record(
                Noon.AddMinutes(-offset), PathOf(NewestRecordId - offset), NewestRecordId - offset))];

    private static JsonObject[] AtOneInstant(int firstId, int count)
        => [.. Enumerable.Range(0, count).Select(index => Record(Noon, PathOf(firstId - index), firstId - index))];

    private static string PathOf(int id)
        => string.Create(CultureInfo.InvariantCulture, $"/whisparr-media/scene{id}.mp4");

    private static string LibraryPathOf(int id)
        => string.Create(CultureInfo.InvariantCulture, $"/data/scene{id}.mp4");

    private static WhisparrResponse FullPage(int page)
        => Page(
            Enumerable
                .Range(page * BackstopPass.PageSize, BackstopPass.PageSize)
                .Select(index => Noon.AddMinutes(-index)));

    private static WhisparrResponse PageOfDistinctPaths(int count)
        => PageOf(Enumerable.Range(0, count).Select(index => Record(Noon.AddMinutes(-index), PathOf(index))));

    private static WhisparrResponse Page(IEnumerable<DateTimeOffset> instants, string? path = ImportedPath)
        => PageOf(instants.Select(instant => Record(instant, path)));

    private static WhisparrResponse PageOf(IEnumerable<JsonObject> records)
        => RecordingWhisparrClient.Json(
            200, new JsonObject { ["records"] = new JsonArray([.. records]) }.ToJsonString());

    private static JsonObject Record(DateTimeOffset instant, string? path = ImportedPath, int? id = null)
    {
        var record = new JsonObject
        {
            ["eventType"] = HistoryProjector.ImportedEventType,
            ["date"] = instant.ToString("O"),
            ["data"] = path is null ? new JsonObject() : new JsonObject { ["importedPath"] = path },
        };
        if (id is { } recordId)
        {
            record["id"] = recordId;
        }

        return record;
    }

    private sealed class Pass : IDisposable
    {
        public static readonly DateTimeOffset Now = new(2026, 8, 31, 9, 0, 0, TimeSpan.Zero);

        private readonly OptionsStore _options;
        private readonly int? _requestBudget;
        private readonly ExtensionTables _tables;
        private readonly BackstopRefusalTrail _trail = new();
        private readonly MetadataSourcePort _sources;
        private WhisparrSyncSettingsSaveRequest? _competing;

        // The row holds the address the stored blob names, which is what a save writes. Naming a
        // different rowAddress holds the two stores apart.
        public Pass(
            DateTimeOffset? mark,
            string address = Address,
            int? requestBudget = null,
            string? rowAddress = null)
        {
            _requestBudget = requestBudget;
            _tables = new ExtensionTables().Holding(rowAddress ?? address, ApiKey);
            // A case that leaves the address empty is one where nothing is sent, so the recorder
            // answers for the address the fixture normally carries.
            Client = new RecordingWhisparrClient(
                    new WhisparrBinding(
                        new Uri(string.IsNullOrWhiteSpace(address) ? Address : address), ApiKey))
                .ReadingStashDb();
            _options = new OptionsStore(Store, NullLogger.Instance);

            // Held across passes, as the singletons are, so a case can run several in a row.
            _sources = new MetadataSourcePort(SourceLog);
            _options
                .SaveAsync(
                    new WhisparrSyncOptions
                    {
                        Connection = new WhisparrSyncConnection { BackstopWatermarkUtc = mark },
                    },
                    TestContext.Current.CancellationToken)
                .GetAwaiter()
                .GetResult();
        }

        // The blob as a save that wrote the credential row and no connection record leaves it.
        public void WithoutTheStoredRecord()
            => _options
                .SaveAsync(new WhisparrSyncOptions(), TestContext.Current.CancellationToken)
                .GetAwaiter()
                .GetResult();

        public FakeStore Store { get; } = new();

        public void Dispose() => _tables.Dispose();

        public OptionsWriteGate Gate { get; } = new(NullLogger<OptionsWriteGate>.Instance);

        public RecordingWhisparrClient Client { get; }

        public CapturingLogger<BackstopPass> Log { get; } = new();

        public CapturingLogger<MetadataSourcePort> SourceLog { get; } = new();

        public FollowUpScanCoalescer FollowUp { get; } = new(new FixedClock(Now), NullLogger<FollowUpScanCoalescer>.Instance);

        public RecordingLibrary Library { get; } = new(reached: true, ["/data"]);

        public bool RenamerIsActive { get; init; }

        public PresentPaths Paths { get; } = new();

        // Replaced between passes to change what the instance answers for its root folders.
        public ReportedRootPort Roots { get; set; } = InstanceRoots.Of("/whisparr-media");

        // The metadata servers Cove holds. Replaced to add or remove one between passes.
        public ProviderEndpointPort Providers { get; set; } = TestProviderCatalogues.EverySource();

        public void Answering(params WhisparrResponse[] pages)
            => Client.Answering(nameof(IWhisparrClient.ReadHistoryAsync), pages);

        // The competing write is the production one rather than a stand-in, so what the fold at the end of
        // the walk meets is what a save landing mid-walk really leaves behind.
        public void SavingDuringTheWalk(WhisparrSyncSettingsSaveRequest save) => _competing = save;

        public Task<WhisparrSyncOptions> SavingAsync(WhisparrSyncSettingsSaveRequest save)
            => CommitAsync(save);

        public Task<BackstopPassResult> RunAsync()
            => new BackstopPass(
                    new WhisparrAccess(
                        _options,
                        _tables.Credentials,
                        TestWhisparrClient.SourceOf(ClientForRun()),
                        _sources,
                        SetupHolds.HoldingNothing(),
                        Log),
                    Gate,
                    new ImportCore(
                        Roots,
                        Library,
                        new ImportFilesystem(Paths, new InMemoryTreeLinks()),
                        new OptionsWriting(_options, Gate),
                        FollowingUp(),
                        Providers,
                        NullLogger.Instance),
                    new FixedClock(Now),
                    FollowingUp(),
                    Library,
                    _trail)
                .RunAsync(TestContext.Current.CancellationToken);

        public Task<WhisparrSyncOptions> StoredAsync()
            => _options.LoadAsync(TestContext.Current.CancellationToken);

        // What Dismiss all does to everything the banner lists.
        public async Task DismissAsync()
        {
            var stored = await StoredAsync();
            await global::WhisparrSync.WhisparrSync.DismissImportBannerAsync(
                ImportBannerView.From(stored.InstanceSettings.ImportRefusals, stored.ImportHealth),
                FakePrincipalAccessor.WithPermissions(Permissions.ExtensionsConfigure),
                _options,
                Gate,
                TestContext.Current.CancellationToken);
        }

        private ImportFollowUp FollowingUp()
            => ImportCores.FollowingUp(
                FollowUp,
                RenamerIsActive
                    ? new RenamerFollowUp(
                        RenamerHost.WithRenamer().Presence, FollowUp, _ => Task.CompletedTask)
                    : null);

        private IWhisparrClient ClientForRun()
        {
            IWhisparrClient client = _requestBudget is { } budget
                ? new BoundedClient(Client, budget)
                : Client;
            return _competing is { } save ? new SavingClient(client, () => CommitAsync(save)) : client;
        }

        // What a settings save does: the credential row and the blob, under one hold of the gate.
        // Folding the blob alone would leave the row naming the instance the walk is reaching, and
        // the move this constructs would not be one.
        private Task<WhisparrSyncOptions> CommitAsync(WhisparrSyncSettingsSaveRequest save)
        {
            var ct = TestContext.Current.CancellationToken;
            string? before = null;
            return Gate.MutateAfterAsync(
                _options,
                async (_, writeCt) =>
                {
                    before = (await _tables.Credentials.ReadConnectionAsync(writeCt))?.Address;
                    await _tables.Credentials.ApplyAsync(
                        SettingsProjector.CredentialWriteFor(save.Connection, before),
                        SettingsProjector.AddressFor(save.Connection, before),
                        Now,
                        writeCt);
                },
                stored => SettingsProjector.Apply(stored, save, before, Now),
                ct);
        }
    }

    private sealed class SavingClient(IWhisparrClient inner, Func<Task> save)
        : DelegatingWhisparrClient(inner)
    {
        private bool _committed;

        public override async Task<WhisparrResponse> ReadHistoryAsync(
            int page, int pageSize, CancellationToken ct)
        {
            if (!_committed)
            {
                _committed = true;
                await save().ConfigureAwait(false);
            }

            return await base.ReadHistoryAsync(page, pageSize, ct).ConfigureAwait(false);
        }
    }

    // The raise is of a kind the walk classifies as neither unreachable nor cancelled, so it leaves the
    // pass instead of being recorded as a refusal. That is what makes a non-terminating walk a failing
    // case rather than a hanging one.
    private sealed class BoundedClient(IWhisparrClient inner, int budget)
        : DelegatingWhisparrClient(inner)
    {
        private int _reads;

        public override Task<WhisparrResponse> ReadHistoryAsync(
            int page, int pageSize, CancellationToken ct)
        {
            _reads++;
            return _reads > budget
                ? throw new InvalidOperationException(
                    string.Create(
                        CultureInfo.InvariantCulture,
                        $"The walk asked for more than {budget} pages."))
                : base.ReadHistoryAsync(page, pageSize, ct);
        }
    }
}
