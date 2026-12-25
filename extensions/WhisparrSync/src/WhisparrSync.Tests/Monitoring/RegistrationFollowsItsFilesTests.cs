using Cove.Core.Interfaces;
using WhisparrSync.Linking;
using WhisparrSync.Tests.TestSupport;
using WhisparrSync.Whisparr;

namespace WhisparrSync.Tests.Monitoring;

// A library on two drives, and a scene whose file is on the second one while the instance still
// records it on the first.
//
// The two roots are two devices to the filesystem below these cases: it keys a volume on the
// leading segment of a path, so a link from one to the other is refused the way the platform
// refuses one. That is what makes the journey here the same journey a reader's two drives produce.
public sealed class RegistrationFollowsItsFilesTests
{
    private const string DriveA = "/dataA";

    private const string DriveB = "/dataB";

    private const string TwoRoots =
        """[{"id":1,"path":"/dataA","accessible":true},{"id":2,"path":"/dataB","accessible":true}]""";

    private const string Scene = "023bacff-8d1d-4f27-bac5-bdaf833f5616";

    private const string AlreadyHeld =
        """[{"errorCode":"MovieExistsValidator","errorMessage":"This item has already been added"}]""";

    private const string Accepted = """{"id":31,"path":"/dataB"}""";

    private static string FolderOn(string root)
        => TreePathGuard.EntityFolderIn(
            TreePathGuard.TreeRootUnder(root)!, Scene)!;

    [Fact]
    public async Task AsceneWhoseFileChangedDriveIsRecordedOnTheDriveItIsOnNow()
    {
        await using var host = await HostAsync(recordedAt: FolderOn(DriveA));
        await SeedSceneOnAsync(host, DriveB);

        await host.RunLibrarySyncAsync();

        var moved = Assert.Single(Moves(host));
        Assert.Equal(DriveB, moved.Folder);
        Assert.Equal(FolderOn(DriveB), moved.EntityFolder);
    }

    // The order is the safety invariant of this whole journey: the instance rewrites its own
    // file records to the new folder without reading it, so a move sent before the links exist
    // leaves the instance reporting a file at a path nothing holds.
    [Fact]
    public async Task TheMoveIsSentOnlyOnceTheNewDrivesLinkExists()
    {
        await using var host = await HostAsync(recordedAt: FolderOn(DriveA));
        var movedFirst = false;
        host.TreeLinks.Watching = _ => movedFirst |= Moves(host).Any();
        await SeedSceneOnAsync(host, DriveB);

        await host.RunLibrarySyncAsync();

        Assert.Single(Moves(host));
        Assert.Single(host.TreeLinks.NamesIn(FolderOn(DriveB)));
        Assert.False(movedFirst, "the registration was moved before the link under it existed");
    }

    // The lookup row names the scene's id and folder, so nothing is read between it and the move.
    [Fact]
    public async Task AsceneTheLookupFindsHeldIsMovedWithNoFurtherReadOfIt()
    {
        await using var host = await HostAsync(recordedAt: FolderOn(DriveA));
        host.Client.HeldSceneCards[Scene] = new WhisparrHeldCard(true, true, 31, FolderOn(DriveA));
        await SeedSceneOnAsync(host, DriveB);

        await host.RunLibrarySyncAsync();

        Assert.Equal(FolderOn(DriveB), Assert.Single(Moves(host)).EntityFolder);
        var verbs = host.Client.Verbs;
        var lookup = verbs.IndexOf(nameof(IWhisparrClient.ReadHeldSceneCardsAsync));
        var move = verbs.IndexOf(nameof(IWhisparrClient.MoveEntityFolderAsync));
        Assert.Equal(
            [nameof(IWhisparrClient.ReadHeldSceneCardsAsync), nameof(IWhisparrClient.MoveEntityFolderAsync)],
            verbs[lookup..(move + 1)]);
    }

    [Fact]
    public async Task AsceneTheInstanceRecordsAtTheFolderThisRunIntendsIsNotMoved()
    {
        await using var host = await HostAsync(recordedAt: FolderOn(DriveB));
        await SeedSceneOnAsync(host, DriveB);

        await host.RunLibrarySyncAsync();

        Assert.Empty(Moves(host));
    }

