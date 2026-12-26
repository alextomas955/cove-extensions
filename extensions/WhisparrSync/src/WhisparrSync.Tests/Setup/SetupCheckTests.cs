using Cove.Core.Interfaces;
using Microsoft.Extensions.Logging.Abstractions;
using WhisparrSync.Addressing;
using WhisparrSync.Connection;
using WhisparrSync.Contracts;
using WhisparrSync.Import;
using WhisparrSync.Linking;
using WhisparrSync.Options;
using WhisparrSync.Providers;
using WhisparrSync.Setup;
using WhisparrSync.Tests.TestSupport;
using WhisparrSync.Whisparr;

namespace WhisparrSync.Tests.Setup;

// An instance set up as required, over a real library folder, changed one fact per case.
public sealed class SetupCheckTests : IDisposable
{
    private const string WhisparrRoot = "/data";

    private const string SampleUnderTheRoot = "Blue Harbor/scene.mp4";

    // The size matches the sample's. A different one stops the candidate resolving.
    private const string HoldingTheSample = """
        {"parent":"/data/","directories":[],
         "files":[{"path":"/data/Blue Harbor/scene.mp4","name":"scene.mp4","size":41,"type":"file"}]}
        """;

    private const string MediaManagementFixture = "whisparr-v5-5.0.0.320-media-management.json";

    // Synthetic and authorises nothing: no request is sent to a metadata server here.
    private const string SomeKey = "0e2e0e2e0e2e0e2e0e2e0e2e0e2e0e2e";

    private readonly string _library =
        Directory.CreateTempSubdirectory("wsync-setup-").FullName.Replace('\\', '/');

    private readonly RecordingWhisparrClient _instance = new RecordingWhisparrClient()
        .ReadingStashDb()
        .Answering(
            nameof(IWhisparrClient.ReadRootFoldersAsync),
            RecordingWhisparrClient.Json(200, """[{"id":1,"path":"/data","accessible":true}]"""))
        .Answering(
            nameof(IWhisparrClient.ReadInstanceFolderAsync),
            RecordingWhisparrClient.Json(200, HoldingTheSample))
        .Answering(
            nameof(IWhisparrClient.ReadNamingSettingsAsync),
            RecordingWhisparrClient.Json(200, RecordingWhisparrClient.LeavesNamesAlone))
        .Answering(
            nameof(IWhisparrClient.ReadMediaManagementAsync),
            RecordingWhisparrClient.Json(200, ProbeFixtures.Read(MediaManagementFixture)))
        .Answering(
            nameof(IWhisparrClient.ListNotificationsAsync),
            RecordingWhisparrClient.Json(
                200, RegisteringInstance.ListHolding("http://cove.test/api/extensions/x/callback")))
        .Answering(
            nameof(IWhisparrClient.ReadHostSettingsAsync),
            RecordingWhisparrClient.Json(200, """{"whisparrMonitorNewItems":true}"""));

    private readonly CoveConfiguration _cove = Serving("https://stashdb.org/graphql");

    private string _coveRoot;

    private CredentialPort _credentials = ExtensionTables.HoldingTheTestInstance();

    private StatusRecordingHandler _status = StatusRecordingHandler.Reporting("5.0.0.320");

    private bool _sampleHeld = true;

    private ITreeLinkPort _links = new TreeLinkPort();

    // Shared across readings, as the singletons are in production.
    private readonly FolderAgreementCache _agreements = new(TimeProvider.System);

    private readonly MetadataSourcePort _sources = new(NullLogger<MetadataSourcePort>.Instance);

    private readonly OptionsWriteGate _gate = new(NullLogger<OptionsWriteGate>.Instance);

    private readonly OptionsStore _options = new(new FakeStore(), NullLogger.Instance);

    private readonly CapturingLogger<SetupCheckTests> _log = new();

    private RenamerPresence _renamer = RenamerHost.WithoutRenamer().Presence;

