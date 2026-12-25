using System.Globalization;
using Microsoft.Extensions.Logging.Abstractions;
using WhisparrSync.Identity;
using WhisparrSync.Import;
using WhisparrSync.Options;
using WhisparrSync.Tests.TestSupport;

namespace WhisparrSync.Tests.Import;

// The assertions are over the paths each scan was asked to cover, not over how many scans ran: a
// coalescer that started one scan over one path would satisfy a count and cover nine files with
// nothing.
public sealed class FollowUpScanCoalescerTests
{
    private const int BatchDroppedEventId = 2109;

    private const int ScanUnavailableEventId = 2110;

    private const string WhisparrRoot = "/whisparr-media";
    private const long ReportedSize = 10;

    private static readonly DateTimeOffset Start = new(2026, 8, 31, 9, 0, 0, TimeSpan.Zero);

    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    [Fact]
    public async Task TenImportsInsideOneQuietPeriodStartOneScanCoveringAllTenPaths()
    {
        var ingest = new Ingest();
        var expected = new List<string>();

        for (var scene = 0; scene < 10; scene++)
        {
            var delivered = await ingest.DeliverAsync(scene);
            Assert.Equal(ImportOutcome.Imported, delivered.Outcome);
            expected.Add(delivered.Path);
            ingest.Clock.Advance(TimeSpan.FromMilliseconds(200));
        }

        ingest.Clock.Advance(FollowUpScanCoalescer.QuietPeriod);
        await ingest.FollowUp.FlushIfQuietAsync(ingest.Library, Ct);

        Assert.Equal(expected.Order(), Assert.Single(ingest.Library.Scans).Order());
    }

    // The control: a scan covers a path only because an import put it there.
    [Fact]
    public async Task AnIngestThatRegisteredNothingStartsNoScan()
    {
        var ingest = new Ingest();

        // Nothing on disk under any library root, so the candidate resolves to no file at all.
        Assert.Equal(ImportOutcome.RefusedNotFound, await ingest.DeliverMissingAsync());

        ingest.Clock.Advance(FollowUpScanCoalescer.QuietPeriod);
        await ingest.FollowUp.FlushIfQuietAsync(ingest.Library, Ct);
        await ingest.FollowUp.FlushAsync(ingest.Library, Ct);

        Assert.Empty(ingest.Library.Scans);
    }

    [Fact]
    public async Task ABatchIsNotStartedUntilItsQuietPeriodHasElapsed()
    {
        var ingest = new Ingest();
        await ingest.DeliverAsync(0);

        ingest.Clock.Advance(FollowUpScanCoalescer.QuietPeriod - TimeSpan.FromMilliseconds(1));
        await ingest.FollowUp.FlushIfQuietAsync(ingest.Library, Ct);
        Assert.Empty(ingest.Library.Scans);

        ingest.Clock.Advance(TimeSpan.FromMilliseconds(1));
        await ingest.FollowUp.FlushIfQuietAsync(ingest.Library, Ct);
        Assert.Single(ingest.Library.Scans);
    }

    // A further import restarts the quiet period, and the ceiling is what bounds a burst that never
    // falls quiet, in both what it holds and how long it waits.
    [Fact]
    public async Task ABatchReachingItsCeilingIsStartedWithoutWaitingToFallQuiet()
    {
        var library = new RecordingLibrary(reached: true, ["/data"]);
        var clock = new MovableClock(Start);
        var followUp = new FollowUpScanCoalescer(clock, NullLogger<FollowUpScanCoalescer>.Instance);

        for (var file = 0; file < FollowUpScanCoalescer.PendingCeiling; file++)
        {
            await followUp.NoteImportedAsync(
                library.Adds(string.Create(CultureInfo.InvariantCulture, $"/data/{file}.mp4")),
                library,
                Ct);
        }

        Assert.Equal(FollowUpScanCoalescer.PendingCeiling, Assert.Single(library.Scans).Count);

        // The batch was taken rather than copied: a flush straight afterwards has nothing left.
        await followUp.FlushAsync(library, Ct);
        Assert.Single(library.Scans);
    }

