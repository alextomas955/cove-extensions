using System.Net;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;
using Microsoft.Extensions.Logging;
using WhisparrSync.Contracts;
using WhisparrSync.Linking;
using WhisparrSync.Options;
using WhisparrSync.Setup;
using WhisparrSync.Tests.TestSupport;
using WhisparrSync.Whisparr;

namespace WhisparrSync.Tests.Setup;

// An instance set up as required, over a real library folder, changed one fact per case.
public sealed class SetupCheckTests
{
    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    // Also the real write: the tree is made, its ignore file written, a second name made for that
    // file and taken away again, so the tree holds only what a run would leave in it.
    [Fact]
    public async Task AnInstanceSetUpAsRequiredPassesEveryCheckAndTheProbeNameIsGone()
    {
        await using var host = await WhisparrSyncHost.StartAsync();
        var folder = await host.FinishSetupAsync();

        var reading = await ReadAsync(host);

        Assert.True(reading.Ready);
        Assert.Equal(
            [
                (SetupCheckKind.Connection, (string?)null),
                (SetupCheckKind.MetadataSource, null),
                (SetupCheckKind.MetadataServer, null),
                (SetupCheckKind.RootFolders, WhisparrDouble.RootFolder),
                (SetupCheckKind.Renaming, null),
                (SetupCheckKind.HardLinks, null),
                (SetupCheckKind.LibraryWritable, folder),
                (SetupCheckKind.Callback, null),
                (SetupCheckKind.MonitorNewItems, null),
            ],
            reading.Items.Select(item => (item.Kind, item.Subject)));
        Assert.All(reading.Items, item => Assert.Equal(SetupCheckState.Passed, item.State));
        Assert.Equal((1000, 100), (reading.MaxSelected, reading.MaxSearched));
        Assert.Equal(
            [".coveignore", "scene.mp4"],
            Directory.EnumerateFiles(folder, "*", SearchOption.AllDirectories).Select(Path.GetFileName).Order());
    }

    // A reinstalled Whisparr answers at the same address with the other source locked, and Cove has
    // no metadata server for that one.
    [Fact]
    public async Task ACheckReadsTheSourceAgainAfterAnotherInstanceTookTheAddress()
    {
        await using var host = await FinishedAsync();
        Assert.True((await ReadAsync(host)).Ready);
        host.Whisparr.MetadataSource["sceneMetadataSource"] = "tpdb";

        var reading = await CheckAgainAsync(host);

        Assert.NotEqual(SetupCheckState.Passed, Single(reading, SetupCheckKind.MetadataServer).State);
    }

    [Fact]
    public async Task NoStoredConnectionFailsTheConnectionCheckAndRunsNothingElse()
    {
        await using var host = await WhisparrSyncHost.StartAsync(connected: false);

        AssertStoppedAtTheConnection(await ReadAsync(host), SetupFailureReason.NotConfigured);
        Assert.Empty(host.Whisparr.Requests);
    }

    [Theory]
    [InlineData("key", SetupFailureReason.KeyRejected)]
    [InlineData("nothing", SetupFailureReason.Unreachable)]
    [InlineData("3.0.0.1", SetupFailureReason.VersionNotManaged)]
    [InlineData("", SetupFailureReason.NotWhisparr)]
    public async Task AConnectionThatFailsNamesWhyAndRunsNothingElse(
        string answer, SetupFailureReason reason)
    {
        await using var host = await FinishedAsync();
        switch (answer)
        {
            case "key":
                host.Whisparr.Answering = _ => new HttpResponseMessage(HttpStatusCode.Unauthorized);
                break;
            case "nothing":
                host.Whisparr.Unreachable = true;
                break;
            default:
                host.Whisparr.SystemStatus["version"] = answer;
                break;
        }

        AssertStoppedAtTheConnection(await ReadAsync(host), reason);
        Assert.All(host.Whisparr.Requests, sent => Assert.True(sent.Is(HttpMethod.Get, "system/status")));
    }