    public SetupCheckTests() => _coveRoot = _library;

    private static CancellationToken TestCt => TestContext.Current.CancellationToken;

    public void Dispose()
    {
        _gate.Dispose();
        Directory.Delete(_library, recursive: true);
    }

    // Also the real write: the tree is made, its ignore file written, a second name made for that
    // file and taken away again, so the tree holds only what a run would leave in it.
    [Fact]
    public async Task AnInstanceSetUpAsRequiredPassesEveryCheckAndTheProbeNameIsGone()
    {
        var reading = await RunAsync();

        Assert.True(reading.View.Ready);
        Assert.Equal(
            [
                (SetupCheckKind.Connection, (string?)null),
                (SetupCheckKind.MetadataSource, null),
                (SetupCheckKind.MetadataServer, null),
                (SetupCheckKind.RootFolders, WhisparrRoot),
                (SetupCheckKind.Renaming, null),
                (SetupCheckKind.HardLinks, null),
                (SetupCheckKind.LibraryWritable, _library),
                (SetupCheckKind.Callback, null),
                (SetupCheckKind.MonitorNewItems, null),
            ],
            reading.View.Items.Select(item => (item.Kind, item.Subject)));
        Assert.All(reading.View.Items, item => Assert.Equal(SetupCheckState.Passed, item.State));
        Assert.Equal((1000, 100), (reading.View.MaxSelected, reading.View.MaxSearched));
        Assert.Equal(
            [".coveignore"],
            Directory.EnumerateFiles(_library, "*", SearchOption.AllDirectories).Select(Path.GetFileName));
    }

    // A reinstalled Whisparr answers at the same address with the other source locked, and Cove has
    // no metadata server for that one.
    [Fact]
    public async Task ACheckReadsTheSourceAgainAfterAnotherInstanceTookTheAddress()
    {
        Assert.True((await RunAsync()).View.Ready);
        _instance.Answering(
            nameof(IWhisparrClient.ReadMetadataSourceAsync),
            RecordingWhisparrClient.Json(200, """{"sceneMetadataSource":"tpdb","locked":true}"""));

        var reading = await RunAsync();

        Assert.NotEqual(SetupCheckState.Passed, Single(reading, SetupCheckKind.MetadataServer).State);
    }

    [Fact]
    public async Task NoStoredConnectionFailsTheConnectionCheckAndRunsNothingElse()
    {
        using var empty = new ExtensionTables();
        _credentials = empty.Credentials;

        var reading = await RunAsync();

        AssertStoppedAtTheConnection(reading, SetupFailureReason.NotConfigured);
        Assert.Empty(_status.Calls);
    }

    [Theory]
    [InlineData("key", SetupFailureReason.KeyRejected)]
    [InlineData("nothing", SetupFailureReason.Unreachable)]
    [InlineData("3.0.0.1", SetupFailureReason.VersionNotManaged)]
    [InlineData("", SetupFailureReason.NotWhisparr)]
    public async Task AConnectionThatFailsNamesWhyAndRunsNothingElse(
        string answer, SetupFailureReason reason)
    {
        _status = answer switch
        {
            "key" => StatusRecordingHandler.RejectingTheKey(),
            "nothing" => StatusRecordingHandler.ReachingNothing(),
            _ => StatusRecordingHandler.Reporting(answer),
        };

        AssertStoppedAtTheConnection(await RunAsync(), reason);
    }

    [Fact]
    public async Task AnUnreadMetadataSourceFailsItsCheck()
    {
        _instance.Answering(
            nameof(IWhisparrClient.ReadMetadataSourceAsync), RecordingWhisparrClient.Json(500, ""));

        var reading = await RunAsync();

        Assert.Equal(
            Failed(SetupCheckKind.MetadataSource, SetupFailureReason.SourceUnread),
            Single(reading, SetupCheckKind.MetadataSource));
        Assert.Equal(SetupCheckState.NotRun, Single(reading, SetupCheckKind.MetadataServer).State);
    }

