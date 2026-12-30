using System.Net;
using Cove.Core.Auth;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Logging.Abstractions;
using WhisparrSync.Contracts;
using WhisparrSync.LinkTree;
using WhisparrSync.Options;
using WhisparrSync.Tests.TestSupport;
using WhisparrSync.Whisparr;

namespace WhisparrSync.Tests.Setup;

// A Whisparr set up as required, over a real library folder, with one fact changed in each case.
public sealed class SetupCheckTests
{
    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    // The tree is really made, with its ignore file and a second name for that file, which is taken
    // away again.
    [Fact]
    public async Task AnInstanceSetUpAsRequiredPassesEveryCheckAndTheProbeNameIsGone()
    {
        await using var host = await WhisparrSyncHost.StartAsync();
        var folder = await host.FinishSetupAsync();
        host.Whisparr.IndexerSettings["searchTitleOnly"] = true;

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
                (SetupCheckKind.TitleSearch, null),
            ],
            reading.Items.Select(item => (item.Kind, item.Subject)));
        Assert.All(reading.Items, item => Assert.Equal(SetupCheckState.Passed, item.State));
        Assert.Equal((1000, 100), (reading.MaxSelected, reading.MaxSearched));
        Assert.Equal(MetadataSource.StashDb, reading.Source);
        Assert.Equal(
            [".coveignore", "scene.mp4"],
            Directory.EnumerateFiles(folder, "*", SearchOption.AllDirectories).Select(Path.GetFileName).Order());
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public async Task TheFoldersAreOnlyForAnAccountThatMayConfigure(bool mayConfigure)
    {
        await using var host = await FinishedAsync();
        host.Caller = WhisparrSyncHost.CallerHolding(
            mayConfigure
                ? [Permissions.VideosRead, Permissions.ExtensionsConfigure]
                : [Permissions.VideosRead]);

        foreach (var reading in new[]
        {
            await ReadAsync(host), await host.PostAsync<SetupCheckView>("setup/read-again"),
        })
        {
            Assert.True(reading.Ready);
            Assert.Equal(mayConfigure, reading.Items.Any(item => item.Subject is not null));
            Assert.Equal(mayConfigure, reading.Version is not null);
        }
    }

    [Fact]
    public async Task ACheckReportsTheVersionOfAnUpdatedWhisparr()
    {
        await using var host = await FinishedAsync();
        await ReadAsync(host);
        host.Whisparr.SystemStatus["version"] = "5.1.0.7";

        var reading = await host.PostAsync<SetupCheckView>("setup/check");

        Assert.Equal("5.1.0.7", reading.Version);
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
        Assert.Equal(MetadataSource.ThePornDb, reading.Source);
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
    [InlineData("5.0.0.581", SetupFailureReason.VersionTooOld)]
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

    // Whisparr reads StashDB, so a ThePornDB server does not count.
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

    // Whisparr starts with every search by title off.
    [Theory]
    [InlineData(null, SetupFailureReason.TitleSearchOff)]
    [InlineData("searchTitleOnly", null)]
    [InlineData("searchStudioTitle", null)]
    [InlineData("searchTitleDate", null)]
    [InlineData("searchStudioCode", SetupFailureReason.TitleSearchOff)]
    public async Task AnySearchByTitlePassesAndNoneWarnsAndTheSetupStaysReady(
        string? on, SetupFailureReason? reason)
    {
        await using var host = await FinishedAsync();
        if (on is not null)
        {
            host.Whisparr.IndexerSettings[on] = true;
        }

        var reading = await ReadAsync(host);

        var check = Single(reading, SetupCheckKind.TitleSearch);
        Assert.Equal((reason is null ? SetupCheckState.Passed : SetupCheckState.Warning, reason), (check.State, check.Reason));
        Assert.True(reading.Ready);
    }

    [Theory]
    [InlineData(HttpStatusCode.OK, "{}")]
    [InlineData(HttpStatusCode.OK, """{"searchStudioTitle":false,"searchTitleDate":false}""")]
    [InlineData(HttpStatusCode.InternalServerError, "")]
    public async Task IndexerSettingsThatCannotBeReadWarnAndTheSetupStaysReady(HttpStatusCode status, string body)
    {
        await using var host = await FinishedAsync();
        AnswerWith(host, "config/indexer", status, body);

        var reading = await ReadAsync(host);

        Assert.Equal(
            Warned(SetupCheckKind.TitleSearch, SetupFailureReason.TitleSearchUnreadable),
            Single(reading, SetupCheckKind.TitleSearch));
        Assert.True(reading.Ready);
    }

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

    // No run can start to record the refusal while the check fails. A refused agreement is
    // otherwise held for minutes, so a fix the user just made would still read as failed.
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

    // The library path agrees with nothing in each case. Where the root folders could not be read, nothing
    // says that it is not needed.
    [Theory]
    [InlineData("removed", LibraryPathState.NoScannedVideo)]
    [InlineData("only another", LibraryPathState.NoScannedVideo)]
    [InlineData("unread", LibraryPathState.NeedsScannedVideo)]
    public async Task ALibraryPathNoRootFolderNeedsAnyMoreIsNoLongerAskedFor(
        string roots, LibraryPathState expected)
    {
        await using var host = await WhisparrSyncHost.StartAsync();
        var needed = host.AddLibraryFolder("/unseen");
        await ReadAsync(host);
        Assert.Equal(LibraryPathState.NeedsScannedVideo, await StateAsync());
        switch (roots)
        {
            case "removed":
                host.Whisparr.RootFolders.Clear();
                break;
            case "only another":
                await host.AddFileAsync(host.AddLibraryFolder() + "/held/scene.mp4");
                break;
            default:
                AnswerWith(host, "rootfolder", HttpStatusCode.InternalServerError, "");
                break;
        }

        await CheckAgainAsync(host);

        Assert.Equal(expected, await StateAsync());

        async Task<LibraryPathState> StateAsync()
            => (await host.GetAsync<FolderAgreementView>("addressing/folder-mappings"))
                .Roots.Single(line => line.Root == needed).State;
    }

    // Each further library path would wait out the same time.
    [Fact]
    public async Task AWhisparrThatStopsAnsweringIsAskedAboutOneLibraryPath()
    {
        await using var host = await WhisparrSyncHost.StartAsync();
        await host.AddFileAsync(host.AddLibraryFolder() + "/a/scene.mp4");
        await host.AddFileAsync(host.AddLibraryFolder("/other") + "/b/scene.mp4");
        host.Whisparr.LosesTheConnectionOn(HttpMethod.Get, "filesystem");

        await ReadAsync(host);

        Assert.Equal([WhisparrDouble.RootFolder + "/a/"], host.Whisparr.FoldersListed.Distinct());
    }

    // With the last file gone from a library path, nothing can establish the agreement again. A run
    // that takes back the link that file left must still be able to start.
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

    // Whisparr's naming is the user's own choice unless Renamer names the same files.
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

    // A setting that was not read fails the check, because acting on it could copy the whole
    // library with no error.
    [Theory]
    [InlineData("")]
    [InlineData("   ")]
    [InlineData("{}")]
    [InlineData("[]")]
    [InlineData("not json")]
    [InlineData("""{"copyUsingHardlinks":null}""")]
    [InlineData("""{"copyUsingHardlinks":"true"}""")]
    [InlineData("""{"copyUsingHardlinks":1}""")]
    [InlineData("""{"copyUsingHardLinks":true}""")]
    public void AnAbsentOrUnreadableHardLinkSettingIsUnreadable(string body)
        => Assert.Null(WhisparrSettingsProjector.MediaManagement(body)?.LinksIntoPlace);

    [Theory]
    [InlineData("")]
    [InlineData("   ")]
    [InlineData("{}")]
    [InlineData("[]")]
    [InlineData("not json")]
    [InlineData("""{"renameMovies":false,"renameScenes":null}""")]
    [InlineData("""{"renameMovies":"false","renameScenes":"false"}""")]
    [InlineData("""{"renameMovies":0,"renameScenes":0}""")]
    [InlineData("""{"RenameMovies":false,"RenameScenes":false}""")]
    public void ANamingBodyAnsweringNeitherFlagIsUnreadable(string body)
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

    // A drive that is not mounted here, while Whisparr still lists its files. A folder made in its place
    // would look to Cove like a library path that has lost all of its files, and so would one made in
    // the empty folder the drive is mounted at.
    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task ALibraryFolderWhoseDriveIsNotMountedIsNotWritableAndNothingIsMadeThere(bool mountPointStays)
    {
        await using var host = await WhisparrSyncHost.StartAsync();
        var folder = host.AddLibraryFolder();
        var drive = folder + "/drive";
        host.Configuration.CovePaths[0].Path = drive;
        await host.AddFileAsync(drive + "/held/scene.mp4");
        Directory.Move(drive, folder + "/elsewhere");
        if (mountPointStays)
        {
            Directory.CreateDirectory(drive);
        }

        host.Whisparr.Mount(WhisparrDouble.RootFolder, folder + "/elsewhere");

        var reading = await ReadAsync(host);

        Assert.Equal(
            Failed(SetupCheckKind.LibraryWritable, SetupFailureReason.NotWritable) with { Subject = drive },
            Single(reading, SetupCheckKind.LibraryWritable));
        Assert.Equal(mountPointStays, Directory.Exists(drive));
        Assert.False(mountPointStays && Directory.EnumerateFileSystemEntries(drive).Any());
    }

    // The check gives the ignore file a second name, and a disk gives one file only so many.
    [Fact]
    public async Task AFileTheDiskGivesNoFurtherNameIsLinkRefused()
    {
        await using var host = await WhisparrSyncHost.StartAsync();
        var folder = host.AddLibraryFolder();
        await host.AddFileAsync(folder + "/held/scene.mp4");
        var tree = TreePathGuard.TreeRootUnder(folder)!;
        Assert.True(TreeLinkPort.WriteIgnore(tree, new FileRefusalLog(NullLogger<FileRefusalLog>.Instance)));
        var ignoreFile = TreePathGuard.IgnoreFileIn(tree)!;
        WhisparrSyncHost.UseUpTheNamesOf(ignoreFile);

        var reading = await ReadAsync(host);

        Assert.Equal(
            Failed(SetupCheckKind.LibraryWritable, SetupFailureReason.LinkRefused) with { Subject = folder },
            Single(reading, SetupCheckKind.LibraryWritable));
        Assert.Equal(1, Refusals());

        // A save drops the held reading. The check after it meets the same refusal and says it again.
        await host.PutAsync<WhisparrSyncSettingsSaveResult>("settings", new { });
        await ReadAsync(host);
        Assert.Equal(2, Refusals());

        int Refusals() => host.Log.Lines.Count(line => line.Message.Contains(
            $"refused a hard link in {Path.GetDirectoryName(ignoreFile)}: ", StringComparison.Ordinal));
    }

    // No disk of a test machine does this, so what the disk reports is replaced.
    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public async Task ADiskThatDoesNotReportALinkAndItsFileAsOneIsLinkNotRecognizedAndTheProbeIsGone(bool readable)
    {
        await using var host = await WhisparrSyncHost.StartSetUpAsync(alsoReplacing: services => services.Replace(
            ServiceDescriptor.Singleton<FileIdentitySource>(Reported)));

        var reading = await ReadAsync(host);

        Assert.Equal(
            Failed(SetupCheckKind.LibraryWritable, SetupFailureReason.LinkNotRecognized) with
            {
                Subject = host.LibraryFolder,
            },
            Single(reading, SetupCheckKind.LibraryWritable));
        Assert.False(reading.Ready);
        Assert.Empty(WhisparrSyncHost.LinksIn(host.LibraryFolder));

        ProbedLink? Reported(string path)
        {
            var file = TreeLinkPort.Identify(path)!;
            if (Path.GetFileName(path) == TreePathGuard.IgnoreFileName)
            {
                return file;
            }

            return readable ? file with { Identity = file.Identity with { Number = file.Identity.Number + 1 } } : null;
        }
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

    // The import webhook section reads the recorded status. A list that was not read leaves it
    // standing.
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
        // Counted, because a second line for one contained failure is a defect.
        Assert.Single(Warnings(host));
    }

    // The user turned two on again, so only the third is still one Cove turned off. With Renamer
    // gone, an acknowledged change is offered again.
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

    private static readonly RenamingTurnedOff EverythingAcknowledged = new()
    {
        Movies = true,
        Scenes = true,
        Folders = true,
        Acknowledged = true,
    };

    private static async Task<WhisparrSyncHost> FinishedAsync()
    {
        var host = await WhisparrSyncHost.StartSetUpAsync();
        host.Whisparr.Forget();
        return host;
    }

    private static Task<SetupCheckView> ReadAsync(WhisparrSyncHost host) => host.GetAsync<SetupCheckView>("setup");

    // The button on the settings page, which never answers from the held reading.
    private static Task<SetupCheckView> CheckAgainAsync(WhisparrSyncHost host)
        => host.PostAsync<SetupCheckView>("setup/check");

    private static async Task<RegistrationStatus> RecordedCallbackAsync(WhisparrSyncHost host)
        => (await host.GetAsync<CallbackView>("callback/status")).Status;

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
                (SetupCheckKind.TitleSearch, SetupCheckState.NotRun, null),
            ],
            reading.Items.Select(item => (item.Kind, item.State, item.Reason)));
    }

    private static SetupCheckItem Failed(SetupCheckKind kind, SetupFailureReason reason)
        => new(kind, SetupCheckState.Failed, null, reason, null);

    private static SetupCheckItem Warned(SetupCheckKind kind, SetupFailureReason reason)
        => new(kind, SetupCheckState.Warning, null, reason, null);

    private static SetupCheckItem Single(SetupCheckView reading, SetupCheckKind kind)
        => Assert.Single(reading.Items, item => item.Kind == kind);
}