    [Fact]
    public async Task AnUnreadMetadataSourceFailsItsCheck()
    {
        await using var host = await FinishedAsync();
        AnswerWith(host, "config/metadatasource", HttpStatusCode.InternalServerError, "");

        var reading = await ReadAsync(host);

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
        await using var host = await FinishedAsync();
        var servers = host.Configuration.Scraping.MetadataServers;
        servers.Clear();
        if (servedEndpoint is not null)
        {
            servers.AddRange(TestProviderCatalogues.Configured(servedEndpoint).Scraping.MetadataServers);
        }

        var reading = await ReadAsync(host);

        Assert.Equal(
            Warned(SetupCheckKind.MetadataServer, SetupFailureReason.NoMetadataServer),
            Single(reading, SetupCheckKind.MetadataServer));
        Assert.True(reading.Ready);
    }

    [Theory]
    [InlineData("""{"whisparrMonitorNewItems":false}""", SetupFailureReason.MonitorNewItemsOff)]
    [InlineData("{}", SetupFailureReason.MonitorNewItemsUnreadable)]
    [InlineData("""{"whisparrMonitorNewItems":"false"}""", SetupFailureReason.MonitorNewItemsUnreadable)]
    public async Task MonitorNewItemsOffOrUnreadWarnsAndTheSetupStaysReady(
        string body, SetupFailureReason reason)
    {
        await using var host = await FinishedAsync();
        AnswerWith(host, "config/host", HttpStatusCode.OK, body);

        var reading = await ReadAsync(host);

        Assert.Equal(
            Warned(SetupCheckKind.MonitorNewItems, reason),
            Single(reading, SetupCheckKind.MonitorNewItems));
        Assert.True(reading.Ready);
    }

    // With no root to agree with, no library path agreed, so the write check has nothing to write
    // under.
    [Theory]
    [InlineData(HttpStatusCode.InternalServerError, "", SetupFailureReason.RootsUnreadable)]
    [InlineData(HttpStatusCode.OK, "[]", SetupFailureReason.NoRootFolders)]
    public async Task RootsThatCannotBeComparedFailOnceAndLeaveTheWriteCheckUnrun(
        HttpStatusCode status, string body, SetupFailureReason reason)
    {
        await using var host = await FinishedAsync();
        AnswerWith(host, "rootfolder", status, body);

        var reading = await ReadAsync(host);

        Assert.Equal(
            Failed(SetupCheckKind.RootFolders, reason), Single(reading, SetupCheckKind.RootFolders));
        Assert.Equal(
            SetupCheckState.NotRun, Single(reading, SetupCheckKind.LibraryWritable).State);
    }

    // The refusal is recorded where the settings page offers a library path a Whisparr path, because
    // no run can start to record it while the check fails. A refused agreement is otherwise held for
    // minutes, so a fix the person just made would still read as failed.
    [Fact]
    public async Task ARootNoLibraryPathAgreesWithIsOfferedAWhisparrPathUntilACheckFindsItSettled()
    {
        await using var host = await WhisparrSyncHost.StartAsync();
        var folder = host.AddLibraryFolder();

        var reading = await ReadAsync(host);

        Assert.Equal(
            Failed(SetupCheckKind.RootFolders, SetupFailureReason.RootNotInCoveLibrary) with
            {
                Subject = WhisparrDouble.RootFolder,
                Agreement = FolderAgreementRefusal.NoFileToProbeWith,
            },
            Single(reading, SetupCheckKind.RootFolders));
        Assert.Equal(
            [(folder, FolderAgreementRefusal.NoFileToProbeWith)],
            (await host.StoredOptionsAsync()).InstanceSettings.OutboundRefusals
                .Select(entry => (entry.Root, entry.Refusal)));

        await host.AddFileAsync(folder + "/held/scene.mp4");
        reading = await CheckAgainAsync(host);

        Assert.Equal(SetupCheckState.Passed, Single(reading, SetupCheckKind.RootFolders).State);
        Assert.Empty((await host.StoredOptionsAsync()).InstanceSettings.OutboundRefusals);
    }