    // The instance reads StashDB, so a ThePornDB server is no server for it.
    [Theory]
    [InlineData(null)]
    [InlineData("https://theporndb.net/graphql")]
    public async Task NoCoveMetadataServerForTheInstancesSourceWarnsAndTheSetupStaysReady(
        string? servedEndpoint)
    {
        _cove.Scraping.MetadataServers.Clear();
        if (servedEndpoint is not null)
        {
            _cove.Scraping.MetadataServers.AddRange(Serving(servedEndpoint).Scraping.MetadataServers);
        }

        var reading = await RunAsync();

        Assert.Equal(
            Warned(SetupCheckKind.MetadataServer, SetupFailureReason.NoMetadataServer),
            Single(reading, SetupCheckKind.MetadataServer));
        Assert.True(reading.View.Ready);
    }

    [Theory]
    [InlineData("""{"whisparrMonitorNewItems":false}""", SetupFailureReason.MonitorNewItemsOff)]
    [InlineData("{}", SetupFailureReason.MonitorNewItemsUnreadable)]
    [InlineData("""{"whisparrMonitorNewItems":"false"}""", SetupFailureReason.MonitorNewItemsUnreadable)]
    public async Task MonitorNewItemsOffOrUnreadWarnsAndTheSetupStaysReady(
        string body, SetupFailureReason reason)
    {
        _instance.Answering(
            nameof(IWhisparrClient.ReadHostSettingsAsync), RecordingWhisparrClient.Json(200, body));

        var reading = await RunAsync();

        Assert.Equal(
            Warned(SetupCheckKind.MonitorNewItems, reason),
            Single(reading, SetupCheckKind.MonitorNewItems));
        Assert.True(reading.View.Ready);
    }

    // With no root to agree with, no library path agreed, so the write check has nothing to write
    // under.
    [Theory]
    [InlineData(500, "", SetupFailureReason.RootsUnreadable)]
    [InlineData(200, "[]", SetupFailureReason.NoRootFolders)]
    public async Task RootsThatCannotBeComparedFailOnceAndLeaveTheWriteCheckUnrun(
        int status, string body, SetupFailureReason reason)
    {
        _instance.Answering(
            nameof(IWhisparrClient.ReadRootFoldersAsync), RecordingWhisparrClient.Json(status, body));

        var reading = await RunAsync();

        Assert.Equal(
            Failed(SetupCheckKind.RootFolders, reason), Single(reading, SetupCheckKind.RootFolders));
        Assert.Equal(
            SetupCheckState.NotRun, Single(reading, SetupCheckKind.LibraryWritable).State);
    }

    // The refusal is recorded where the settings page offers a library path a Whisparr path,
    // because no run can start to record it while the check fails.
    [Fact]
    public async Task ARootNoLibraryPathAgreesWithFailsSaysWhyAndOffersThatPathAWhisparrPath()
    {
        _sampleHeld = false;

        var reading = await RunAsync();

        Assert.Equal(
            Failed(SetupCheckKind.RootFolders, SetupFailureReason.RootNotInCoveLibrary) with
            {
                Subject = WhisparrRoot,
                Agreement = FolderAgreementRefusal.NoFileToProbeWith,
            },
            Single(reading, SetupCheckKind.RootFolders));
        Assert.Equal(
            [(_library, FolderAgreementRefusal.NoFileToProbeWith)],
            (await _options.LoadAsync(TestCt)).InstanceSettings.OutboundRefusals
                .Select(entry => (entry.Root, entry.Refusal)));
    }

    // A refused agreement is otherwise held for minutes, so a fix the person just made would still
    // read as failed.
    [Fact]
    public async Task ACheckAgainReadsTheAgreementAgainAndTakesTheSettledRefusalOffTheSettingsPage()
    {
        _sampleHeld = false;
        Assert.False((await RunAsync()).View.Ready);
        Assert.NotEmpty((await _options.LoadAsync(TestCt)).InstanceSettings.OutboundRefusals);

        _sampleHeld = true;
        var reading = await RunAsync();

        Assert.Equal(SetupCheckState.Passed, Single(reading, SetupCheckKind.RootFolders).State);
        Assert.Empty((await _options.LoadAsync(TestCt)).InstanceSettings.OutboundRefusals);
    }

