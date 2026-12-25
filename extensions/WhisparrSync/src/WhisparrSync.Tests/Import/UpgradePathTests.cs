using Microsoft.Extensions.Logging.Abstractions;
using WhisparrSync.Contracts;
using WhisparrSync.Identity;
using WhisparrSync.Import;
using WhisparrSync.Options;
using WhisparrSync.Tests.TestSupport;

namespace WhisparrSync.Tests.Import;

// The core-level assertions are on the argument the host import seam received, not on how often it
// was called: passing the existing item's key is the entire difference between a second item and
// the same item now holding two files, and a call count cannot see it.
public sealed class UpgradePathTests
{
    private const string WhisparrRoot = "/whisparr-media";
    private const string RemoteId = "e1a5c0d2-0000-4000-8000-000000000005";
    private const long ReportedSize = 10;

    [Fact]
    public async Task ARedeliveryNamingADifferentFileIsImportedOntoTheItemTheIdentifierNames()
    {
        var ingest = new Ingest();
        ingest.Library.ExistingIdentities.Add((7, "https://stashdb.org/graphql", RemoteId));

        Assert.Equal(ImportOutcome.Imported, await ingest.DeliverAsync("upgrade.mp4"));

        Assert.Equal(("/data/upgrade.mp4", (int?)7), Assert.Single(ingest.Library.Imported));
    }

    // The control: an identifier naming nothing is imported with no key at all, so the key above is
    // there because the identifier resolved and not because one is always passed.
    [Fact]
    public async Task ARedeliveryWhoseIdentifierNamesNoItemIsImportedAsANewOne()
    {
        var ingest = new Ingest();

        Assert.Equal(ImportOutcome.Imported, await ingest.DeliverAsync("first.mp4"));

        Assert.Equal(("/data/first.mp4", (int?)null), Assert.Single(ingest.Library.Imported));
    }

    // The identifier is authenticated only by the shared secret the callback checks, so attaching a
    // file to the wrong item on a coincidental match would be a write into the library driven by an
    // unsigned value.
    [Fact]
    public async Task AnIdentifierTwoItemsCarryReachesNoHostImportAndDetachesNothing()
    {
        var ingest = new Ingest();
        ingest.Library.IdentityIsAmbiguous = true;
        await ingest.StoreAsync(UpgradeBehavior.Replace);

        Assert.Equal(ImportOutcome.RefusedAmbiguousIdentity, await ingest.DeliverAsync("upgrade.mp4"));

        Assert.Empty(ingest.Library.Imported);
        Assert.Empty(ingest.Library.Detached);
    }

    [Fact]
    public async Task ARedeliveryNamingTheSamePathReachesNoHostImportAndDetachesNothing()
    {
        var ingest = new Ingest();
        ingest.Library.ExistingIdentities.Add((7, "https://stashdb.org/graphql", RemoteId));
        ingest.Library.Holds("/data/held.mp4", 7);
        await ingest.StoreAsync(UpgradeBehavior.Replace);

        Assert.Equal(ImportOutcome.AlreadyHeld, await ingest.DeliverAsync("held.mp4"));

        Assert.Empty(ingest.Library.Imported);
        Assert.Empty(ingest.Library.Detached);
    }

    // A Cove scan can take the upgrade in as a video of its own before the delivery arrives. Two
    // videos carrying the identifier would have every later delivery of the scene refused.
    [Fact]
    public async Task AnUpgradeAScanGaveItsOwnVideoIsListedAndLeavesTheIdentifierOnOneVideo()
    {
        var ingest = new Ingest();
        ingest.Library.ExistingIdentities.Add((7, "https://stashdb.org/graphql", RemoteId));
        ingest.Library.Holds("/data/upgrade.mp4", 9);

        Assert.Equal(ImportOutcome.RefusedHeldByAnotherVideo, await ingest.DeliverAsync("upgrade.mp4"));

        Assert.Empty(ingest.Library.Stamped);
        Assert.Empty(ingest.Library.Imported);
        Assert.Equal(
            ImportRefusalCause.HeldByAnotherVideo,
            Assert.Single(Assert.Single(
                (await ingest.StoredAsync()).InstanceSettings.ImportRefusals).NewestPaths).Cause);
    }

    [Fact]
    public async Task UnderTheDefaultBehaviourTheSupersededRowIsLeftAttached()
    {
        var ingest = new Ingest();
        ingest.Library.ExistingIdentities.Add((7, "https://stashdb.org/graphql", RemoteId));

        await ingest.DeliverAsync("upgrade.mp4");

        Assert.Empty(ingest.Library.Detached);
    }

    // An instance that wrote the earlier file into the library itself deletes that file on an upgrade.
    // The file in the other folder has the same answer from the disk while its drive is not connected.
    [Fact]
    public async Task UnderTheDefaultBehaviourOnlyAFileGoneFromTheFolderOfTheUpgradeIsDetached()
    {
        var ingest = new Ingest();
        ingest.Library.ExistingIdentities.Add((7, "https://stashdb.org/graphql", RemoteId));
        ingest.Library.Holds("/data/scene/deleted.mp4", 7);
        ingest.Library.Holds("/data/scene/kept.mp4", 7);
        ingest.Library.Holds("/data/elsewhere/unreadable.mp4", 7);
        ingest.Paths.Present["/data/scene/kept.mp4"] = ReportedSize;

        await ingest.DeliverAsync("scene/upgrade.mp4");

        var detached = Assert.Single(ingest.Library.Detached);
        Assert.Equal(7, detached.VideoId);
        Assert.Equal([ingest.Library.Held["/data/scene/deleted.mp4"].FileId], detached.Files);
    }

    [Fact]
    public async Task UnderTheOtherBehaviourTheSupersededRowIsDetachedFromTheItem()
    {
        var ingest = new Ingest();
        ingest.Library.ExistingIdentities.Add((7, "https://stashdb.org/graphql", RemoteId));
        ingest.Library.HeldBefore = [31, 32];
        await ingest.StoreAsync(UpgradeBehavior.Replace);

        await ingest.DeliverAsync("upgrade.mp4");

        var detached = Assert.Single(ingest.Library.Detached);
        Assert.Equal(7, detached.VideoId);
        Assert.Equal([31, 32], detached.Files);
    }

    [Fact]
    public async Task AFirstImportDetachesNothingUnderEitherBehaviour()
    {
        var ingest = new Ingest();
        await ingest.StoreAsync(UpgradeBehavior.Replace);

        await ingest.DeliverAsync("first.mp4");

        Assert.Empty(ingest.Library.Detached);
    }

    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    private sealed class Ingest
    {
        public FakeStore Store { get; } = new();

        public RecordingLibrary Library { get; } = new(reached: true, ["/data"]);

        public StubPaths Paths { get; } = new();

        public Task StoreAsync(UpgradeBehavior behaviour)
            => new OptionsStore(Store, NullLogger.Instance).SaveAsync(
                new WhisparrSyncOptions { UpgradeBehavior = behaviour }, Ct);

        public Task<WhisparrSyncOptions> StoredAsync()
            => new OptionsStore(Store, NullLogger.Instance).LoadAsync(Ct);

        public Task<ImportOutcome> DeliverAsync(string basename)
        {
            Paths.Present["/data/" + basename] = ReportedSize;
            return ImportCores.Over(WhisparrRoot, Library, Paths, Store)
                .IngestAsync(
                    new ImportCandidate(
                        MetadataSource.StashDb,
                        WhisparrRoot + "/" + basename,
                        ReportedSize,
                        RemoteId),
                    Ct);
        }
    }
}