    // Moving the last file off a library path leaves nothing to establish the agreement with again,
    // and a run that would take back the name the file left behind must still be able to start.
    [Fact]
    public async Task AnAgreementOutlivesTheFileItWasEstablishedWith()
    {
        await using var host = await FinishedAsync();
        Assert.True((await ReadAsync(host)).Ready);

        await using var db = host.NewContext();
        await db.VideoFiles.ExecuteDeleteAsync(Ct);
        var reading = await CheckAgainAsync(host);

        Assert.Equal(SetupCheckState.Passed, Single(reading, SetupCheckKind.RootFolders).State);
    }

    [Theory]
    [InlineData("""{"autoRenameFolders":true,"copyUsingHardlinks":true}""", SetupCheckKind.Renaming, SetupFailureReason.RenameFoldersOn)]
    [InlineData("""{"copyUsingHardlinks":true}""", SetupCheckKind.Renaming, SetupFailureReason.RenameFoldersUnreadable)]
    [InlineData("""{"autoRenameFolders":false,"copyUsingHardlinks":false}""", SetupCheckKind.HardLinks, SetupFailureReason.HardLinksOff)]
    public async Task AnInstanceSettingThatWouldMoveOrCopyAFileFailsItsCheck(
        string body, SetupCheckKind kind, SetupFailureReason reason)
    {
        await using var host = await FinishedAsync();
        AnswerWith(host, "config/mediamanagement", HttpStatusCode.OK, body);

        var reading = await ReadAsync(host);

        Assert.Equal(Failed(kind, reason), Single(reading, kind));
        Assert.False(reading.Ready);
        Assert.Single(host.Whisparr.Requests, sent => sent.Is(HttpMethod.Get, "config/mediamanagement"));
    }

    // Whisparr's naming is the person's own choice unless Renamer names the same files.
    [Theory]
    [InlineData(false, """{"renameMovies":true,"renameScenes":true}""")]
    [InlineData(false, "")]
    [InlineData(true, """{"renameMovies":true,"renameScenes":true}""")]
    [InlineData(true, "")]
    public async Task WhisparrsOwnRenamingPassesWhileRenamerIsNotActive(bool installedAndOff, string naming)
    {
        await using var host = await FinishedAsync();
        if (installedAndOff)
        {
            host.Renamer.Install();
            await host.Renamer.DisableAsync();
        }

        AnswerWith(host, "config/naming", HttpStatusCode.OK, naming);

        Assert.Equal(SetupCheckState.Passed, Single(await ReadAsync(host), SetupCheckKind.Renaming).State);
    }

    // A Cove whose extension list cannot be asked gives no reason to complain about a setting.
    [Theory]
    [InlineData("""{"renameMovies":true,"renameScenes":true}""")]
    [InlineData(null)]
    public void WhisparrsOwnRenamingPassesWhereCoveCannotSayWhetherRenamerIsActive(string? naming)
        => Assert.Null(SetupCheck.RenamingReason(renamerActive: null, naming));