    // An import Whisparr dropped, such as one queued when it restarted, leaves the scene in its folder
    // with no file. Nothing moves, so the move's answer is not there to name the entry.
    [Theory]
    [InlineData(false, 1)]
    [InlineData(true, 0)]
    public async Task AsceneAlreadyInItsFolderHasItsFileHandedOverOnlyWhereTheInstanceHasNone(
        bool hasFile, int handedOver)
    {
        await using var host = await HostAsync(recordedAt: FolderOn(DriveB));
        host.Client.HeldSceneCards[Scene] = new WhisparrHeldCard(true, hasFile, 31, FolderOn(DriveB));
        await SeedSceneOnAsync(host, DriveB);

        await host.RunLibrarySyncAsync();

        Assert.Empty(Moves(host));
        Assert.Equal(
            handedOver,
            host.Client.Verbs.Count(verb => verb == nameof(RecordingWhisparrClient.AttachOwnedFilesAsync)));
    }

    // Whisparr drops its record of the scene's file when the folder it is moved to holds none.
    [Fact]
    public async Task AsceneWhoseFileCouldNotBeLinkedIsNotMoved()
    {
        await using var host = await HostAsync(recordedAt: FolderOn(DriveA));
        host.TreeLinks.RefusesLinks = true;
        await SeedSceneOnAsync(host, DriveB);

        await host.RunLibrarySyncAsync();

        Assert.Empty(Moves(host));
    }

    [Theory]
    [InlineData(false, 1)]
    [InlineData(true, 0)]
    public async Task AheldSceneCoveCannotMakeAFolderForHasItsFileHandedOverOnlyWhereTheInstanceHasNone(
        bool hasFile, int handedOver)
    {
        await using var host = await HostAsync(recordedAt: DriveB + "/scenes/held");
        host.TreeLinks.RefusesWrites = true;
        host.Client.HeldSceneCards[Scene] =
            new WhisparrHeldCard(true, hasFile, 31, DriveB + "/scenes/held");
        await SeedSceneOnAsync(host, DriveB);

        await host.RunLibrarySyncAsync();

        Assert.Equal(
            handedOver,
            host.Client.Verbs.Count(verb => verb == nameof(RecordingWhisparrClient.AttachOwnedFilesAsync)));
    }

    // The name left on the drive the file is no longer on. Nothing here removes it: no library file
    // answers to it any more, which is what the pass over the tree's own folders decides from.
    [Fact]
    public async Task TheNameLeftOnTheOldDriveIsTakenBackAndTheFilesBytesExistOnce()
    {
        await using var host = await HostAsync(recordedAt: FolderOn(DriveA));
        var onTheOldDrive = DriveA + "/scenes/the scene.mp4";
        var stranded = TreePathGuard.LinkPathIn(
            FolderOn(DriveA), host.TreeLinks.Identify(onTheOldDrive)!.Identity, onTheOldDrive)!;
        Assert.Equal(LinkOutcome.Linked, host.TreeLinks.Link(onTheOldDrive, stranded));
        host.TreeLinks.Forget(onTheOldDrive);
        var onTheNewDrive = await SeedSceneOnAsync(host, DriveB);

        await host.RunLibrarySyncAsync();

        Assert.Empty(host.TreeLinks.NamesIn(FolderOn(DriveA)));
        Assert.Equal([onTheNewDrive], host.TreeLinks.Links.Values);
    }

    [Fact]
    public async Task AsceneTheInstanceRefusedToMoveGetsNoFileFromTheNewFolder()
    {
        await using var host = await HostAsync(
            recordedAt: FolderOn(DriveA), moveAnswer: RecordingWhisparrClient.Json(400, "{}"));
        host.Client.HeldSceneCards[Scene] = new WhisparrHeldCard(true, false, 31, FolderOn(DriveA));
        await SeedSceneOnAsync(host, DriveB);

        await Assert.ThrowsAsync<InvalidOperationException>(host.RunLibrarySyncAsync);

        Assert.Single(Moves(host));
        Assert.DoesNotContain(nameof(RecordingWhisparrClient.AttachOwnedFilesAsync), host.Client.Verbs);
    }

