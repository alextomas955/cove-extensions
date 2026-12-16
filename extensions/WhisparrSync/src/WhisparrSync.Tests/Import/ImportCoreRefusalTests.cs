using Microsoft.Extensions.Logging.Abstractions;
using WhisparrSync.Contracts;
using WhisparrSync.Identity;
using WhisparrSync.Import;
using WhisparrSync.Options;
using WhisparrSync.Tests.TestSupport;

namespace WhisparrSync.Tests.Import;

public sealed class ImportCoreRefusalTests
{
    private const string WhisparrRoot = "/whisparr-media";
    private const string ReportedPath = "/whisparr-media/scene.mp4";
    private const long ReportedSize = 10;

    [Fact]
    public async Task ANotFoundResolutionReachesNoHostImportAndOpensTheRootsLine()
    {
        var ingest = new Ingest();

        Assert.Equal(ImportOutcome.RefusedNotFound, await ingest.DeliverAsync());

        Assert.Empty(ingest.Library.Imported);
        var entry = Assert.Single((await ingest.StoredAsync()).InstanceSettings.ImportRefusals);
        Assert.Equal(WhisparrRoot, entry.Root);
        Assert.Equal(1, entry.CountSinceLastSuccess);
        Assert.Equal(
            ImportRefusalCause.NotFoundUnderAnyRoot,
            Assert.Single(entry.NewestPaths).Cause);
        Assert.Equal(ReportedPath, entry.NewestPaths[0].Path);
    }

    // A path or identifier past its stored bound would be run again shortened, naming another file
    // or scene, so its refusal is listed with no delivery.
    [Theory]
    [InlineData(false, false)]
    [InlineData(true, false)]
    [InlineData(false, true)]
    public async Task ARefusalKeepsTheDeliveryOnlyWhereEveryMemberFitsItsBound(
        bool pathOverLong, bool remoteIdOverLong)
    {
        var ingest = new Ingest();
        var path = pathOverLong ? WhisparrRoot + "/" + new string('a', 512) + ".mp4" : ReportedPath;
        var remoteId = remoteIdOverLong ? new string('1', 129) : "scene-1";

        await ingest.DeliverAsync(path: path, remoteId: remoteId);

        var kept = Assert.Single(
            Assert.Single((await ingest.StoredAsync()).InstanceSettings.ImportRefusals).NewestPaths).Delivery;
        if (pathOverLong || remoteIdOverLong)
        {
            Assert.Null(kept);
        }
        else
        {
            Assert.Equal(
                new ImportRefusalDelivery
                {
                    Source = MetadataSource.StashDb,
                    RemoteId = "scene-1",
                    ReportedSize = ReportedSize,
                },
                kept);
        }
    }

    [Fact]
    public async Task AnAmbiguousResolutionReachesNoHostImportAndNamesItsOwnCause()
    {
        var ingest = new Ingest();
        ingest.Paths.Present["/data/scene.mp4"] = ReportedSize;
        ingest.Paths.Present["/data2/scene.mp4"] = ReportedSize;

        Assert.Equal(ImportOutcome.RefusedAmbiguous, await ingest.DeliverAsync());

        Assert.Empty(ingest.Library.Imported);
        var entry = Assert.Single((await ingest.StoredAsync()).InstanceSettings.ImportRefusals);
        Assert.Equal(
            ImportRefusalCause.AmbiguousCandidates,
            Assert.Single(entry.NewestPaths).Cause);
    }

    [Fact]
    public async Task ASuccessfulImportClearsThatRootsLine()
    {
        var ingest = new Ingest();
        await ingest.DeliverAsync();
        await ingest.DeliverAsync(root: "/whisparr-other", path: "/whisparr-other/other.mp4");
        Assert.Equal(2, (await ingest.StoredAsync()).InstanceSettings.ImportRefusals.Count);

        ingest.Paths.Present["/data/scene.mp4"] = ReportedSize;
        Assert.Equal(ImportOutcome.Imported, await ingest.DeliverAsync());

        Assert.Equal(("/data/scene.mp4", (int?)null), Assert.Single(ingest.Library.Imported));
        Assert.Equal(
            "/whisparr-other",
            Assert.Single((await ingest.StoredAsync()).InstanceSettings.ImportRefusals).Root);
    }