    // A file noted while a rename may be going on waits for the quiet period, however many are noted.
    [Fact]
    public async Task FilesNotedAroundARenameStartNoScanAtTheCeilingAndLaterFillSeveral()
    {
        var library = new RecordingLibrary(reached: true, ["/data"]);
        var followUp = new FollowUpScanCoalescer(
            new MovableClock(Start), NullLogger<FollowUpScanCoalescer>.Instance);

        for (var file = 0; file <= FollowUpScanCoalescer.PendingCeiling; file++)
        {
            followUp.Note(
                library.Adds(string.Create(CultureInfo.InvariantCulture, $"/data/{file}.mp4")));
        }

        Assert.Empty(library.Scans);
        await followUp.FlushAsync(library, Ct);
        Assert.Equal(
            [FollowUpScanCoalescer.PendingCeiling, 1], library.Scans.Select(paths => paths.Count));
    }

    // The take and the note cannot interleave, so no import is left uncovered by arriving as a window
    // closed.
    [Fact]
    public async Task AFileNotedAfterAFlushIsCoveredByTheNextOne()
    {
        var library = new RecordingLibrary(reached: true, ["/data"]);
        var clock = new MovableClock(Start);
        var followUp = new FollowUpScanCoalescer(clock, NullLogger<FollowUpScanCoalescer>.Instance);

        await followUp.NoteImportedAsync(library.Adds("/data/first.mp4"), library, Ct);
        await followUp.FlushAsync(library, Ct);
        await followUp.NoteImportedAsync(library.Adds("/data/second.mp4"), library, Ct);
        await followUp.FlushAsync(library, Ct);

        Assert.Equal(["/data/first.mp4"], library.Scans[0]);
        Assert.Equal(["/data/second.mp4"], library.Scans[1]);
        Assert.Equal(2, library.Scans.Count);
    }

    [Fact]
    public async Task APendingBatchIsDroppedRatherThanFlushedAndTheDropIsReportedOnce()
    {
        var library = new RecordingLibrary(reached: true, ["/data"]);
        var log = new CapturingLogger<FollowUpScanCoalescer>();
        var followUp = new FollowUpScanCoalescer(new MovableClock(Start), log);

        await followUp.NoteImportedAsync(library.Adds("/data/first.mp4"), library, Ct);
        await followUp.NoteImportedAsync(library.Adds("/data/second.mp4"), library, Ct);
        followUp.Drop();
        await followUp.FlushAsync(library, Ct);

        Assert.Empty(library.Scans);
        Assert.Single(log.Entries, entry => entry.EventId == BatchDroppedEventId);
    }

    [Fact]
    public void AShutdownWithNothingPendingReportsNoDrop()
    {
        var log = new CapturingLogger<FollowUpScanCoalescer>();
        new FollowUpScanCoalescer(new MovableClock(Start), log).Drop();

        Assert.DoesNotContain(log.Entries, entry => entry.EventId == BatchDroppedEventId);
    }

    // The host's bulk data route serves the stored blob whole, so the pending batch must never reach it.
    [Fact]
    public async Task ABurstOfImportsLeavesTheStoredBlobByteIdenticalToOneImports()
    {
        var ingest = new Ingest();
        await ingest.SeedAsync();

        await ingest.DeliverAsync(0);
        var afterOne = await ingest.Store.GetAllAsync(Ct);

        for (var scene = 1; scene < 10; scene++)
        {
            await ingest.DeliverAsync(scene);
        }

        ingest.Clock.Advance(FollowUpScanCoalescer.QuietPeriod);
        await ingest.FollowUp.FlushIfQuietAsync(ingest.Library, Ct);

        Assert.Single(ingest.Library.Scans);
        Assert.Equal(afterOne, await ingest.Store.GetAllAsync(Ct));
    }

