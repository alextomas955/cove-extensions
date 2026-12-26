using System.Runtime.CompilerServices;
using System.Text.Json.Nodes;
using Microsoft.Extensions.Logging.Abstractions;
using WhisparrSync.Connection;
using WhisparrSync.Contracts;
using WhisparrSync.Identity;
using WhisparrSync.Import;
using WhisparrSync.Library;
using WhisparrSync.Monitoring;
using WhisparrSync.Options;
using WhisparrSync.Tests.TestSupport;
using WhisparrSync.Whisparr;

namespace WhisparrSync.Tests.Invariants;

// The invariant each case carries as a trait, so a run can be filtered to one of them.
internal static class SafetyInvariant
{
    public const string Trait = "Invariant";

    public const string NothingMovedOrDeleted = "nothing moved or deleted in a Whisparr root";

    public const string NoAutoRetriedGrab = "a grab verb is never auto-retried";

    public const string OnlyAnExplicitSearchGrabs = "only an explicit search grabs";

    public const string EveryMutationIsOriginTagged = "every mutation is origin-tagged and idempotent";

    public const string NothingGrowsWithTheLibrary = "nothing stored or returned grows with the library";
}

// The safety invariants reachable by driving this product, over doubles that record every
// request's arguments. Which of them search is in SearchRuleTests.
public sealed class SafetyInvariantTests
{
    // The backstop's own reading is asserted first: a pass that walked nowhere would leave an empty
    // log, and an empty log satisfies every emptiness assertion below it.
    [Fact]
    [Trait(SafetyInvariant.Trait, SafetyInvariant.NothingMovedOrDeleted)]
    public async Task AWholeIngestAndABackstopPassLeaveOnlyReadClassCallsBehind()
    {
        using var ingest = new Ingest();

        Assert.Equal(ImportOutcome.Imported, await ingest.DeliverAsync(Ingest.ReportedPath));
        Assert.Equal(
            ImportOutcome.RefusedPathOutsideEveryReportedRoot,
            await ingest.DeliverAsync(Ingest.PathUnderNoReportedRoot));
        Assert.Equal(ImportOutcome.RefusedNotFound, await ingest.DeliverAsync(Ingest.PathOnNoDisk));
        Assert.Equal(
            ImportOutcome.RefusedAmbiguous, await ingest.DeliverAsync(Ingest.PathUnderTwoLibraryRoots));

        var pass = await ingest.BackstopAsync();
        Assert.Equal(BackstopPassOutcome.Walked, pass.Outcome);
        Assert.Contains("/data/backstop.mp4", ingest.Library.Imported.Select(one => one.Path));

        Assert.NotEmpty(ingest.Client.Verbs);
        Assert.All(
            ingest.Client.Verbs,
            verb => Assert.Equal(WhisparrVerbClass.Read, OutboundSeam.VerbClassByMember[verb]));

        // The arguments rather than the count. A request that acts on the instance carries a body and
        // names what it acts on, and neither is present on anything this path sent.
        Assert.All(
            ingest.Client.IdAndBodyCalls,
            call =>
            {
                Assert.Equal(Ingest.BaseAddress, call.BaseAddress);
                Assert.Null(call.Id);
                Assert.Null(call.Body);
            });
        Assert.All(
            ingest.Client.Histories,
            call =>
            {
                Assert.Equal(Ingest.BaseAddress, call.BaseAddress);
                Assert.Equal(Ingest.ApiKey, call.ApiKey);
                Assert.Equal(BackstopPass.PageSize, call.PageSize);
            });
    }