    // A delivery arrives per file, so a save on every one would rewrite the whole blob per file. Its
    // control is the first delivery, which does write.
    [Fact]
    public async Task AnAggregateThatDidNotChangeIsNotWrittenBack()
    {
        var ingest = new Ingest();

        await ingest.DeliverAsync();
        var afterFirst = ingest.Store.SetCallCount;
        Assert.Equal(1, afterFirst);

        await ingest.DeliverAsync();

        Assert.Equal(afterFirst, ingest.Store.SetCallCount);
    }

    // A success under a root with no line changes nothing stored, so an import costs no write. What it
    // must not do is put a line under a root whose delivery succeeded.
    [Fact]
    public async Task ASuccessForARootWithNoLineAddsNoLineAndWritesNothing()
    {
        var ingest = new Ingest();
        ingest.Paths.Present["/data/scene.mp4"] = ReportedSize;

        Assert.Equal(ImportOutcome.Imported, await ingest.DeliverAsync());

        Assert.Empty((await ingest.StoredAsync()).InstanceSettings.ImportRefusals);
        Assert.Equal(0, ingest.Store.SetCallCount);
    }

    public enum Refusal
    {
        WhisparrDeclaresNoRootFolder,
        PathOutsideEveryWhisparrRootFolder,
        CoveDeclaresNoLibraryFolder,
        CovesImportUnavailable,
        TwoScenesCarryTheIdentifier,
        HeldWithNoSceneAndNoIdentifier,
    }

    // Each of these is a fault of no Whisparr root, so each is listed on the line with no root,
    // naming the file that did not arrive.
    [Theory]
    [InlineData(Refusal.WhisparrDeclaresNoRootFolder, ImportRefusalCause.NoWhisparrRootFolders)]
    [InlineData(Refusal.PathOutsideEveryWhisparrRootFolder, ImportRefusalCause.OutsideWhisparrRootFolders)]
    [InlineData(Refusal.CoveDeclaresNoLibraryFolder, ImportRefusalCause.NoLibraryFolders)]
    [InlineData(Refusal.CovesImportUnavailable, ImportRefusalCause.ImportUnavailable)]
    [InlineData(Refusal.TwoScenesCarryTheIdentifier, ImportRefusalCause.AmbiguousIdentity)]
    [InlineData(Refusal.HeldWithNoSceneAndNoIdentifier, ImportRefusalCause.HeldWithoutScene)]
    public async Task ARefusalNoRootIsAtFaultForIsListedWithItsCause(
        Refusal refusal, ImportRefusalCause cause)
    {
        var ingest = Arranged(refusal);
        var path = refusal == Refusal.PathOutsideEveryWhisparrRootFolder
            ? "/elsewhere/scene.mp4"
            : ReportedPath;

        await ingest.DeliverAsync(
            root: refusal == Refusal.WhisparrDeclaresNoRootFolder ? null : WhisparrRoot,
            path: path,
            remoteId: refusal == Refusal.TwoScenesCarryTheIdentifier ? "scene-1" : null);

        var entry = Assert.Single((await ingest.StoredAsync()).InstanceSettings.ImportRefusals);
        Assert.Equal("", entry.Root);
        Assert.Equal(1, entry.CountSinceLastSuccess);
        Assert.Equal((path, cause), (entry.NewestPaths[0].Path, entry.NewestPaths[0].Cause));
    }