    // Moving the last file off a library path leaves nothing to establish the agreement with again,
    // and a run that would take back the name the file left behind must still be able to start.
    [Fact]
    public async Task AnAgreementOutlivesTheFileItWasEstablishedWith()
    {
        Assert.True((await RunAsync()).View.Ready);

        _sampleHeld = false;
        var reading = await RunAsync();

        Assert.Equal(SetupCheckState.Passed, Single(reading, SetupCheckKind.RootFolders).State);
    }

    [Theory]
    [InlineData("""{"autoRenameFolders":true,"copyUsingHardlinks":true}""", SetupCheckKind.Renaming, SetupFailureReason.RenameFoldersOn)]
    [InlineData("""{"copyUsingHardlinks":true}""", SetupCheckKind.Renaming, SetupFailureReason.RenameFoldersUnreadable)]
    [InlineData("""{"autoRenameFolders":false,"copyUsingHardlinks":false}""", SetupCheckKind.HardLinks, SetupFailureReason.HardLinksOff)]
    public async Task AnInstanceSettingThatWouldMoveOrCopyAFileFailsItsCheck(
        string body, SetupCheckKind kind, SetupFailureReason reason)
    {
        _instance.Answering(
            nameof(IWhisparrClient.ReadMediaManagementAsync), RecordingWhisparrClient.Json(200, body));

        var reading = await RunAsync();

        Assert.Equal(Failed(kind, reason), Single(reading, kind));
        Assert.False(reading.View.Ready);
        Assert.Single(
            _instance.Verbs, verb => verb == nameof(IWhisparrClient.ReadMediaManagementAsync));
    }

    // Whisparr's naming is the person's own choice unless Renamer names the same files. A Cove whose
    // extension list cannot be asked gives no reason to complain about a setting either.
    [Theory]
    [InlineData(RenamerState.Absent)]
    [InlineData(RenamerState.Disabled)]
    [InlineData(RenamerState.Unresolvable)]
    public async Task WhisparrsOwnRenamingPassesWhileRenamerIsNotActive(RenamerState state)
    {
        _renamer = await RenamerHost.PresenceAsync(state);

        foreach (var naming in new[] { """{"renameMovies":true,"renameScenes":true}""", "" })
        {
            _instance.Answering(
                nameof(IWhisparrClient.ReadNamingSettingsAsync), RecordingWhisparrClient.Json(200, naming));

            Assert.Equal(
                SetupCheckState.Passed, Single(await RunAsync(), SetupCheckKind.Renaming).State);
        }
    }

    [Theory]
    [InlineData("""{"renameMovies":true,"renameScenes":false}""", SetupFailureReason.RenamingOn)]
    [InlineData("""{"renameMovies":false,"renameScenes":true}""", SetupFailureReason.RenamingOn)]
    [InlineData("{}", SetupFailureReason.RenamingUnreadable)]
    public async Task WhisparrsRenamingWarnsBesideRenamerAndTheSetupStaysReady(
        string naming, SetupFailureReason reason)
    {
        _renamer = await RenamerHost.PresenceAsync(RenamerState.Active);
        _instance.Answering(
            nameof(IWhisparrClient.ReadNamingSettingsAsync), RecordingWhisparrClient.Json(200, naming));

        var reading = await RunAsync();

        Assert.Equal(
            Warned(SetupCheckKind.Renaming, reason), Single(reading, SetupCheckKind.Renaming));
        Assert.True(reading.View.Ready);
    }