    [Fact]
    [Trait(SafetyInvariant.Trait, SafetyInvariant.NothingMovedOrDeleted)]
    public async Task ReplayingOneDeliveryMutatesNoPathAndCreatesNothingTheSecondTime()
    {
        using var ingest = new Ingest();

        Assert.Equal(
            ImportOutcome.Imported, await ingest.DeliverAsync(Ingest.ReportedPath, Ingest.RemoteId));
        var probesAfterTheFirst = ingest.Paths.Probes;

        // The state the second delivery meets: the host registered the file, which is what the live
        // dedupe reads back.
        ingest.Library.Holds(Ingest.VerifiedPath, Ingest.HeldVideoId);

        Assert.Equal(
            ImportOutcome.AlreadyHeld, await ingest.DeliverAsync(Ingest.ReportedPath, Ingest.RemoteId));

        Assert.Equal((Ingest.VerifiedPath, (int?)null), Assert.Single(ingest.Library.Imported));
        Assert.Single(ingest.Library.Stamped);
        Assert.Empty(ingest.Library.Detached);

        // The second delivery derived its answer rather than remembering the first's.
        Assert.True(ingest.Paths.Probes > probesAfterTheFirst);
    }

    // The composition is compared as text, so a re-run is proved to send what the first run sent.
    // The already-held count is the load-bearing one: a second offer counted as registered would be
    // a duplicate this product created and then reported as work.
    [Fact]
    [Trait(SafetyInvariant.Trait, SafetyInvariant.EveryMutationIsOriginTagged)]
    public async Task OfferingTheSameLibraryTwiceComposesTheSameRequestAndRegistersNothingAgain()
    {
        Assert.Equal(
            ComposedBody.Of(WhisparrBodyProjector.AddScene(SyncScene, monitored: false, SyncDefaults)).ToJsonString(),
            ComposedBody.Of(WhisparrBodyProjector.AddScene(SyncScene, monitored: false, SyncDefaults)).ToJsonString());

        var held = new HashSet<string>(StringComparer.Ordinal);
        var offered = new List<string>();

        async Task<SyncLibraryRun> RunOnceAsync()
            => await SyncLibraryPlanner.RunAsync(
                new SyncLibrarySource(
                    Streamed,
                    row => row.RemoteId!,
                    (row, _) => { offered.Add(row.RemoteId!); return Task.FromResult(SyncRegistration.Offered(held.Add(row.RemoteId!) ? SceneAccepted : SceneAlreadyHeld)); }),
                new SyncLibraryWalk(),
                new RecordingJobProgress(),
                TestCt);

        var first = await RunOnceAsync();
        var second = await RunOnceAsync();

        Assert.Equal(OfferedLibrary.Length, first.Registered);
        Assert.Equal(0, first.AlreadyHeld);

        Assert.Equal(0, second.Registered);
        Assert.Equal(OfferedLibrary.Length, second.AlreadyHeld);
        Assert.Equal(0, second.Refused);
        Assert.Equal(0, second.Monitored);

        Assert.Equal([.. OfferedLibrary, .. OfferedLibrary], offered);
    }

    private const string SyncScene = "023bacff-8d1d-4f27-bac5-bdaf833f5616";

    private const string SecondSyncScene = "3c0a6b21-9f7d-4c58-a3e2-71b0d4f5e8a9";

    private const string ThirdSyncScene = "7b1e4d90-2c3a-4f81-95d6-0a8b7c6e5f43";

    // The library both runs walk, in the order the stream yields it.
    private static readonly string[] OfferedLibrary = [SyncScene, SecondSyncScene, ThirdSyncScene];

    // Streamed the way the run's own identifier port hands it over.
    private static async IAsyncEnumerable<LibrarySceneInFolder> Streamed(
        [EnumeratorCancellation] CancellationToken ct)
    {
        foreach (var identity in OfferedLibrary)
        {
            ct.ThrowIfCancellationRequested();
            yield return new LibrarySceneInFolder(null, identity);
            await Task.Yield();
        }
    }

    private static AddDefaults SyncDefaults => new(4, "/config/library");

    // What one instance answered a scene it took, and one it already held.
    private static WhisparrResponse SceneAccepted
        => RecordingWhisparrClient.Json(
            201, ProbeFixtures.Read("whisparr-v5-5.0.0.320-scene-add-accepted.json"));