    // The refusal and the imports come from one root, so the root's own line would clear on either
    // import; the refusal is listed on the line with no root, which only its own file clears.
    [Fact]
    public async Task ARefusalForCovesImportBeingUnavailableStaysUntilThatFileIsImported()
    {
        const string Earlier = "/whisparr-media/earlier.mp4";
        var ingest = Arranged(Refusal.CovesImportUnavailable);
        await ingest.DeliverAsync(path: Earlier);
        var reached = new RecordingLibrary(reached: true, ["/data", "/data2"]);

        Assert.Equal(ImportOutcome.Imported, await ingest.DeliverAsync(library: reached));
        var entry = Assert.Single((await ingest.StoredAsync()).InstanceSettings.ImportRefusals);
        Assert.Equal(
            (Earlier, ImportRefusalCause.ImportUnavailable),
            (Assert.Single(entry.NewestPaths).Path, entry.NewestPaths[0].Cause));

        Assert.Equal(ImportOutcome.Imported, await ingest.DeliverAsync(path: Earlier, library: reached));
        Assert.Empty((await ingest.StoredAsync()).InstanceSettings.ImportRefusals);
    }

    private static Ingest Arranged(Refusal refusal)
    {
        var ingest = new Ingest(
            hostImportReached: refusal != Refusal.CovesImportUnavailable,
            libraryRoots: refusal == Refusal.CoveDeclaresNoLibraryFolder ? [] : null);
        ingest.Paths.Present["/data/scene.mp4"] = ReportedSize;
        ingest.Paths.Present["/data/earlier.mp4"] = ReportedSize;
        ingest.Library.IdentityIsAmbiguous = refusal == Refusal.TwoScenesCarryTheIdentifier;
        if (refusal == Refusal.HeldWithNoSceneAndNoIdentifier)
        {
            ingest.Library.Held["/data/scene.mp4"] = new HeldFile(null);
        }

        return ingest;
    }

    // The control for the test above: the path the host declined came from that root, and it is the one
    // thing the user can go and look at.
    [Fact]
    public async Task ADeliveryTheHostRefusedIsCountedAgainstTheReportingRoot()
    {
        var ingest = new Ingest();
        ingest.Paths.Present["/data/scene.mp4"] = ReportedSize;
        ingest.Library.ImportFailure = new InvalidOperationException();

        Assert.Equal(ImportOutcome.RefusedHostRefusedFile, await ingest.DeliverAsync());

        var entry = Assert.Single((await ingest.StoredAsync()).InstanceSettings.ImportRefusals);
        Assert.Equal(WhisparrRoot, entry.Root);
        Assert.Equal(ImportRefusalCause.Unreadable, Assert.Single(entry.NewestPaths).Cause);
        Assert.Equal(ReportedPath, entry.NewestPaths[0].Path);
    }

    [Fact]
    public async Task APathUnderNoReportingRootIsCountedUnderTheStatedPlaceholder()
    {
        var ingest = new Ingest();

        Assert.Equal(
            ImportOutcome.RefusedPathOutsideEveryReportedRoot,
            await ingest.DeliverAsync(path: "/elsewhere/scene.mp4"));

        Assert.Empty(ingest.Library.Imported);
        Assert.Equal(
            ImportRefusalProjector.NoReportedRoot,
            Assert.Single((await ingest.StoredAsync()).InstanceSettings.ImportRefusals).Root);
    }

    private sealed class Ingest(bool hostImportReached = true, IReadOnlyList<string>? libraryRoots = null)
    {
        public FakeStore Store { get; } = new();

        public RecordingLibrary Library { get; } =
            new(hostImportReached, libraryRoots ?? ["/data", "/data2"]);

        public StubPaths Paths { get; } = new();

        public Task<ImportOutcome> DeliverAsync(
            string? root = WhisparrRoot,
            string path = ReportedPath,
            string? remoteId = null,
            RecordingLibrary? library = null)
            => ImportCores.Over(root, library ?? Library, Paths, Store)
                .IngestAsync(
                    new ImportCandidate(MetadataSource.StashDb, path, ReportedSize, remoteId),
                    TestContext.Current.CancellationToken);

        public Task<WhisparrSyncOptions> StoredAsync()
            => new OptionsStore(Store, NullLogger.Instance).LoadAsync(TestContext.Current.CancellationToken);
    }
}