    [Theory]
    [InlineData("""{"renameMovies":true,"renameScenes":false}""", SetupFailureReason.RenamingOn)]
    [InlineData("""{"renameMovies":false,"renameScenes":true}""", SetupFailureReason.RenamingOn)]
    [InlineData("{}", SetupFailureReason.RenamingUnreadable)]
    public async Task WhisparrsRenamingWarnsBesideRenamerAndTheSetupStaysReady(
        string naming, SetupFailureReason reason)
    {
        await using var host = await FinishedAsync();
        host.Renamer.Install();
        AnswerWith(host, "config/naming", HttpStatusCode.OK, naming);

        var reading = await ReadAsync(host);

        Assert.Equal(
            Warned(SetupCheckKind.Renaming, reason), Single(reading, SetupCheckKind.Renaming));
        Assert.True(reading.Ready);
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

    // A file where the tree's own folder goes leaves nowhere to make it, on every platform.
    [Fact]
    public async Task ALibraryPathTheTreeCannotBeMadeUnderIsNotWritable()
    {
        await using var host = await WhisparrSyncHost.StartAsync();
        var folder = host.AddLibraryFolder();
        await host.AddFileAsync(folder + "/held/scene.mp4");
        await File.WriteAllTextAsync(TreePathGuard.TreeRootUnder(folder)!, "", Ct);

        var reading = await ReadAsync(host);

        Assert.Equal(
            Failed(SetupCheckKind.LibraryWritable, SetupFailureReason.NotWritable) with { Subject = folder },
            Single(reading, SetupCheckKind.LibraryWritable));
    }

    // The probe name is taken away whatever the link answered.
    [Fact]
    public async Task ALinkTheVolumeRefusesIsLinkRefusedAndTheProbeNameIsStillTakenAway()
    {
        var links = new RefusingLinks();
        await using var host = await WhisparrSyncHost.StartAsync(alsoReplacing: services
            => services.Replace(ServiceDescriptor.Singleton<ITreeLinkPort>(links)));
        await host.AddFileAsync(host.AddLibraryFolder() + "/held/scene.mp4");

        var reading = await ReadAsync(host);

        Assert.Equal(
            SetupFailureReason.LinkRefused, Single(reading, SetupCheckKind.LibraryWritable).Reason);
        Assert.Equal(["link", "remove"], links.Calls);
    }

    [Theory]
    [InlineData(HttpStatusCode.OK, "[]", SetupFailureReason.NotRegistered)]
    [InlineData(HttpStatusCode.Unauthorized, "", SetupFailureReason.RegistrationUnreadable)]
    public async Task ACallbackTheInstanceDoesNotListFailsItsCheck(
        HttpStatusCode status, string body, SetupFailureReason reason)
    {
        await using var host = await FinishedAsync();
        AnswerWith(host, "notification", status, body);

        var reading = await ReadAsync(host);

        Assert.Equal(Failed(SetupCheckKind.Callback, reason), Single(reading, SetupCheckKind.Callback));
        Assert.False(reading.Ready);
    }

    // The import webhook section reads the recorded status, so it states what this check found. An
    // unread list settles nothing and leaves the recorded status standing.
    [Fact]
    public async Task TheCallbackAnswerIsRecordedWhereTheWebhookSectionReadsIt()
    {
        await using var host = await FinishedAsync();
        await CheckAgainAsync(host);
        Assert.Equal(RegistrationStatus.Registered, await RecordedCallbackAsync(host));

        AnswerWith(host, "notification", HttpStatusCode.Unauthorized, "");
        await CheckAgainAsync(host);
        Assert.Equal(RegistrationStatus.Registered, await RecordedCallbackAsync(host));

        AnswerWith(host, "notification", HttpStatusCode.OK, "[]");
        await CheckAgainAsync(host);
        Assert.Equal(RegistrationStatus.NotRegistered, await RecordedCallbackAsync(host));
    }

    // An instance that took the request and answered nothing within the bound is the same absence
    // as one that answered nothing at all.
    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task AListThatDidNotArriveLeavesTheRecordedStatusAndEmitsOneLine(bool timedOut)
    {
        await using var host = await FinishedAsync();
        await CheckAgainAsync(host);
        Assert.Empty(Warnings(host));

        Exception failure = timedOut
            ? new TaskCanceledException("timed out", new TimeoutException())
            : new HttpRequestException("nothing answered");
        host.Whisparr.Answering = sent => sent.Is(HttpMethod.Get, "notification") ? throw failure : null;
        var reading = await CheckAgainAsync(host);

        Assert.Equal(
            Failed(SetupCheckKind.Callback, SetupFailureReason.RegistrationUnreadable),
            Single(reading, SetupCheckKind.Callback));
        Assert.Equal(RegistrationStatus.Registered, await RecordedCallbackAsync(host));
        // Counted, not merely present: a second line for one swallowed failure is the defect.
        Assert.Single(Warnings(host));
    }

    // The person turned two on again, so only the third is still one Cove turned off. With
    // Renamer gone, an acknowledged change is theirs to decide about again.
    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public async Task TheReadingStatesWhatCoveTurnedOffAndWhetherItIsStillToBeShown(bool active)
    {
        await using var host = await FinishedAsync();
        host.Renamer.Install();
        if (!active)
        {
            await host.Renamer.DisableAsync();
        }

        var stored = await host.StoredOptionsAsync();
        await host.StoreOptionsAsync(stored with
        {
            Connection = stored.Connection! with { RenamingTurnedOff = EverythingAcknowledged },
        });
        host.Whisparr.Naming["renameMovies"] = true;
        host.Whisparr.Naming["renameScenes"] = false;
        host.Whisparr.MediaManagement["autoRenameFolders"] = true;

        Assert.Equal(
            new WhisparrRenamingView(active, false, true, false, active), (await ReadAsync(host)).Renaming);
    }

    [Fact]
    public void WhatCoveTurnedOffIsStillToBeShownWhereCoveCannotSayWhetherRenamerIsActive()
        => Assert.Equal(
            new WhisparrRenamingView(null, false, true, false, false),
            WhisparrRenamingView.From(
                null, EverythingAcknowledged, """{"renameMovies":true,"renameScenes":false}""", foldersOn: true));

    // The settings page draws its first frame from the stored fact, before it has asked Whisparr. A
    // read that did not arrive settles nothing, and leaves it standing.
    [Fact]
    public async Task TheSettingsSayWhetherWhisparrHadSeveralRootFoldersAtTheLastCheckThatReadThem()
    {
        await using var host = await FinishedAsync();
        Assert.False(await SeveralRootFoldersAsync(host));

        var second = host.Whisparr.HoldsRootFolder("/archive");
        await CheckAgainAsync(host);
        Assert.True(await SeveralRootFoldersAsync(host));

        AnswerWith(host, "rootfolder", HttpStatusCode.ServiceUnavailable, "");
        await CheckAgainAsync(host);
        Assert.True(await SeveralRootFoldersAsync(host));

        host.Whisparr.Answering = null;
        host.Whisparr.RootFolders.Remove(second);
        await CheckAgainAsync(host);
        Assert.False(await SeveralRootFoldersAsync(host));
    }

    private static readonly RenamingTurnedOff EverythingAcknowledged = new()
    {
        Movies = true,
        Scenes = true,
        Folders = true,
        Acknowledged = true,
    };

    private static async Task<WhisparrSyncHost> FinishedAsync()
    {
        var host = await WhisparrSyncHost.StartAsync();
        await host.FinishSetupAsync();
        host.Whisparr.Forget();
        return host;
    }

    private static Task<SetupCheckView> ReadAsync(WhisparrSyncHost host) => host.GetAsync<SetupCheckView>("setup");

    // What the settings page's own button asks for, which never answers from the held reading.
    private static Task<SetupCheckView> CheckAgainAsync(WhisparrSyncHost host)
        => host.PostAsync<SetupCheckView>("setup/check");

    private static async Task<RegistrationStatus> RecordedCallbackAsync(WhisparrSyncHost host)
        => (await host.GetAsync<CallbackView>("callback/status")).Status;

    private static async Task<bool> SeveralRootFoldersAsync(WhisparrSyncHost host)
        => (await host.GetAsync<WhisparrSyncSettingsView>("settings")).SeveralRootFolders;

    private static void AnswerWith(WhisparrSyncHost host, string route, HttpStatusCode status, string body)
        => host.Whisparr.Answering = sent
            => sent.Is(HttpMethod.Get, route) ? WhisparrDouble.Json(status, body) : null;

    private static IEnumerable<string> Warnings(WhisparrSyncHost host)
        => host.Log.Lines.Where(line => line.Level >= LogLevel.Warning).Select(line => line.Message);

    private static void AssertStoppedAtTheConnection(SetupCheckView reading, SetupFailureReason reason)
    {
        Assert.False(reading.Ready);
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
            reading.Items.Select(item => (item.Kind, item.State, item.Reason)));
    }

    private static SetupCheckItem Failed(SetupCheckKind kind, SetupFailureReason reason)
        => new(kind, SetupCheckState.Failed, null, reason, null);

    private static SetupCheckItem Warned(SetupCheckKind kind, SetupFailureReason reason)
        => new(kind, SetupCheckState.Warning, null, reason, null);

    private static SetupCheckItem Single(SetupCheckView reading, SetupCheckKind kind)
        => Assert.Single(reading.Items, item => item.Kind == kind);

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
