using Microsoft.Extensions.Logging.Abstractions;
using WhisparrSync.Contracts;
using WhisparrSync.Identity;
using WhisparrSync.Import;
using WhisparrSync.Linking;
using WhisparrSync.Options;
using WhisparrSync.Tests.TestSupport;

namespace WhisparrSync.Tests.Import;

// A file the instance downloaded into the folder this extension keeps for an entity. The assertions
// are over the path the host import received rather than over the outcome: a core that reported an
// import while handing the host the tree path would satisfy the outcome and none of the claim.
public sealed class ImportCoreArrivalTests
{
    private const string WhisparrRoot = "/whisparr-media";
    private const string CoveRoot = "/data";

    // A root folder inside the library folder, beside the tree rather than above it.
    private const string NestedWhisparrRoot = WhisparrRoot + "/per-studio";

    private const string ReportedArrival = WhisparrRoot + "/.wsync/tt1234567/Scene.2026.mp4";
    private const string ArrivalInTheTree = CoveRoot + "/.wsync/tt1234567/Scene.2026.mp4";
    private const string PlacedInTheLibrary = CoveRoot + "/Scene.2026.mp4";
    private const string PlacedBesideTheEarlierFile = CoveRoot + "/Scene.2026 (38-100).mp4";

    private const string ReportedOrdinaryPath = WhisparrRoot + "/per-studio/Scene.2026.mp4";
    private const string OrdinaryPath = CoveRoot + "/per-studio/Scene.2026.mp4";

    // The other thing that reaches the tree: a second name the linking half made for a file the
    // library already holds, which the instance takes in and reports back like any import of its
    // own. The name is the identity of the file it points at, spelled the way the product spells
    // one rather than read back off it.
    private const string ReadersOwnName = CoveRoot + "/per-studio/a scene the reader named.mp4";
    private const string HandoverName = "38-200000007e4eb.mp4";
    private const string ReportedHandover = WhisparrRoot + "/.wsync/tt1234567/" + HandoverName;
    private const string HandoverInTheTree = CoveRoot + "/.wsync/tt1234567/" + HandoverName;

    private const string OnAnotherDrive = CoveRoot + "/archive/a scene the reader named.mp4";

    private const string RemoteId = "e1a5c0d2-0000-4000-8000-000000000004";
    private const long ReportedSize = 10;

    private static readonly FileIdentity TheArrival = new(56, 0x100);
    private static readonly FileIdentity TheEarlierDownload = new(56, 0x300);
    private static readonly FileIdentity TheCopyOnAnotherDrive = new(57, 0x100);
    private static readonly FileIdentity TheHandedOverFile = new(0x38, 0x200000007e4eb);
    private static readonly DateTimeOffset Changed = new(2026, 1, 1, 0, 0, 0, TimeSpan.Zero);
    private static readonly DateTimeOffset Recorded = new(2026, 1, 1, 12, 0, 0, TimeSpan.Zero);

    [Fact]
    public async Task AnArrivalIsRegisteredWhereItWasPlacedAndNotWhereTheInstancePutIt()
    {
        var ingest = new Ingest();
        ingest.Links.AnswerLink(PlacedInTheLibrary, LinkOutcome.Linked);

        Assert.Equal(ImportOutcome.Imported, await ingest.DeliverAsync());

        Assert.Equal((PlacedInTheLibrary, (int?)null), Assert.Single(ingest.Library.Imported));
        Assert.DoesNotContain(ArrivalInTheTree, ingest.Library.Imported.Select(one => one.Path));
    }

    // The instance goes on recording the arrival where it put it, so the name it knows has to still
    // be there after the placement. Nothing here removes a name.
    [Fact]
    public async Task ThePlacementLeavesTheNameTheInstanceRecordedWhereItIs()
    {
        var ingest = new Ingest();
        ingest.Links.AnswerLink(PlacedInTheLibrary, LinkOutcome.Linked);

        await ingest.DeliverAsync();

        Assert.NotNull(ingest.Links.Identify(ArrivalInTheTree));
        Assert.DoesNotContain("remove", ingest.Links.Calls.Select(call => call.Verb));
    }