    // In the words the registration pass already uses, so one act reads one way.
    [Fact]
    public async Task TheRunSaysHowManyRegistrationsFollowedTheirFiles()
    {
        await using var host = await HostAsync(recordedAt: FolderOn(DriveA));
        await SeedSceneOnAsync(host, DriveB);

        var ending = await host.RunLibrarySyncAsync();

        Assert.Contains(
            "1 moved to the root holding their files", ending, StringComparison.Ordinal);
        Assert.DoesNotContain("failed", ending, StringComparison.Ordinal);
    }

    // A refusal is a state a reader acts on: that scene is recorded where none of its files sit
    // until a later run moves it. It is counted rather than reported as a scene already held.
    [Fact]
    public async Task ARunTheInstanceRefusedTheMoveOnCountsItFailedAndNamesNoScene()
    {
        await using var host = await HostAsync(
            recordedAt: FolderOn(DriveA), moveAnswer: RecordingWhisparrClient.Json(400, "{}"));
        await SeedSceneOnAsync(host, DriveB);

        var failure = await Assert.ThrowsAsync<InvalidOperationException>(host.RunLibrarySyncAsync);

        var ending = failure.Message;
        Assert.Contains("1 failed", ending, StringComparison.Ordinal);
        Assert.DoesNotContain(
            "moved to the root holding their files", ending, StringComparison.Ordinal);
        Assert.DoesNotContain(Scene, ending, StringComparison.Ordinal);
    }

    // Whisparr answered the move, and the read limit is Cove's own.
    [Fact]
    public async Task AMoveAnsweredTooLargeToReadIsNotCountedAsRefused()
    {
        await using var host = await HostAsync(
            recordedAt: FolderOn(DriveA), moveAnswer: RecordingWhisparrClient.TooLargeToRead());
        await SeedSceneOnAsync(host, DriveB);

        var failure = await Assert.ThrowsAsync<InvalidOperationException>(host.RunLibrarySyncAsync);

        Assert.Equal(
            "0 scenes added, 1 with no readable answer from Whisparr.", failure.Message);
    }

    private static IEnumerable<ActingCall> Moves(MonitorHost host)
        => host.Client.Acting.Where(
            call => call.Verb == nameof(IWhisparrClient.MoveEntityFolderAsync));

    private static async Task<string> SeedSceneOnAsync(MonitorHost host, string root)
    {
        var studioId = await host.SeedStudioAsync(null, null);
        var videoId = await host.SeedStudioSceneAsync(
            studioId, MonitorHost.StoredEndpoint, Scene);
        return await host.SeedSceneFileAsync(videoId, root + "/scenes");
    }

    private static async Task<MonitorHost> HostAsync(
        string recordedAt, WhisparrResponse? moveAnswer = null)
    {
        var host = await MonitorHost.CreateAsync(
            libraryConfig: new CoveConfiguration
            {
                CovePaths = [new CovePath { Path = DriveA }, new CovePath { Path = DriveB }],
            });

        host.Client
            .Answering(nameof(IWhisparrClient.ReadRootFoldersAsync), RecordingWhisparrClient.Json(200, TwoRoots))
            .Answering(
                nameof(RecordingWhisparrClient.AttachOwnedFilesAsync), RecordingWhisparrClient.Json(200, "{}"))
            .Answering(
                nameof(IWhisparrClient.AddSceneAsync),
                RecordingWhisparrClient.Json(400, AlreadyHeld))
            .Answering(
                nameof(IWhisparrClient.MoveEntityFolderAsync),
                moveAnswer ?? RecordingWhisparrClient.Json(202, Accepted));

        // The row the per-scene read answers, which is the only thing that says where the instance
        // records a scene: an add for one it already holds is refused and says nothing about it.
        host.Client.Answering(
            nameof(IWhisparrClient.ReadSceneByRemoteIdAsync),
            RecordingWhisparrClient.Json(
                200,
                $$"""[{"id":31,"monitored":true,"path":"{{recordedAt}}"}]"""));

        return host;
    }
}