    // The refusals are for paths outside every declared root, which no successful import clears.
    [Fact]
    public async Task IdentifiedImportsMixedWithRefusalsKeepOneStoredKeyThatDoesNotGrow()
    {
        var ingest = new Ingest();

        await DeliverMixedAsync(ingest, 10, 29);
        var early = await ingest.Store.GetAllAsync(Ct);

        await DeliverMixedAsync(ingest, 30, 99);
        var late = await ingest.Store.GetAllAsync(Ct);

        Assert.Equal([OptionsStore.Key], late.Keys);
        Assert.Equal(early[OptionsStore.Key].Length, late[OptionsStore.Key].Length);
    }

    private static async Task DeliverMixedAsync(Ingest ingest, int first, int last)
    {
        for (var scene = first; scene <= last; scene++)
        {
            var remoteId = string.Create(CultureInfo.InvariantCulture, $"scene-{scene}");
            Assert.Equal(ImportOutcome.Imported, (await ingest.DeliverAsync(scene, remoteId)).Outcome);
            Assert.Equal(
                ImportOutcome.RefusedPathOutsideEveryReportedRoot,
                await ingest.DeliverOutsideEveryRootAsync(scene, remoteId));
        }
    }

    [Fact]
    public async Task ABatchTheHostsScanServiceCannotTakeIsReportedOnce()
    {
        var library = new RecordingLibrary(reached: true, ["/data"]) { FollowUpScanIsReachable = false };
        var log = new CapturingLogger<FollowUpScanCoalescer>();
        var followUp = new FollowUpScanCoalescer(new MovableClock(Start), log);

        await followUp.NoteImportedAsync(library.Adds("/data/first.mp4"), library, Ct);
        await followUp.FlushAsync(library, Ct);

        Assert.Empty(library.Scans);
        Assert.Single(log.Entries, entry => entry.EventId == ScanUnavailableEventId);
    }

    private sealed class Ingest
    {
        public FakeStore Store { get; } = new();

        public MovableClock Clock { get; } = new(Start);

        public RecordingLibrary Library { get; } = new(reached: true, ["/data"]);

        public StubPaths Paths { get; } = new();

        public FollowUpScanCoalescer FollowUp => _followUp ??= new(Clock, NullLogger<FollowUpScanCoalescer>.Instance);

        private FollowUpScanCoalescer? _followUp;

        public Task SeedAsync()
            => new OptionsStore(Store, NullLogger.Instance).SaveAsync(
                new WhisparrSyncOptions { CallbackHost = "http://cove:5073" },
                Ct);

        public async Task<(string Path, ImportOutcome Outcome)> DeliverAsync(int scene, string? remoteId = null)
        {
            var reported = string.Create(CultureInfo.InvariantCulture, $"{WhisparrRoot}/{scene}.mp4");
            var verified = string.Create(CultureInfo.InvariantCulture, $"/data/{scene}.mp4");
            Paths.Present[verified] = ReportedSize;

            return (verified, await IngestAsync(reported, remoteId));
        }

        public Task<ImportOutcome> DeliverMissingAsync() => IngestAsync(WhisparrRoot + "/absent.mp4");

        public Task<ImportOutcome> DeliverOutsideEveryRootAsync(int scene, string remoteId)
            => IngestAsync(string.Create(CultureInfo.InvariantCulture, $"/undeclared/{scene}.mp4"), remoteId);

        private Task<ImportOutcome> IngestAsync(string reportedPath, string? remoteId = null)
            => ImportCores.Over(
                    WhisparrRoot, Library, Paths, Store, followUp: FollowUp)
                .IngestAsync(
                    new ImportCandidate(
                        MetadataSource.StashDb, reportedPath, ReportedSize, remoteId),
                    Ct);
    }
}