    // Whisparr names an upgrade from its naming format. A format with no quality in it gives the
    // upgrade the name the earlier download was placed under, and that name still holds the earlier
    // file, because Whisparr deletes only its own name for it in the tree.
    [Fact]
    public async Task AnUpgradeNamedLikeTheFileTheSceneHoldsIsImportedOntoTheSceneBesideThatFile()
    {
        var ingest = new Ingest();
        ingest.Library.ExistingIdentities.Add((1, "https://stashdb.org/graphql", RemoteId));
        ingest.Links.Place(PlacedInTheLibrary, TheEarlierDownload, Changed);
        ingest.Holds(PlacedInTheLibrary);
        ingest.Links.AnswerLink(PlacedBesideTheEarlierFile, LinkOutcome.Linked);

        Assert.Equal(ImportOutcome.Imported, await ingest.DeliverAsync());

        Assert.Equal((PlacedBesideTheEarlierFile, (int?)1), Assert.Single(ingest.Library.Imported));
        Assert.Equal(TheEarlierDownload, ingest.Links.Identify(PlacedInTheLibrary)?.Identity);
    }

    [Fact]
    public async Task ADeliveryOutsideEveryTreeTakesThePathItAlreadyTookAndReachesNoLinking()
    {
        var ingest = new Ingest();

        Assert.Equal(
            ImportOutcome.Imported,
            await ingest.DeliverAsync(reportedPath: ReportedOrdinaryPath));

        Assert.Equal((OrdinaryPath, (int?)null), Assert.Single(ingest.Library.Imported));
        Assert.Empty(ingest.Links.Calls);
    }

    // The second of the two ingest channels to reach one arrival. The name is there and holds the
    // arrival's own bytes, so the delivery settles as already held rather than registering a second
    // item or reporting a refusal.
    [Fact]
    public async Task ASecondDeliveryOfOneArrivalRegistersNothingAndIsNotRefused()
    {
        var ingest = new Ingest();
        ingest.Links.AnswerLink(PlacedInTheLibrary, LinkOutcome.Linked);
        await ingest.DeliverAsync();
        ingest.Holds(PlacedInTheLibrary);

        Assert.Equal(ImportOutcome.AlreadyHeld, await ingest.DeliverAsync());

        Assert.Single(ingest.Library.Imported);
    }

    // The reader renamed or moved the file after the first delivery, so no row is at the name the
    // arrival would be placed under. The scene's own file is the arrival's bytes.
    [Fact]
    public async Task ASecondDeliveryOfAnArrivalTheReaderRenamedGivesItNoSecondNameAndNoSecondRow()
    {
        var ingest = new Ingest();
        ingest.Library.ExistingIdentities.Add((1, "https://stashdb.org/graphql", RemoteId));
        ingest.Links.PlaceLink(ReadersOwnName, ArrivalInTheTree);
        ingest.Holds(ReadersOwnName);
        ingest.Links.AnswerLink(OrdinaryPath, LinkOutcome.Linked);

        Assert.Equal(ImportOutcome.AlreadyHeld, await ingest.DeliverAsync());

        Assert.Empty(ingest.Library.Imported);
        Assert.DoesNotContain("link", ingest.Links.Calls.Select(call => call.Verb));
    }

    // A move to another drive copies the file, so the arrival left in the tree is no longer the
    // library's file by identity. The name it was first placed under is free again.
    //
    // Two mounts of one drive also copy, and report one volume. Cove's clock can be behind Whisparr's.
    [Theory]
    [InlineData(57, 2, ReportedSize)]
    [InlineData(56, 2, ReportedSize)]
    [InlineData(57, -120, ReportedSize)]
    [InlineData(57, 2, null)]
    public async Task ADownloadThatWasCopiedElsewhereSinceIsNotImportedAgainByEitherChannel(
        ulong volume, int secondsAfterTheRecord, long? recordedSize)
    {
        var ingest = new Ingest();
        ingest.HoldsACopyAt(OnAnotherDrive, new FileIdentity(volume, 0x300), ReportedSize);
        ingest.Library.AddedAt[OnAnotherDrive] = Recorded.AddSeconds(secondsAfterTheRecord);

        Assert.Equal(ImportOutcome.AlreadyHeld, await ingest.DeliverAsync(recordedSize: recordedSize));

        Assert.Empty(ingest.Library.Imported);
        Assert.DoesNotContain("link", ingest.Links.Calls.Select(call => call.Verb));
    }