    // An unread setting fails rather than reading as the safe answer: acting on a setting nobody
    // read is how a silent full copy happens.
    [Theory]
    [InlineData(null)]
    [InlineData("")]
    [InlineData("   ")]
    [InlineData("{}")]
    [InlineData("[]")]
    [InlineData("not json")]
    [InlineData("""{"copyUsingHardlinks":null}""")]
    [InlineData("""{"copyUsingHardlinks":"true"}""")]
    [InlineData("""{"copyUsingHardlinks":1}""")]
    [InlineData("""{"copyUsingHardLinks":true}""")]
    public void AnAbsentOrUnreadableHardLinkSettingIsUnreadable(string? body)
        => Assert.Equal(SetupFailureReason.HardLinksUnreadable, SetupCheck.HardLinkReason(body));

    [Theory]
    [InlineData(null)]
    [InlineData("")]
    [InlineData("   ")]
    [InlineData("{}")]
    [InlineData("[]")]
    [InlineData("not json")]
    [InlineData("""{"renameMovies":false,"renameScenes":null}""")]
    [InlineData("""{"renameMovies":"false","renameScenes":"false"}""")]
    [InlineData("""{"renameMovies":0,"renameScenes":0}""")]
    [InlineData("""{"RenameMovies":false,"RenameScenes":false}""")]
    public void ANamingBodyAnsweringNeitherFlagIsUnreadable(string? body)
        => Assert.Null(RenamingFlags.In(body));

    // A library path that is a file has no folder to make the tree in, on every platform.
    [Fact]
    public async Task ALibraryPathTheTreeCannotBeMadeUnderIsNotWritable()
    {
        _coveRoot = _library + "/plain-file";
        await File.WriteAllTextAsync(_coveRoot, "", TestCt);

        var reading = await RunAsync();

        Assert.Equal(
            Failed(SetupCheckKind.LibraryWritable, SetupFailureReason.NotWritable) with
            {
                Subject = _coveRoot,
            },
            Single(reading, SetupCheckKind.LibraryWritable));
    }

    // The probe name is taken away whatever the link answered.
    [Fact]
    public async Task ALinkTheVolumeRefusesIsLinkRefusedAndTheProbeNameIsStillTakenAway()
    {
        var links = new RefusingLinks();
        _links = links;

        var reading = await RunAsync();

        Assert.Equal(
            SetupFailureReason.LinkRefused, Single(reading, SetupCheckKind.LibraryWritable).Reason);
        Assert.Equal(["link", "remove"], links.Calls);
    }

    [Theory]
    [InlineData(200, "[]", SetupFailureReason.NotRegistered)]
    [InlineData(401, "", SetupFailureReason.RegistrationUnreadable)]
    public async Task ACallbackTheInstanceDoesNotListFailsItsCheck(
        int status, string body, SetupFailureReason reason)
    {
        _instance.Answering(
            nameof(IWhisparrClient.ListNotificationsAsync), RecordingWhisparrClient.Json(status, body));

        var reading = await RunAsync();

        Assert.Equal(Failed(SetupCheckKind.Callback, reason), Single(reading, SetupCheckKind.Callback));
        Assert.False(reading.View.Ready);
    }

    // The import webhook section reads the recorded status, so it states what this check found. An
    // unread list settles nothing and leaves the recorded status standing.
    [Fact]
    public async Task TheCallbackAnswerIsRecordedWhereTheWebhookSectionReadsIt()
    {
        await RunAsync();
        Assert.Equal(RegistrationStatus.Registered, await RecordedCallbackAsync());

        _instance.Answering(
            nameof(IWhisparrClient.ListNotificationsAsync), RecordingWhisparrClient.Json(401, ""));
        await RunAsync();
        Assert.Equal(RegistrationStatus.Registered, await RecordedCallbackAsync());

        _instance.Answering(
            nameof(IWhisparrClient.ListNotificationsAsync), RecordingWhisparrClient.Json(200, "[]"));
        await RunAsync();
        Assert.Equal(RegistrationStatus.NotRegistered, await RecordedCallbackAsync());
    }

