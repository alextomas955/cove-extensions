using System.Globalization;
using System.Net;
using System.Net.Http.Json;
using System.Text.Json.Nodes;
using Cove.Core.Auth;
using Cove.Core.Interfaces;
using WhisparrSync.Contracts;
using WhisparrSync.Linking;
using WhisparrSync.Monitoring;
using WhisparrSync.Tests.TestSupport;
using WhisparrSync.Whisparr;

namespace WhisparrSync.Tests.Monitoring;

// Driven through the shipped registration rather than by calling the handler. A handler called
// directly agrees with a route mounted at the wrong pattern, bound to a body the browser cannot
// send, or reachable by a caller the declaration excludes.
//
// The library root is spelled the same in Cove and on the instance, so where a scene is placed is
// the tree's own doing rather than the addressing chain's.
public sealed class ReflectOwnedRouteTests
{
    private const string CoveRoot = "/config/library";

    private const string Scene = "023bacff-8d1d-4f27-bac5-bdaf833f5616";

    private const string OtherScene = "3c0a6b21-9f7d-4c58-a3e2-71b0d4f5e8a9";

    private const string HeldPerformer =
        """{"id":2,"foreignId":"9f0d6f27-1f3a-4a5f-8b21-6b2d3a5f9c10","monitored":true}""";

    private const string LinkedAndRecorded =
        "1 folder created, 1 file linked, 1 imported by Whisparr.";

    private static CancellationToken TestCt => TestContext.Current.CancellationToken;

    [Fact]
    public async Task AnInstanceThatLinksIntoPlaceAnswersAcceptedWithAJobId()
    {
        await using var host = await LinkingHost();
        var studioId = await host.SeedIdentifiedStudioAsync();

        var answered = await host.ReflectOwnedAsync("studio", studioId);
        var enqueued = (await answered.Content.ReadFromJsonAsync<ReflectOwnedEnqueued>(TestCt))!;

        Assert.Equal(HttpStatusCode.Accepted, answered.StatusCode);
        Assert.NotNull(enqueued.JobId);
        Assert.Equal(MonitorRefusalKind.None, enqueued.Refusal);
    }

    // Cove's job list shows only the description, so a run over one entity carries its name.
    [Fact]
    public async Task TheRunIsNamedForItsEntityInCovesJobList()
    {
        await using var host = await LinkingHost();
        var studioId = await host.SeedIdentifiedStudioAsync();

        await host.ReflectOwnedAsync("studio", studioId);

        Assert.Equal(
            "[Whisparr Sync] Link my files, Studio 1", Assert.Single(host.Jobs.Enqueued).Description);
    }

    [Fact]
    public async Task AnEntityCarryingNoIdentityIsRefusedHavingReadOnlyTheSource()
    {
        await using var host = await LinkingHost();
        var studioId = await host.SeedStudioAsync(null, null);

        var enqueued = await host.ReflectOwnedViewAsync("studio", studioId);

        Assert.Equal(MonitorRefusalKind.NoIdentityInThisNamespace, enqueued.Refusal);
        Assert.Null(enqueued.JobId);
        Assert.Equal([nameof(IWhisparrClient.ReadMetadataSourceAsync)], host.Client.Verbs);
        Assert.Empty(host.Jobs.Enqueued);
    }

    // Setup can stop passing between the route and the run, so the run reads it again before it
    // sends anything.
    [Fact]
    public async Task ARunWhoseSetupIsIncompleteWhenItStartsSendsNothingAndFailsSayingWhy()
    {
        await using var host = await LinkingHost();
        var studioId = await host.SeedIdentifiedStudioAsync();
        Assert.Equal(HttpStatusCode.Accepted, (await host.ReflectOwnedAsync("studio", studioId)).StatusCode);
        var sentByTheRoute = host.Client.Verbs.Count;

        host.Setup = MonitorHost.NotReady;
        var progress = new RecordingJobProgress();
        var failure = await Assert.ThrowsAsync<InvalidOperationException>(
            () => host.Jobs.RunLastAsync(progress, TestCt));

        Assert.Equal(sentByTheRoute, host.Client.Verbs.Count);
        Assert.Equal(
            "No files were linked. Whisparr Sync setup is not finished. The Import webhook "
            + "check failed. Finish the setup in Settings → Extensions → Whisparr Sync.",
            progress.Summaries[^1]);
        Assert.Equal(progress.Summaries[^1], failure.Message);
    }