    // Renamer deletes the old name before the library has the new path, so for a moment no file is
    // where the library says.
    [Fact]
    public async Task ADownloadThatIsBeingMovedToAnotherDriveIsNotImportedAgain()
    {
        var ingest = new Ingest();
        ingest.HoldsACopyAt(ReadersOwnName, TheCopyOnAnotherDrive, ReportedSize);
        ingest.Library.AddedAt[ReadersOwnName] = Recorded;
        ingest.Links.AnswerNothingFor(ReadersOwnName);
        ingest.Paths.Present.Remove(ReadersOwnName);
        ingest.Links.AnswerLink(OrdinaryPath, LinkOutcome.Linked);

        Assert.Equal(ImportOutcome.AlreadyHeld, await ingest.DeliverAsync(recordedSize: ReportedSize));

        Assert.Empty(ingest.Library.Imported);
    }

    // The history pass reads the record while the webhook's delivery of the same file is still
    // running, and Renamer moves the file before that delivery ends.
    [Fact]
    public async Task ADownloadBothChannelsBringAtOnceIsImportedOnce()
    {
        var ingest = new Ingest();
        ingest.Links.AnswerLink(PlacedInTheLibrary, LinkOutcome.Linked);
        Task<ImportOutcome>? other = null;
        ingest.Library.Enriching = () =>
        {
            ingest.Library.Enriching = null;
            other = ingest.DeliverAsync(recordedSize: ReportedSize);
            ingest.HoldsACopyAt(OnAnotherDrive, TheCopyOnAnotherDrive, ReportedSize);
            ingest.Library.AddedAt[OnAnotherDrive] = Recorded;
        };

        Assert.Equal(ImportOutcome.Imported, await ingest.DeliverAsync());
        Assert.Equal(ImportOutcome.AlreadyHeld, await other!);

        Assert.Single(ingest.Library.Imported);
    }

    // The same release downloaded again has the size of the damaged file it replaces.
    [Theory]
    [InlineData(null)]
    [InlineData(ReportedSize)]
    public async Task ADownloadAsLargeAsAnOlderFileOfTheSceneIsImportedByBothChannels(long? recordedSize)
    {
        var ingest = new Ingest();
        ingest.HoldsACopyAt(OnAnotherDrive, TheCopyOnAnotherDrive, ReportedSize);
        ingest.Library.AddedAt[OnAnotherDrive] = Recorded.AddDays(-1);
        ingest.Links.AnswerLink(CoveRoot + "/archive/Scene.2026.mp4", LinkOutcome.OnAnotherDevice);
        ingest.Links.AnswerLink(PlacedInTheLibrary, LinkOutcome.Linked);

        Assert.Equal(ImportOutcome.Imported, await ingest.DeliverAsync(recordedSize: recordedSize));

        Assert.Equal((PlacedInTheLibrary, (int?)1), Assert.Single(ingest.Library.Imported));
    }

    [Fact]
    public async Task AnUpgradeOfASceneWhoseFileIsOnAnotherDriveIsImported()
    {
        var ingest = new Ingest();
        ingest.HoldsACopyAt(OnAnotherDrive, TheCopyOnAnotherDrive, ReportedSize - 1);
        ingest.Links.AnswerLink(CoveRoot + "/archive/Scene.2026.mp4", LinkOutcome.OnAnotherDevice);
        ingest.Links.AnswerLink(PlacedInTheLibrary, LinkOutcome.Linked);

        Assert.Equal(ImportOutcome.Imported, await ingest.DeliverAsync());

        Assert.Equal((PlacedInTheLibrary, (int?)1), Assert.Single(ingest.Library.Imported));
    }