    // An instance that took the request and answered nothing within the bound is the same absence
    // as one that answered nothing at all.
    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task AListThatDidNotArriveLeavesTheRecordedStatusAndEmitsOneLine(bool timedOut)
    {
        await RunAsync();
        Assert.Equal(RegistrationStatus.Registered, await RecordedCallbackAsync());
        Assert.Empty(_log.Entries);

        (timedOut ? _instance.TimingOut : _instance.Unreachable)
            .Add(nameof(IWhisparrClient.ListNotificationsAsync));
        var reading = await RunAsync();

        Assert.Equal(
            Failed(SetupCheckKind.Callback, SetupFailureReason.RegistrationUnreadable),
            Single(reading, SetupCheckKind.Callback));
        Assert.Equal(RegistrationStatus.Registered, await RecordedCallbackAsync());
        // Counted, not merely present: a second line for one swallowed failure is the defect.
        Assert.Single(_log.Entries);
    }

    // The person turned two on again, so only the third is still one Cove turned off. With
    // Renamer gone, an acknowledged change is theirs to decide about again.
    [Theory]
    [InlineData(RenamerState.Active, true, true)]
    [InlineData(RenamerState.Disabled, false, false)]
    [InlineData(RenamerState.Unresolvable, null, false)]
    public async Task TheReadingStatesWhatCoveTurnedOffAndWhetherItIsStillToBeShown(
        RenamerState state, bool? active, bool acknowledged)
    {
        _renamer = await RenamerHost.PresenceAsync(state);
        await _options.SaveAsync(
            new WhisparrSyncOptions
            {
                Connection = new WhisparrSyncConnection
                {
                    RenamingTurnedOff = new RenamingTurnedOff
                    {
                        Movies = true,
                        Scenes = true,
                        Folders = true,
                        Acknowledged = true,
                    },
                },
            },
            TestCt);
        _instance.Answering(
            nameof(IWhisparrClient.ReadNamingSettingsAsync),
            RecordingWhisparrClient.Json(200, """{"renameMovies":true,"renameScenes":false}"""));
        _instance.Answering(
            nameof(IWhisparrClient.ReadMediaManagementAsync),
            RecordingWhisparrClient.Json(200, """{"autoRenameFolders":true,"copyUsingHardlinks":true}"""));

        var reading = await RunAsync();

        Assert.Equal(
            new WhisparrRenamingView(active, false, true, false, acknowledged), reading.View.Renaming);
    }

    // The settings page draws its first frame from the stored fact, before it has asked Whisparr. A
    // read that did not arrive settles nothing, and leaves it standing.
    [Fact]
    public async Task TheSettingsSayWhetherWhisparrHadSeveralRootFoldersAtTheLastCheckThatReadThem()
    {
        Assert.False(await SeveralRootFoldersAsync());

        AnswerRootFolders(200, """[{"path":"/data"},{"path":"/archive"}]""");
        await RunAsync();
        Assert.True(await SeveralRootFoldersAsync());

        AnswerRootFolders(503, "");
        await RunAsync();
        Assert.True(await SeveralRootFoldersAsync());

        AnswerRootFolders(200, """[{"path":"/data"}]""");
        await RunAsync();
        Assert.False(await SeveralRootFoldersAsync());
    }

    private void AnswerRootFolders(int status, string body)
        => _instance.Answering(
            nameof(IWhisparrClient.ReadRootFoldersAsync), RecordingWhisparrClient.Json(status, body));

    private async Task<bool> SeveralRootFoldersAsync()
        => SettingsProjector.ToView(await _options.LoadAsync(TestCt), null).SeveralRootFolders;

    private async Task<RegistrationStatus?> RecordedCallbackAsync()
        => (await _options.LoadAsync(TestCt)).Connection?.CallbackRegistration;

