using Microsoft.Extensions.Logging.Abstractions;
using WhisparrSync.Identity;
using WhisparrSync.Import;
using WhisparrSync.Linking;
using WhisparrSync.Renaming;
using WhisparrSync.Setup;
using WhisparrSync.Tests.TestSupport;

namespace WhisparrSync.Tests.Import;

// What an import leaves to do for a scene whose file Renamer may rename. The library folder is spelled
// the same in Cove and on the instance.
public sealed class ImportCoreRenamerTests
{
    private const string Root = "/data";
    private const string RemoteId = "e1a5c0d2-0000-4000-8000-000000000004";
    private const long Size = 10;

    private const string InTheLibrary = Root + "/per-studio/Scene.2026.mp4";
    private const string InTheTree = Root + "/.wsync/" + RemoteId + "/Scene.2026.mp4";
    private const string LinkInTheTree = Root + "/.wsync/" + RemoteId + "/38-100.mp4";
    private const string PlacedFromTheTree = Root + "/Scene.2026.mp4";

    private static readonly FileIdentity TheDownload = new(0x38, 0x100);
    private static readonly DateTimeOffset Changed = new(2026, 1, 1, 0, 0, 0, TimeSpan.Zero);

    private static CancellationToken TestCt => TestContext.Current.CancellationToken;

    // Whisparr records it under the library's own name, which Renamer changes. The scan waits, because
    // the job that links the scene notes the file for it.
    [Fact]
    public async Task ADownloadOutsideTheTreeIsLeftToBeLinkedAndNotYetScanned()
    {
        var ingest = new Ingest(RenamerHost.WithRenamer().Presence);
        ingest.Links.AnswerNothingFor(LinkInTheTree);

        Assert.Equal(ImportOutcome.Imported, await ingest.DeliverAsync(InTheLibrary));

        var batch = Assert.Single(ingest.StartedLinking());
        var download = Assert.Single(batch);
        Assert.Equal((1, RemoteId), (download.VideoId, download.RemoteId));
        Assert.Equal(InTheLibrary, ingest.Library.FilePaths[download.FileId]);
        Assert.Empty(await ingest.ScannedAsync());
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task WithRenamerNotActiveADownloadIsOnlyScanned(bool installedAndDisabled)
    {
        var ingest = new Ingest(
            installedAndDisabled ? await RenamerHost.PresenceAsync(RenamerState.Disabled) : RenamerHost.WithoutRenamer().Presence);

        await ingest.DeliverAsync(InTheLibrary);

        Assert.Empty(ingest.StartedLinking());
        Assert.Equal([InTheLibrary], await ingest.ScannedAsync());
    }

    // Whisparr already records the name in the tree.
    [Fact]
    public async Task ADownloadThatArrivedInTheTreeIsNotLinkedAgain()
    {
        var ingest = new Ingest(RenamerHost.WithRenamer().Presence);
        ingest.Links.AnswerLink(PlacedFromTheTree, LinkOutcome.Linked);

        Assert.Equal(ImportOutcome.Imported, await ingest.DeliverAsync(InTheTree));

        Assert.Empty(ingest.StartedLinking());
        Assert.Equal([PlacedFromTheTree], await ingest.ScannedAsync());
    }

    // The backstop reads the delivery's own record later, and the record at its mark on every pass.
    [Theory]
    [InlineData(true, false)]
    [InlineData(false, true)]
    public async Task ARecordOfADownloadAlreadyLinkedOrAlreadyReadStartsNoSecondLink(
        bool linked, bool readByAnEarlierPass)
    {
        var ingest = new Ingest(RenamerHost.WithRenamer().Presence);
        ingest.Library.ExistingIdentities.Add((1, "https://stashdb.org/graphql", RemoteId));
        ingest.Library.Holds(InTheLibrary, 1);
        if (linked)
        {
            ingest.Links.PlaceLink(LinkInTheTree, InTheLibrary);
        }

        Assert.Equal(
            ImportOutcome.AlreadyHeld,
            await ingest.DeliverAsync(InTheLibrary, readByAnEarlierPass));

        Assert.Empty(ingest.StartedLinking());
    }

    private sealed class Ingest
    {
        private readonly FollowUpScanCoalescer _scan = new(
            TimeProvider.System, NullLogger<FollowUpScanCoalescer>.Instance);

        private readonly PresentPaths _paths = new(Size);
        private readonly List<IReadOnlyList<DownloadToLink>> _started = [];
        private readonly RenamerFollowUp _renamer;

        public Ingest(RenamerPresence renamer)
        {
            _renamer = new RenamerFollowUp(renamer, _started.Add);
            Links.Place(InTheLibrary, TheDownload, Changed);
            Links.Place(InTheTree, TheDownload, Changed);
        }

        public RecordingLibrary Library { get; } = new(reached: true, [Root]);

        public RecordingTreeLinkPort Links { get; } = new();

        public Task<ImportOutcome> DeliverAsync(string reportedPath, bool readByAnEarlierPass = false)
            => ImportCores.Over(
                    Root, Library, _paths, new FakeStore(), links: Links, followUp: _scan, renamer: _renamer)
                .IngestAsync(
                    new ImportCandidate(MetadataSource.StashDb, reportedPath, Size, RemoteId)
                    {
                        ReadByAnEarlierPass = readByAnEarlierPass,
                    },
                    TestCt);

        public List<IReadOnlyList<DownloadToLink>> StartedLinking()
        {
            _renamer.StartLinking();
            return _started;
        }

        public async Task<IReadOnlyList<string>> ScannedAsync()
        {
            await _scan.FlushAsync(Library, TestCt);
            return [.. Library.Scans.SelectMany(paths => paths)];
        }
    }
}