    // The file was renamed after Whisparr reported it. The control is a scene holding only a file of
    // another size, whose missing download is still listed.
    [Theory]
    [InlineData(ReportedSize, ImportOutcome.AlreadyHeld)]
    [InlineData(ReportedSize - 1, ImportOutcome.RefusedNotFound)]
    public async Task ARecordWhoseFileWasRenamedIsListedOnlyWhereTheSceneHoldsNoFileOfThatSize(
        long heldSize, ImportOutcome expected)
    {
        var ingest = new Ingest();
        ingest.HoldsACopyAt(ReadersOwnName, TheEarlierDownload, heldSize);
        ingest.Paths.Present.Remove(OrdinaryPath);

        Assert.Equal(
            expected,
            await ingest.DeliverAsync(reportedPath: ReportedOrdinaryPath, recordedSize: ReportedSize));

        Assert.Empty(ingest.Library.Imported);
        Assert.Equal(
            expected is ImportOutcome.RefusedNotFound ? 1 : 0,
            (await ingest.StoredAsync()).InstanceSettings.ImportRefusals.Count);
    }

    // A library run hands the instance one of these per owned file, and the instance reports every
    // one of them back. Placed and registered they become a second row per file, carrying no title
    // and sitting at the top of the reader's library root under a file number.
    [Fact]
    public async Task ALinkThisExtensionHandedOverRegistersNothingAndIsNotRefused()
    {
        var ingest = new Ingest();
        ingest.HandedOverTheReadersFile();

        Assert.Equal(
            ImportOutcome.AlreadyHeldUnderTheReadersOwnName,
            await ingest.DeliverAsync(reportedPath: ReportedHandover));

        Assert.Empty(ingest.Library.Imported);
        Assert.Empty((await ingest.StoredAsync()).InstanceSettings.ImportRefusals);
    }

    // Nothing is placed either. A second name at the top of the library root is what the reader
    // sees as the duplicate, and it survives the row being deleted.
    [Fact]
    public async Task AHandedOverLinkIsGivenNoSecondNameInTheLibrary()
    {
        var ingest = new Ingest();
        ingest.HandedOverTheReadersFile();

        await ingest.DeliverAsync(reportedPath: ReportedHandover);

        Assert.DoesNotContain("link", ingest.Links.Calls.Select(call => call.Verb));
    }

    [Fact]
    public async Task AnArrivalReachesTheLibraryWhenTheTreeIsOutsideEveryWhisparrRoot()
    {
        var ingest = new Ingest();
        ingest.Links.AnswerLink(PlacedInTheLibrary, LinkOutcome.Linked);

        Assert.Equal(ImportOutcome.Imported, await ingest.DeliverAsync(root: NestedWhisparrRoot));

        Assert.Equal((PlacedInTheLibrary, (int?)null), Assert.Single(ingest.Library.Imported));
    }

    [Fact]
    public async Task AHandedOverLinkIsNotRefusedWhenTheTreeIsOutsideEveryWhisparrRoot()
    {
        var ingest = new Ingest();
        ingest.HandedOverTheReadersFile();

        Assert.Equal(
            ImportOutcome.AlreadyHeldUnderTheReadersOwnName,
            await ingest.DeliverAsync(reportedPath: ReportedHandover, root: NestedWhisparrRoot));

        Assert.Empty(ingest.Library.Imported);
        Assert.Empty((await ingest.StoredAsync()).InstanceSettings.ImportRefusals);
    }

    // The folder is read out of the reported path, so a stored line keyed on it would let a caller
    // add one line per folder it invents.
    [Theory]
    [InlineData(WhisparrRoot + "/.wsync/tt1234567/Missing.mp4", ImportRefusalCause.NotFoundUnderAnyRoot)]
    [InlineData("/elsewhere/.wsync/tt1234567/Scene.2026.mp4", ImportRefusalCause.OutsideWhisparrRootFolders)]
    [InlineData(WhisparrRoot + "/.wsync/../Scene.2026.mp4", ImportRefusalCause.OutsideWhisparrRootFolders)]
    public async Task ARefusedFileInATreeOutsideEveryWhisparrRootIsStoredUnderNoRoot(
        string reportedPath, ImportRefusalCause cause)
    {
        var ingest = new Ingest();
        ingest.Paths.Present[PlacedInTheLibrary] = ReportedSize;

        await ingest.DeliverAsync(reportedPath, NestedWhisparrRoot);

        Assert.Empty(ingest.Library.Imported);
        var refused = Assert.Single((await ingest.StoredAsync()).InstanceSettings.ImportRefusals);
        Assert.Equal(ImportRefusalProjector.NoReportedRoot, refused.Root);
        Assert.Equal(cause, Assert.Single(refused.NewestPaths).Cause);
    }