    private void AssertStoppedAtTheConnection(SetupReading reading, SetupFailureReason reason)
    {
        Assert.False(reading.View.Ready);
        Assert.Equal(
            [
                (SetupCheckKind.Connection, SetupCheckState.Failed, (SetupFailureReason?)reason),
                (SetupCheckKind.MetadataSource, SetupCheckState.NotRun, null),
                (SetupCheckKind.MetadataServer, SetupCheckState.NotRun, null),
                (SetupCheckKind.RootFolders, SetupCheckState.NotRun, null),
                (SetupCheckKind.Renaming, SetupCheckState.NotRun, null),
                (SetupCheckKind.HardLinks, SetupCheckState.NotRun, null),
                (SetupCheckKind.LibraryWritable, SetupCheckState.NotRun, null),
                (SetupCheckKind.Callback, SetupCheckState.NotRun, null),
                (SetupCheckKind.MonitorNewItems, SetupCheckState.NotRun, null),
            ],
            reading.View.Items.Select(item => (item.Kind, item.State, item.Reason)));
        Assert.Empty(_instance.Verbs);
    }

    private static SetupCheckItem Failed(SetupCheckKind kind, SetupFailureReason reason)
        => new(kind, SetupCheckState.Failed, null, reason, null);

    private static SetupCheckItem Warned(SetupCheckKind kind, SetupFailureReason reason)
        => new(kind, SetupCheckState.Warning, null, reason, null);

    private static CoveConfiguration Serving(string endpoint)
    {
        var config = new CoveConfiguration();
        config.Scraping.MetadataServers.Add(
            new MetadataServerInstance { Endpoint = endpoint, ApiKey = SomeKey, Name = endpoint });
        return config;
    }

    private static SetupCheckItem Single(SetupReading reading, SetupCheckKind kind)
        => Assert.Single(reading.View.Items, item => item.Kind == kind);

    private Task<SetupReading> RunAsync()
    {
        var source = TestWhisparrClient.SourceOf(_instance);
        var options = _options;
        var rootCache = new ReportedRootCache(TimeProvider.System);
        var roots = new ReportedRootPort(
            source, _credentials, rootCache, NullLogger<ReportedRootPort>.Instance);
        var library = new RecordingLibrary(reached: true, [_coveRoot]);
        var addressing = new FolderAddressPort(
            new CountingSampleFiles(
                _sampleHeld ? new SampleFile(_coveRoot + "/" + SampleUnderTheRoot, 41) : null),
            library,
            roots,
            options,
            _agreements,
            NullLogger<FolderAddressPort>.Instance);

        return new SetupCheck(
                new WhisparrAccess(
                    options,
                    _credentials,
                    source,
                    _sources,
                    SetupHolds.HoldingNothing(),
                    _log),
                _status.Tester(),
                new LibraryPathCheck(roots, rootCache, _agreements, addressing, library, _links),
                new NotificationPort(source, "/api/extensions/com.alextomas955.whisparrsync/callback", NullLogger<NotificationPort>.Instance),
                new ProviderEndpointPort(_cove),
                _gate,
                TimeProvider.System)
            .RunAsync(_renamer.IsActive(), TestCt);
    }

    // A volume that makes the tree and refuses every second name.
    private sealed class RefusingLinks : ITreeLinkPort
    {
        public List<string> Calls { get; } = [];

        public FolderEnsured EnsureFolder(string path) => FolderEnsured.Created;

        public bool WriteIgnore(string treeRoot) => true;

        public LinkOutcome Link(string existingPath, string newPath)
        {
            Calls.Add("link");
            return LinkOutcome.Refused;
        }

        public NameRemoval Remove(string treeRoot, string path)
        {
            Calls.Add("remove");
            return NameRemoval.NotThere;
        }

        public ProbedLink? Identify(string path) => throw new NotSupportedException();

        public IEnumerable<string> NamesIn(string folder) => throw new NotSupportedException();

        public IEnumerable<string> FoldersIn(string folder) => throw new NotSupportedException();
    }
}