    [Fact]
    public async Task AnAllScenesRunWhoseSetupIsIncompleteFailsSayingTheOlderScenesWereNotMonitored()
    {
        await using var host = await MonitorHost.CreateAsync();
        host.Client
            .Answering(
                nameof(IWhisparrClient.ReadStudioAsync),
                RecordingWhisparrClient.Json(200, MonitorHost.AddedStudioAtAllScenes))
            .Answering(nameof(IWhisparrClient.SetStudioScopeAsync), RecordingWhisparrClient.Json(202, "{}"));
        var studioId = await host.SeedIdentifiedStudioAsync();
        await host.ChangeScopeAsync("studio", studioId, "allScenes");

        host.Setup = MonitorHost.NotReady;
        var progress = new RecordingJobProgress();
        var failure = await Assert.ThrowsAsync<InvalidOperationException>(
            () => host.Jobs.RunLastAsync(progress, TestCt));

        Assert.Equal(
            "No files were linked and the older scenes were not monitored. Whisparr Sync setup is "
            + "not finished. The Import webhook check failed. Finish the setup in Settings → "
            + "Extensions → Whisparr Sync.",
            progress.Summaries[^1]);
        Assert.Equal(progress.Summaries[^1], failure.Message);
    }

    [Fact]
    public async Task AnAllScenesRunThatCannotReadTheMetadataSourceSaysTheOlderScenesWereNotMonitored()
    {
        await using var host = await MonitorHost.CreateAsync();
        host.Client
            .Answering(
                nameof(IWhisparrClient.ReadMetadataSourceAsync),
                RecordingWhisparrClient.Json(200, """{"sceneMetadataSource":"stashDb","locked":false}"""))
            .Answering(
                nameof(IWhisparrClient.ReadStudioAsync),
                RecordingWhisparrClient.Json(200, MonitorHost.AddedStudioAtAllScenes))
            .Answering(nameof(IWhisparrClient.SetStudioScopeAsync), RecordingWhisparrClient.Json(202, "{}"));
        var studioId = await host.SeedIdentifiedStudioAsync();
        await host.ChangeScopeAsync("studio", studioId, "allScenes");

        host.Client.Unreachable.Add(nameof(IWhisparrClient.ReadMetadataSourceAsync));
        var failure = await Assert.ThrowsAsync<InvalidOperationException>(
            () => host.Jobs.RunLastAsync(new RecordingJobProgress(), TestCt));

        Assert.Equal(
            "No files were linked and the older scenes were not monitored. Cove could not read which "
                + "metadata source Whisparr uses.",
            failure.Message);
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public async Task ARunThatCouldNotMonitorTheOlderScenesReportsAFailure(bool listUnread)
    {
        await using var host = await MonitorHost.CreateAsync();
        if (listUnread)
        {
            host.Client.CataloguesTooLarge.Add(MonitorHost.StudioRemoteIdValue);
        }
        else
        {
            host.Client.EntityCatalogues[MonitorHost.StudioRemoteIdValue] =
            [
                new WhisparrCatalogueScene(
                    Scene, Scene, null, null, null, null, [], [], Monitored: false, HasFile: false, 900),
            ];
        }

        host.Client
            .AnsweringCatalogueReads(false)
            .Answering(
                nameof(IWhisparrClient.ReadStudioAsync),
                RecordingWhisparrClient.Json(200, MonitorHost.AddedStudioAtAllScenes))
            .Answering(nameof(IWhisparrClient.SetStudioScopeAsync), RecordingWhisparrClient.Json(202, "{}"))
            .Answering(nameof(IWhisparrClient.SetSceneMonitoredAsync), RecordingWhisparrClient.Json(400, "{}"));
        var studioId = await host.SeedIdentifiedStudioAsync();

        var view = await host.ChangeScopeAsync("studio", studioId, "allScenes");
        Assert.NotNull(host.Jobs.GetJob(view.JobId!));
        var progress = new RecordingJobProgress();
        await host.Jobs.RunLastAsync(progress, TestCt);

        Assert.Equal(JobUnitOutcome.Failed, Assert.Single(progress.Units).Outcome);
    }

    // The route aims this extension's stored credential at a third party, so a caller who cannot
    // configure the extension is out of reach of it.
    [Fact]
    public async Task ACallerHoldingOnlyReadIsRefused()
    {
        await using var host = await MonitorHost.CreateAsync(
            FakePrincipalAccessor.WithPermissions(Permissions.VideosRead));

        var answered = await host.ReflectOwnedAsync("studio", 1);

        Assert.Equal(HttpStatusCode.Forbidden, answered.StatusCode);
        Assert.Empty(host.Client.Verbs);
    }

    [Fact]
    public async Task MonitoringAnEntityEnqueuesExactlyOneReflectOwnedRunAndReadsNoSceneInTheRequest()
    {
        await using var host = await LinkingHost();
        var studioId = await host.SeedIdentifiedStudioAsync();
        await SeedSceneAsync(host, studioId, Scene);
        await host.ShareTheLibraryMountAsync();

        var view = await host.MonitorAsync(studioId);

        Assert.Equal(MonitorRefusalKind.None, view.Refusal);
        Assert.NotNull(host.Jobs.GetJob(view.JobId!));
        var enqueued = Assert.Single(host.Jobs.Enqueued);
        Assert.StartsWith("ext:" + host.ExtensionId + ":", enqueued.Type, StringComparison.Ordinal);
        Assert.EndsWith(ReflectOwnedJob.JobId, enqueued.Type, StringComparison.Ordinal);
        Assert.Empty(host.Client.SceneStatuses);

        await host.Jobs.RunLastAsync(new RecordingJobProgress(), TestCt);

        Assert.Equal([Scene], host.Client.SceneStatuses);
    }

    [Fact]
    public async Task TheRunAMonitorStartsIsNamedForItsEntity()
    {
        await using var host = await LinkingHost();
        var studioId = await host.SeedIdentifiedStudioAsync();
        await SeedSceneAsync(host, studioId, Scene);
        await host.ShareTheLibraryMountAsync();

        Assert.Equal(MonitorRefusalKind.None, (await host.MonitorAsync(studioId)).Refusal);

        Assert.Equal(
            "[Whisparr Sync] Link my files, Studio 1", Assert.Single(host.Jobs.Enqueued).Description);
    }

    [Fact]
    public async Task AMonitorTheInstanceRefusesEnqueuesNoRun()
    {
        await using var host = await LinkingHost();
        host.Client.Answering(
            nameof(IWhisparrClient.AddMonitoredStudioAsync), RecordingWhisparrClient.Json(400, ""));
        var studioId = await host.SeedIdentifiedStudioAsync();

        Assert.Equal(MonitorRefusalKind.InstanceRefused, (await host.MonitorAsync(studioId)).Refusal);
        Assert.Empty(host.Jobs.Enqueued);
    }

    [Fact]
    public async Task ABulkMonitorEnqueuesItsOwnBatchAndNoRunPerEntity()
    {
        await using var host = await LinkingHost();
        var studioId = await host.SeedIdentifiedStudioAsync();

        var answered = await host.PostBulkAsync(
            $$"""{"entityType":"studios","verb":"monitor","entityIds":[{{studioId}}]}""");
        answered.EnsureSuccessStatusCode();
        await host.RunEnqueuedBatchAsync(new RecordingJobProgress());

        Assert.Single(host.Jobs.Enqueued);
        Assert.DoesNotContain(
            host.Jobs.Enqueued,
            job => job.Type.EndsWith(ReflectOwnedJob.JobId, StringComparison.Ordinal));
    }

    // The entry is moved into the scene's own folder before anything is attached, and every file
    // goes to the entry the instance already holds, by its id.
    [Theory]
    [InlineData("studio")]
    [InlineData("performer")]
    public async Task AHeldSceneIsMovedIntoItsOwnFolderAndItsFilesAttachedToThatEntry(string kind)
    {
        await using var host = await HeldHost();
        var (entityId, file) = kind == "studio"
            ? await SeedStudioSceneAsync(host, Scene)
            : await SeedPerformerSceneAsync(host, Scene);

        var line = await RunAsync(host, kind, entityId);

        Assert.Equal(LinkedAndRecorded, line);
        var moved = Assert.Single(Calls(host, nameof(IWhisparrClient.MoveEntityFolderAsync)));
        Assert.Equal(31, moved.EntityId);
        Assert.Equal(FolderOf(Scene), moved.EntityFolder);
        Assert.Single(host.TreeLinks.NamesIn(FolderOf(Scene)));
        Assert.Equal([file], host.TreeLinks.Links.Values);
        var attached = Assert.Single(AttachedRows(host));
        Assert.Equal(31, attached["movieId"]!.GetValue<int>());
        Assert.StartsWith(FolderOf(Scene) + "/", attached["path"]!.GetValue<string>(), StringComparison.Ordinal);
    }

    [Fact]
    public async Task TwoStudiosSharingOneFolderEachHandOverOnlyTheirOwnScene()
    {
        await using var host = await HeldHost();
        var studioId = await host.SeedIdentifiedStudioAsync();
        await SeedSceneAsync(host, studioId, Scene);
        await SeedSceneAsync(host, await host.SeedStudioAsync(null, null), OtherScene);

        await RunAsync(host, "studio", studioId);

        Assert.Equal([Scene], host.Client.SceneStatuses);
        Assert.Empty(host.TreeLinks.NamesIn(FolderOf(OtherScene)));
    }

    [Fact]
    public async Task AnEntryAlreadyAtTheScenesFolderIsAttachedWithoutAMove()
    {
        await using var host = await HeldHost();
        host.Client.Answering(
            nameof(IWhisparrClient.ReadSceneByRemoteIdAsync),
            RecordingWhisparrClient.Json(
                200, $$"""[{"id":31,"monitored":true,"path":"{{FolderOf(Scene)}}"}]"""));
        var studioId = await host.SeedIdentifiedStudioAsync();
        await SeedSceneAsync(host, studioId, Scene);

        var line = await RunAsync(host, "studio", studioId);

        Assert.Equal(LinkedAndRecorded, line);
        Assert.Empty(Calls(host, nameof(IWhisparrClient.MoveEntityFolderAsync)));
    }

    // Whisparr deletes its record of a file it is handed again and imports it anew.
    [Fact]
    public async Task ASecondRunDoesNotHandOverAFileTheInstanceAlreadyRecords()
    {
        await using var host = await HeldHost();
        var studioId = await host.SeedIdentifiedStudioAsync();
        await SeedSceneAsync(host, studioId, Scene);
        await RunAsync(host, "studio", studioId);
        var linked = Assert.Single(host.TreeLinks.NamesIn(FolderOf(Scene)));
        Assert.Single(AttachedRows(host));

        AnsweringWithTheFile(host, linked);
        var line = await RunAsync(host, "studio", studioId);

        Assert.Equal("1 file linked, 1 imported by Whisparr.", line);
        Assert.Single(AttachedRows(host));
    }

    [Fact]
    public async Task EveryFileTheInstanceRecordsForOneSceneIsCounted()
    {
        await using var host = await HeldHost();
        var studioId = await host.SeedIdentifiedStudioAsync();
        await SeedSceneAsync(host, studioId, Scene);
        await SeedSceneAsync(host, studioId, Scene);
        await RunAsync(host, "studio", studioId);
        var links = host.TreeLinks.NamesIn(FolderOf(Scene)).ToArray();
        Assert.Equal(2, links.Length);
        AnsweringWithTheFile(host, links[0]);
        AnsweringWithTheRecords(host, links);

        var line = await RunAsync(host, "studio", studioId);

        Assert.Equal("2 files linked, 2 imported by Whisparr.", line);
        Assert.Equal(2, AttachedRows(host).Count);
    }

    // Whisparr records its own download under the name it gave it, which is no link's name.
    [Fact]
    public async Task ASceneWithADownloadOnRecordKeepsItWhenItHasSeveralLinks()
    {
        await using var host = await HeldHost();
        var (studioId, file) = await SeedStudioSceneAsync(host, Scene);
        await SeedSceneAsync(host, studioId, Scene);
        const string Downloaded = "Studio - Title WEBDL-1080p.mp4";
        Assert.Equal(
            LinkOutcome.Linked, host.TreeLinks.Link(file, FolderOf(Scene) + "/" + Downloaded));
        AnsweringWithTheFile(host, Downloaded);
        AnsweringWithTheRecords(host, Downloaded);

        await RunAsync(host, "studio", studioId);

        Assert.Empty(AttachedRows(host));
    }

    // The link to the deleted file is still in the folder, so Whisparr still records it, and the
    // scene's row still names it once the new file is imported beside it.
    [Fact]
    public async Task AFileTheReaderReplacedIsHandedOverOnceInPlaceOfTheDeletedOne()
    {
        await using var host = await HeldHost();
        var studioId = await host.SeedIdentifiedStudioAsync();
        var videoId = await host.SeedStudioSceneAsync(studioId, MonitorHost.StoredEndpoint, Scene);
        var deleted = await host.SeedSceneFileAsync(videoId, CoveRoot + "/vixen");
        await RunAsync(host, "studio", studioId);
        var deletedLink = Assert.Single(host.TreeLinks.NamesIn(FolderOf(Scene)));
        AnsweringWithTheFile(host, deletedLink);
        AnsweringWithTheRecords(host, deletedLink);
        host.TreeLinks.Forget(deleted);
        await host.SeedSceneFileAsync(videoId, CoveRoot + "/vixen");

        await RunAsync(host, "studio", studioId);

        var newLink = Assert.Single(host.TreeLinks.NamesIn(FolderOf(Scene)), name => name != deletedLink);
        string[] handedOver = [FolderOf(Scene) + "/" + deletedLink, FolderOf(Scene) + "/" + newLink];
        Assert.Equal(handedOver, AttachedRows(host).Select(row => row["path"]!.GetValue<string>()));

        AnsweringWithTheRecords(host, deletedLink, newLink);
        await RunAsync(host, "studio", studioId);

        Assert.Equal(2, AttachedRows(host).Count);
    }

    [Fact]
    public async Task AReplacedFileIsNotHandedOverWhileTheRecordedFilesCannotBeRead()
    {
        await using var host = await HeldHost();
        var studioId = await host.SeedIdentifiedStudioAsync();
        var videoId = await host.SeedStudioSceneAsync(studioId, MonitorHost.StoredEndpoint, Scene);
        var deleted = await host.SeedSceneFileAsync(videoId, CoveRoot + "/vixen");
        await RunAsync(host, "studio", studioId);
        AnsweringWithTheFile(host, Assert.Single(host.TreeLinks.NamesIn(FolderOf(Scene))));
        host.Client.Answering(
            nameof(IWhisparrClient.ReadRecordedFilesAsync), RecordingWhisparrClient.Json(500, "{}"));
        host.TreeLinks.Forget(deleted);
        await host.SeedSceneFileAsync(videoId, CoveRoot + "/vixen");

        var line = await RunAsync(host, "studio", studioId);

        Assert.Contains(ReflectOwnedJob.FilesNotReadSentence, line, StringComparison.Ordinal);
        Assert.Single(AttachedRows(host));
    }

    // A file Whisparr downloaded keeps Whisparr's name beside the link Cove made to it.
    [Fact]
    public async Task ADownloadTheInstanceAlreadyRecordsIsNotHandedOverAgainForItsLink()
    {
        await using var host = await HeldHost();
        var (studioId, file) = await SeedStudioSceneAsync(host, Scene);
        const string Downloaded = "Studio - Title WEBDL-1080p.mp4";
        Assert.Equal(
            LinkOutcome.Linked, host.TreeLinks.Link(file, FolderOf(Scene) + "/" + Downloaded));
        AnsweringWithTheFile(host, Downloaded);

        var line = await RunAsync(host, "studio", studioId);

        Assert.EndsWith("1 imported by Whisparr.", line);
        Assert.Empty(AttachedRows(host));
    }

    [Fact]
    public async Task OnlyTheLinksCoveMadeAreHandedOver()
    {
        await using var host = await HeldHost();
        var (studioId, file) = await SeedStudioSceneAsync(host, Scene);
        Assert.Equal(LinkOutcome.Linked, host.TreeLinks.Link(file, FolderOf(Scene) + "/movie.nfo"));

        await RunAsync(host, "studio", studioId);

        Assert.EndsWith(".mp4", Assert.Single(AttachedRows(host))["path"]!.GetValue<string>());
    }

    // Whisparr drops its record of the scene's file when the folder it is moved to holds none.
    [Fact]
    public async Task ASceneIsNotMovedToAFolderItsFileCouldNotBeLinkedInto()
    {
        await using var host = await HeldHost();
        host.TreeLinks.RefusesLinks = true;
        var (studioId, _) = await SeedStudioSceneAsync(host, Scene);

        var line = await RunAsync(host, "studio", studioId);

        Assert.Equal(
            "1 folder created, 0 imported by Whisparr. Some files were not linked: Cove could not "
                + "create a hard link to them. Give the account Cove runs as write access to those "
                + "files.",
            line);
        Assert.Empty(Calls(host, nameof(IWhisparrClient.MoveEntityFolderAsync)));
        Assert.Empty(AttachedRows(host));
    }

    [Fact]
    public async Task AFileTheInstanceRecordsUnderAnotherNameIsReplacedByTheLinkedOne()
    {
        await using var host = await HeldHost();
        AnsweringWithTheFile(host, "an-earlier-file.mp4");
        var studioId = await host.SeedIdentifiedStudioAsync();
        await SeedSceneAsync(host, studioId, Scene);

        await RunAsync(host, "studio", studioId);

        Assert.Single(AttachedRows(host));
    }

    // The run never adds an entry, so a scope that left the scene out stays in force.
    [Fact]
    public async Task ASceneTheInstanceHoldsNoEntryForGetsNoFolderNoEntryAndNoAttach()
    {
        await using var host = await HeldHost();
        host.Client.Answering(
            nameof(IWhisparrClient.ReadSceneByRemoteIdAsync), RecordingWhisparrClient.Json(200, "[]"));
        var studioId = await host.SeedIdentifiedStudioAsync();
        await SeedSceneAsync(host, studioId, Scene);

        var line = await RunAsync(host, "studio", studioId);

        Assert.Equal(
            "Some files were not linked. Whisparr does not have their scenes.",
            line);
        Assert.Equal([Scene], host.Client.SceneStatuses);
        Assert.Empty(host.TreeLinks.Links);
        Assert.DoesNotContain(
            host.Client.Verbs,
            verb => verb is nameof(IWhisparrClient.AddSceneAsync)
                or nameof(IWhisparrClient.MoveEntityFolderAsync)
                or nameof(RecordingWhisparrClient.AttachOwnedFilesAsync));
    }

    // An entry left where it was would have its files copied rather than linked.
    [Fact]
    public async Task AnEntryTheInstanceWouldNotMoveHasNothingAttachedAndTheRunReportsAFailure()
    {
        await using var host = await HeldHost();
        host.Client.Answering(
            nameof(IWhisparrClient.MoveEntityFolderAsync), RecordingWhisparrClient.Json(400, "[]"));
        var studioId = await host.SeedIdentifiedStudioAsync();
        await SeedSceneAsync(host, studioId, Scene);

        await host.ShareTheLibraryMountAsync();
        await host.ReflectOwnedViewAsync("studio", studioId);
        var progress = new RecordingJobProgress();
        await host.Jobs.RunLastAsync(progress, TestCt);

        Assert.Equal(
            "1 folder created, 1 file linked, 0 imported by Whisparr, 1 folder refused.",
            progress.Summaries[^1]);
        Assert.Equal(JobUnitOutcome.Failed, Assert.Single(progress.Units).Outcome);
        Assert.Empty(AttachedRows(host));
    }

    // More scenes than one page of the library's walk, so a walk that read one page and stopped
    // reads fewer.
    [Fact]
    public async Task EveryIdentifiedSceneOfTheEntityIsReadOnce()
    {
        const int scenes = 101;
        await using var host = await HeldHost();
        host.Client.Answering(
            nameof(IWhisparrClient.ReadSceneByRemoteIdAsync), RecordingWhisparrClient.Json(200, "[]"));
        var studioId = await host.SeedIdentifiedStudioAsync();
        var seeded = new List<string>(scenes);
        for (var number = 0; number < scenes; number++)
        {
            var remoteId = string.Create(
                CultureInfo.InvariantCulture, $"00000000-0000-4000-8000-{number:D12}");
            await SeedSceneAsync(host, studioId, remoteId);
            seeded.Add(remoteId);
        }

        await RunAsync(host, "studio", studioId);

        Assert.Equal(
            seeded.Order(StringComparer.Ordinal),
            host.Client.SceneStatuses.Order(StringComparer.Ordinal));
    }

    [Fact]
    public async Task ARunWhoseWhisparrStopsAnsweringStopsReadingScenesAndFailsSayingWhy()
    {
        await using var host = await HeldHost();
        host.Client.Unreachable.Add(nameof(IWhisparrClient.ReadSceneByRemoteIdAsync));
        var studioId = await host.SeedIdentifiedStudioAsync();
        for (var number = 0; number < 5; number++)
        {
            await SeedSceneAsync(
                host,
                studioId,
                string.Create(CultureInfo.InvariantCulture, $"00000000-0000-4000-8000-{number:D12}"));
        }

        await host.ShareTheLibraryMountAsync();
        Assert.NotNull((await host.ReflectOwnedViewAsync("studio", studioId)).JobId);
        var progress = new RecordingJobProgress();
        var failure = await Assert.ThrowsAsync<WhisparrStoppedAnsweringException>(
            () => host.Jobs.RunLastAsync(progress, TestCt));

        Assert.Equal(
            "Whisparr stopped answering, so nothing more was sent to it. Start Whisparr, then run "
                + "this again.",
            failure.Message);
        Assert.Equal(3, host.Client.SceneStatuses.Count);
        Assert.EndsWith(", then Whisparr stopped answering. Check that Whisparr is running.", progress.Summaries[^1], StringComparison.Ordinal);
    }

    // The library root is one the instance cannot list, so the folder built under it has no path
    // the instance can be told.
    [Fact]
    public async Task AFolderTheInstanceCannotBeToldTheWayToAttachesNothingAndSaysWhy()
    {
        await using var host = await HeldHost(libraryRoot: "/library");
        host.Client.Answering(
            nameof(IWhisparrClient.ReadInstanceFolderAsync),
            RecordingWhisparrClient.Json(200, """{"parent":"/config/library/","directories":[],"files":[]}"""));
        var studioId = await host.SeedIdentifiedStudioAsync();
        var videoId = await host.SeedStudioSceneAsync(studioId, MonitorHost.StoredEndpoint, Scene);
        await host.SeedSceneFileAsync(videoId, "/library/vixen");

        var line = await RunAsync(host, "studio", studioId, shareTheMount: false);

        Assert.StartsWith(
            "1 folder created, 1 file linked, 0 imported by Whisparr. "
                + "Nothing under /library was linked: Whisparr has no file of the right size at ",
            line,
            StringComparison.Ordinal);
        Assert.DoesNotContain(
            host.Client.Verbs,
            verb => verb is nameof(IWhisparrClient.MoveEntityFolderAsync)
                or nameof(RecordingWhisparrClient.AttachOwnedFilesAsync));
    }

    // An entity's own run has no folder pass after it, so the run says why rather than reading as
    // a clean pass with nothing to hand over.
    [Fact]
    public async Task AFileUnderNoLibraryRootAttachesNothingAndSaysWhy()
    {
        await using var host = await HeldHost();
        var studioId = await host.SeedIdentifiedStudioAsync();
        var videoId = await host.SeedStudioSceneAsync(studioId, MonitorHost.StoredEndpoint, Scene);
        await host.SeedSceneFileAsync(videoId, "/elsewhere/vixen");

        var line = await RunAsync(host, "studio", studioId);

        Assert.Equal(
            "Nothing was linked: These folders are not in a Cove library path.",
            line);
        Assert.Empty(host.TreeLinks.Links);
        Assert.DoesNotContain(
            host.Client.Verbs,
            verb => verb is nameof(IWhisparrClient.MoveEntityFolderAsync)
                or nameof(RecordingWhisparrClient.AttachOwnedFilesAsync));
    }

    [Fact]
    public async Task AnEntityWhoseFilesCarryNoSceneIdentifierSaysSoAndReadsNoScene()
    {
        await using var host = await HeldHost();
        var studioId = await host.SeedIdentifiedStudioAsync();
        await SeedSceneAsync(host, studioId, null);

        var line = await RunAsync(host, "studio", studioId);

        Assert.Equal(
            "Some files were not linked. Their videos have no ID from the metadata source "
                + "Whisparr uses.",
            line);
        Assert.Empty(host.Client.SceneStatuses);
    }

    [Fact]
    public async Task AnEntityWithNoFilesRunsToCompletionAndAttachesNothing()
    {
        await using var host = await HeldHost();
        var studioId = await host.SeedIdentifiedStudioAsync();

        var line = await RunAsync(host, "studio", studioId);

        Assert.Equal("0 imported by Whisparr.", line);
        Assert.Empty(host.Client.SceneStatuses);
    }

    // The instance makes the entity's scene entries while it reads the catalogue, so a scene read
    // before that read ends finds no entry. A list that cannot be read ends the wait.
    [Theory]
    [InlineData(true, 2)]
    [InlineData(null, 1)]
    public async Task NoSceneIsReadWhileTheEntitysCatalogueReadIsPending(bool? firstAnswer, int reads)
    {
        await using var host = await HeldHost(clock: new ImmediateClock());
        host.Client.AnsweringCatalogueReads(firstAnswer, false);
        var studioId = await host.SeedIdentifiedStudioAsync();
        await SeedSceneAsync(host, studioId, Scene);

        await RunAsync(host, "studio", studioId);

        var verbs = host.Client.Verbs;
        var pendingReads = verbs
            .Select((verb, at) => (verb, at))
            .Where(call => call.verb == nameof(IWhisparrClient.IsCatalogueReadPendingAsync))
            .Select(call => call.at)
            .ToList();
        Assert.Equal(reads, pendingReads.Count);
        Assert.True(
            pendingReads[^1] < verbs.IndexOf(nameof(IWhisparrClient.ReadSceneByRemoteIdAsync)),
            "a scene was read before the catalogue read ended");
    }

    [Fact]
    public async Task TheWaitIsReportedWhileItLasts()
    {
        await using var host = await HeldHost(clock: new ImmediateClock());
        host.Client.AnsweringCatalogueReads(true, false);
        var studioId = await host.SeedIdentifiedStudioAsync();

        await host.ShareTheLibraryMountAsync();

        var progress = new RecordingJobProgress();
        await host.ReflectOwnedViewAsync("studio", studioId);
        await host.Jobs.RunLastAsync(progress, TestCt);

        Assert.Equal(
            (0d, "Waiting for Whisparr to finish reading this studio's scene list."),
            progress.Reports[0]);
    }

    [Fact]
    public async Task AnEntityTheInstanceDoesNotHoldReadsNoCommandList()
    {
        await using var host = await HeldHost();
        host.Client.Answering(
            nameof(IWhisparrClient.ReadStudioAsync), RecordingWhisparrClient.Json(404, ""));
        var studioId = await host.SeedIdentifiedStudioAsync();
        await SeedSceneAsync(host, studioId, Scene);

        await RunAsync(host, "studio", studioId);

        Assert.DoesNotContain(nameof(IWhisparrClient.IsCatalogueReadPendingAsync), host.Client.Verbs);
        Assert.Equal([Scene], host.Client.SceneStatuses);
    }

    // The run's own line, which rides the final report.
    private static async Task<string> RunAsync(
        MonitorHost host, string kind, int coveId, bool shareTheMount = true)
    {
        if (shareTheMount)
        {
            await host.ShareTheLibraryMountAsync();
        }

        var enqueued = await host.ReflectOwnedViewAsync(kind, coveId);
        Assert.NotNull(enqueued.JobId);

        var progress = new RecordingJobProgress();
        await host.Jobs.RunLastAsync(progress, TestCt);
        Assert.Empty(host.Client.UnexpectedCalls);

        return progress.Summaries[^1];
    }

    private static IEnumerable<ActingCall> Calls(MonitorHost host, string verb)
        => host.Client.Acting.Where(call => call.Verb == verb);

    private static List<JsonObject> AttachedRows(MonitorHost host)
        => [.. Calls(host, nameof(RecordingWhisparrClient.AttachOwnedFilesAsync))
            .SelectMany(call => call.Body!.AsArray())
            .OfType<JsonObject>()];

    private static void AnsweringWithTheFile(MonitorHost host, string name)
        => host.Client.Answering(
            nameof(IWhisparrClient.ReadSceneByRemoteIdAsync),
            RecordingWhisparrClient.Json(
                200,
                $$$"""[{"id":31,"monitored":true,"path":"{{{FolderOf(Scene)}}}","hasFile":true,"movieFile":{"relativePath":"{{{name}}}"}}]"""));

    private static void AnsweringWithTheRecords(MonitorHost host, params string[] names)
        => host.Client.Answering(
            nameof(IWhisparrClient.ReadRecordedFilesAsync),
            RecordingWhisparrClient.Json(
                200,
                new JsonArray([.. names.Select(name => new JsonObject { ["relativePath"] = name })])
                    .ToJsonString()));

    private static string FolderOf(string remoteId)
        => TreePathGuard.EntityFolderIn(TreePathGuard.TreeRootUnder(CoveRoot)!, remoteId)!;

    private static async Task<string> SeedSceneAsync(MonitorHost host, int studioId, string? remoteId)
    {
        var videoId = await host.SeedStudioSceneAsync(
            studioId, remoteId is null ? null : MonitorHost.StoredEndpoint, remoteId);
        return await host.SeedSceneFileAsync(videoId, CoveRoot + "/vixen");
    }

    private static async Task<(int StudioId, string File)> SeedStudioSceneAsync(
        MonitorHost host, string remoteId)
    {
        var studioId = await host.SeedIdentifiedStudioAsync();
        return (studioId, await SeedSceneAsync(host, studioId, remoteId));
    }

    private static async Task<(int PerformerId, string File)> SeedPerformerSceneAsync(
        MonitorHost host, string remoteId)
    {
        var performerId = await host.SeedPerformerAsync(
            MonitorHost.StoredEndpoint, MonitorHost.PerformerRemoteIdValue);
        var videoId = await host.SeedPerformerSceneAsync(
            performerId, MonitorHost.StoredEndpoint, remoteId);
        return (performerId, await host.SeedSceneFileAsync(videoId, CoveRoot + "/vixen"));
    }

    private static async Task<MonitorHost> LinkingHost()
    {
        var host = await MonitorHost.CreateAsync(
            libraryConfig: new CoveConfiguration { CovePaths = [new CovePath { Path = CoveRoot }] });
        host.Client
            .AnsweringThatScenesAreHeldElsewhere();
        return host;
    }

    // The entity is one the instance holds, so the run reads its command list before any scene.
    private static async Task<MonitorHost> HeldHost(
        string libraryRoot = CoveRoot, TimeProvider? clock = null)
    {
        var host = await MonitorHost.CreateAsync(
            libraryConfig: new CoveConfiguration { CovePaths = [new CovePath { Path = libraryRoot }] },
            clock: clock);
        host.Client
            .AnsweringThatScenesAreHeldElsewhere()
            .Answering(
                nameof(IWhisparrClient.ReadStudioAsync),
                RecordingWhisparrClient.Json(200, MonitorHost.AddedStudio))
            .Answering(
                nameof(IWhisparrClient.ReadPerformerAsync), RecordingWhisparrClient.Json(200, HeldPerformer));
        return host;
    }

    // Every wait ends at once, so a run that polls reaches its next read without real time passing.
    private sealed class ImmediateClock : TimeProvider
    {
        public override ITimer CreateTimer(
            TimerCallback callback, object? state, TimeSpan dueTime, TimeSpan period)
            => base.CreateTimer(callback, state, TimeSpan.Zero, period);
    }
}