    [Fact]
    public async Task AnArrivalThatCannotBePlacedIsRefusedUnderItsOwnCauseAndRegistersNothing()
    {
        var ingest = new Ingest();
        ingest.Links.AnswerLink(PlacedInTheLibrary, LinkOutcome.Refused);

        Assert.Equal(ImportOutcome.RefusedArrivalNotPlaced, await ingest.DeliverAsync());

        Assert.Empty(ingest.Library.Imported);
        var refused = Assert.Single((await ingest.StoredAsync()).InstanceSettings.ImportRefusals);
        Assert.Equal(WhisparrRoot, refused.Root);
        Assert.Equal(
            ImportRefusalCause.NotPlacedInLibrary, Assert.Single(refused.NewestPaths).Cause);
    }

    // The downloaded file is the reader's only copy of what they waited for, and no later pass will
    // remove it: removal is confined to names this extension composed, and this is not one.
    [Fact]
    public async Task ARefusedPlacementLeavesTheDownloadedFileAlone()
    {
        var ingest = new Ingest();
        ingest.Links.AnswerLink(PlacedInTheLibrary, LinkOutcome.Refused);

        await ingest.DeliverAsync();

        Assert.NotNull(ingest.Links.Identify(ArrivalInTheTree));
        Assert.DoesNotContain("remove", ingest.Links.Calls.Select(call => call.Verb));
    }

    private sealed class Ingest
    {
        public Ingest() => Links.Place(ArrivalInTheTree, TheArrival, Changed);

        public FakeStore Store { get; } = new();

        public RecordingLibrary Library { get; } = new(reached: true, [CoveRoot]);

        public RecordingTreeLinkPort Links { get; } = new();

        public StubPaths Paths { get; } = new()
        {
            Present = { [ArrivalInTheTree] = ReportedSize, [OrdinaryPath] = ReportedSize },
        };

        public void Holds(string path) => Library.Holds(path, 1);

        public void HoldsACopyAt(string path, FileIdentity identity, long size)
        {
            Library.ExistingIdentities.Add((1, "https://stashdb.org/graphql", RemoteId));
            Links.Place(path, identity, Changed);
            Paths.Present[path] = size;
            Library.Sizes[path] = size;
            Holds(path);
        }

        // The reader's own file, the second name the linking half made for it in the entity's
        // folder, and the library row that was there before either.
        //
        // The placement is left able to succeed. Refusing it would make these cases pass on the
        // refusal rather than on the reading that settles them before any placement is attempted.
        public void HandedOverTheReadersFile()
        {
            Links.Place(ReadersOwnName, TheHandedOverFile, Changed);
            Links.PlaceLink(HandoverInTheTree, ReadersOwnName);
            Links.AnswerLink(CoveRoot + "/" + HandoverName, LinkOutcome.Linked);
            Paths.Present[HandoverInTheTree] = ReportedSize;
            Holds(ReadersOwnName);
        }

        public Task<WhisparrSyncOptions> StoredAsync()
            => new OptionsStore(Store, NullLogger.Instance).LoadAsync(TestContext.Current.CancellationToken);

        public Task<ImportOutcome> DeliverAsync(
            string reportedPath = ReportedArrival, string root = WhisparrRoot, long? recordedSize = null)
            => ImportCores.Over(
                    root, Library, Paths, Store, links: Links)
                .IngestAsync(
                    new ImportCandidate(
                        MetadataSource.StashDb,
                        reportedPath,
                        recordedSize is null ? ReportedSize : null,
                        RemoteId)
                    {
                        RecordedSize = recordedSize,
                        RecordedAt = Recorded,
                    },
                    TestContext.Current.CancellationToken);
    }
}