    private static WhisparrResponse SceneAlreadyHeld
        => RecordingWhisparrClient.Json(
            400, ProbeFixtures.Read("whisparr-v5-5.0.0.320-scene-add-already-held.json"));

    private static CancellationToken TestCt => TestContext.Current.CancellationToken;

    // The whole ingest path over doubles, with one recorder at the outbound seam. The reported-root
    // read, the ingest core and the backstop pass are the shipped types, so every request they make
    // leaves through the one recorded client.
    private sealed class Ingest : IDisposable
    {
        public const string ApiKey = "5f5f5f5f5f5f5f5f5f5f5f5f5f5f5f5f";
        public const string RemoteId = "e1a5c0d2-0000-4000-8000-000000000008";
        public const int HeldVideoId = 1;

        // A reported file present under exactly one host library root.
        public const string ReportedPath = WhisparrRoot + "/scene.mp4";

        // Where the guard resolves ReportedPath to.
        public const string VerifiedPath = FirstLibraryRoot + "/scene.mp4";

        // A reported file the instance declares no root for.
        public const string PathUnderNoReportedRoot = "/elsewhere/scene.mp4";

        // A reported file no candidate for which is on disk.
        public const string PathOnNoDisk = WhisparrRoot + "/absent.mp4";

        // A reported file present under both host library roots.
        public const string PathUnderTwoLibraryRoots = WhisparrRoot + "/twice.mp4";

        public static readonly Uri BaseAddress = new(Address + "/");

        private const string Address = "http://whisparr:6969";
        private const string WhisparrRoot = "/whisparr-media";
        private const string FirstLibraryRoot = "/data";
        private const string SecondLibraryRoot = "/data2";
        private const string BackstopTail = "/backstop.mp4";
        private const long FileSize = 10;

        private static readonly DateTimeOffset Now = new(2026, 8, 31, 9, 0, 0, TimeSpan.Zero);

        private readonly OptionsStore _options;
        private readonly FollowUpScanCoalescer _followUp;
        private readonly ReportedRootPort _reportedRoots;
        private readonly ExtensionTables _tables = new ExtensionTables().Holding(Address, ApiKey);

        public Ingest()
        {
            Client = new RecordingWhisparrClient(new WhisparrBinding(Ingest.BaseAddress, ApiKey))
                .ReadingStashDb();
            Client.Answering(
                nameof(IWhisparrClient.ReadRootFoldersAsync),
                RecordingWhisparrClient.Json(
                    200, new JsonArray(new JsonObject { ["path"] = WhisparrRoot }).ToJsonString()));
            Client.Answering(
                nameof(IWhisparrClient.ReadHistoryAsync),
                HistoryNaming(BackstopTail),
                RecordingWhisparrClient.Json(200, """{"records":[]}"""));

            _options = new OptionsStore(Store, NullLogger.Instance);
            _options
                .SaveAsync(
                    new WhisparrSyncOptions
                    {
                        Connection = new WhisparrSyncConnection
                        {
                            BackstopWatermarkUtc = Now.AddHours(-1),
                        },
                    },
                    TestCt)
                .GetAwaiter()
                .GetResult();

            var clock = new FixedClock(Now);
            _followUp = new FollowUpScanCoalescer(clock, NullLogger<FollowUpScanCoalescer>.Instance);
            _reportedRoots = new ReportedRootPort(
                TestWhisparrClient.SourceOf(Client),
                _tables.Credentials,
                new ReportedRootCache(clock),
                NullLogger<ReportedRootPort>.Instance);
        }

        public FakeStore Store { get; } = new();

        public RecordingWhisparrClient Client { get; }

        public RecordingLibrary Library { get; } =
            new(reached: true, [FirstLibraryRoot, SecondLibraryRoot]);

        public StubPaths Paths { get; } =
            new()
            {
                Present =
                {
                    [VerifiedPath] = FileSize,
                    [FirstLibraryRoot + BackstopTail] = FileSize,
                    [FirstLibraryRoot + "/twice.mp4"] = FileSize,
                    [SecondLibraryRoot + "/twice.mp4"] = FileSize,
                },
            };

        public Task<ImportOutcome> DeliverAsync(string reportedPath, string? remoteId = null)
            => Core().IngestAsync(
                new ImportCandidate(
                    MetadataSource.StashDb, reportedPath, FileSize, remoteId),
                TestCt);

        // The one gate every write in a case goes through, as the container has it.
        public OptionsWriteGate Gate { get; } = new(NullLogger<OptionsWriteGate>.Instance);

        public void Dispose() => _tables.Dispose();

        public Task<BackstopPassResult> BackstopAsync()
            => new BackstopPass(
                    new WhisparrAccess(
                        _options,
                        _tables.NewCredentials(),
                        TestWhisparrClient.SourceOf(Client),
                        new MetadataSourcePort(NullLogger<MetadataSourcePort>.Instance),
                        SetupHolds.HoldingNothing(),
                        NullLogger.Instance),
                    Gate,
                    Core(),
                    new FixedClock(Now),
                    ImportCores.FollowingUp(_followUp),
                    Library,
                    new BackstopRefusalTrail())
                .RunAsync(TestCt);

        // One page holding one import record, naming a file below the reporting root.
        private static WhisparrResponse HistoryNaming(string tail)
            => RecordingWhisparrClient.Json(
                200,
                new JsonObject
                {
                    ["records"] = new JsonArray(
                        new JsonObject
                        {
                            ["eventType"] = HistoryProjector.ImportedEventType,
                            ["date"] = Now.ToString("O"),
                            ["data"] = new JsonObject { ["importedPath"] = WhisparrRoot + tail },
                        }),
                }.ToJsonString());

        private ImportCore Core()
            => new ImportCore(
                _reportedRoots,
                Library,
                new ImportFilesystem(Paths, new RecordingTreeLinkPort()),
                new OptionsWriting(_options, Gate),
                ImportCores.FollowingUp(_followUp),
                TestProviderCatalogues.EverySource(),
                NullLogger.Instance);
    }

    // Whisparr lists every scene of a studio at once and has no page of them. A read for each card would
    // send one request more for each scene it lists. The last request asks StashDB for its scene count.
    [Fact]
    [Trait(SafetyInvariant.Trait, SafetyInvariant.NothingGrowsWithTheLibrary)]
    public async Task APageCostsOneReadOfEachListAndNoneForACard()
    {
        await using var host = await ExampleLibrary.StartAsync(held: false);
        var scenes = Enumerable.Range(0, 40).Select(at => $"scene-{at}").ToList();
        host.Whisparr.HoldsStudio(ExampleLibrary.Studio);
        foreach (var scene in scenes)
        {
            host.Whisparr.Holds(host.Whisparr.Knows(scene, ExampleLibrary.Studio));
        }

        foreach (var owned in scenes.Take(10))
        {
            await host.Library.SceneAsync(owned, studioId: 1);
        }

        foreach (var excluded in scenes.Skip(10).Take(7))
        {
            host.Whisparr.Exclusions.Add(new JsonObject { ["foreignId"] = excluded, ["reason"] = "manual" });
        }

        // The checks of the setup are read once and held, so they are no cost of the page.
        await host.GetAsync<SetupCheckView>("setup");
        host.Whisparr.Forget();

        var page = await host.GetAsync<MissingPageView>("entity/studio/1/missing");

        Assert.Equal(scenes.Skip(17).Order(), page.Cards.Select(card => card.ProviderSceneId).Order());
        Assert.Equal(
            ["GET exclusions", "GET queue", $"GET studio/{ExampleLibrary.Studio}/works", "POST /graphql"],
            host.Whisparr.Requests.Select(sent => sent.ToString()).Order());
    }
}
