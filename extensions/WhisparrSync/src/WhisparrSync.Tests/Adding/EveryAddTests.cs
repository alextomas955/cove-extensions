using System.Net;
using System.Text.Json.Nodes;
using WhisparrSync.Contracts;
using WhisparrSync.Tests.TestSupport;

namespace WhisparrSync.Tests.Adding;

public enum Adder
{
    MonitorStudio,
    TrackStudio,
    MonitorNewStudioFromMissing,
    MissingCard,
    MissingSelection,
    SyncMyScenes,
    SceneTab,
    SceneSelection,
    StudioSelection,
    StudioSelectionSync,
    LibrarySync,
}

// Whisparr lists another profile first, and two other root folders, of which it does not reach the
// first. So an add that takes the first by mistake shows.
public sealed class EveryAddTests
{
    private const string FirstReachedRootFolder = "/films";

    private const string ProfileGone =
        "The quality profile \"HD Films\" is no longer in Whisparr. Choose another one in "
            + "Settings → Extensions → Whisparr Sync.";

    private const string NoRootFolder =
        "Whisparr has no root folder for /data2. Add one in Whisparr's Settings → Media Management.";

    private const string FolderNotSeen =
        "Nothing was added.\nCove does not know where the video folder is in Whisparr. See \"Library paths\" in "
            + "Settings → Extensions → Whisparr Sync.";

    public static TheoryData<Adder> EveryAdder => [.. Enum.GetValues<Adder>()];

    [Theory]
    [MemberData(nameof(EveryAdder))]
    public async Task WithNothingChosenAndNoFileAnAddNamesTheFirstProfileAndTheFirstRootFolderWhisparrReaches(Adder adder)
    {
        await using var host = await StartAsync(adder);

        await MakeAsync(host, adder);

        Assert.Equal((FirstProfile(host), FirstReachedRootFolder), NamedIn(Assert.Single(Adds(host))));
    }

    [Theory]
    [MemberData(nameof(EveryAdder))]
    public async Task AnAddNamesTheChosenProfileAndTheRootFolderTheFilesAreIn(Adder adder)
    {
        await using var host = await StartAsync(adder);
        await host.AddFileAsync(host.LibraryFolder + "/owned/scene.mp4", videoId: 1);
        var chosen = host.Whisparr.QualityProfiles[^1]!["id"]!.GetValue<int>();
        await host.ChooseProfileAsync(chosen);

        await MakeAsync(host, adder);

        Assert.Equal((chosen, WhisparrDouble.RootFolder), NamedIn(Assert.Single(Adds(host))));
    }

    // What a save leaves that moved the address and then failed. Both have a profile with that id.
    [Fact]
    public async Task AProfileChosenInAnotherWhisparrIsNotUsed()
    {
        await using var host = await StartAsync(Adder.MonitorStudio);
        await host.ChooseProfileAsync(
            host.Whisparr.QualityProfiles[^1]!["id"]!.GetValue<int>(), "http://whisparr-before:6969");

        await MakeAsync(host, Adder.MonitorStudio);

        Assert.Equal((FirstProfile(host), FirstReachedRootFolder), NamedIn(Assert.Single(Adds(host))));
    }

    // Another profile can download the wrong quality with nothing to show it.
    [Theory]
    [InlineData(Adder.MonitorStudio, "chosenQualityProfileGone HD Films")]
    [InlineData(Adder.TrackStudio, "chosenQualityProfileGone HD Films")]
    [InlineData(Adder.MonitorNewStudioFromMissing, "chosenQualityProfileGone HD Films")]
    [InlineData(Adder.MissingCard, "chosenQualityProfileGone HD Films")]
    [InlineData(Adder.MissingSelection, "Nothing was monitored. " + ProfileGone)]
    [InlineData(Adder.SyncMyScenes, "Nothing was added.\n" + ProfileGone)]
    [InlineData(Adder.SceneTab, "chosenQualityProfileGone HD Films")]
    [InlineData(Adder.SceneSelection, "Nothing was added. 1 scene skipped.\n" + ProfileGone)]
    [InlineData(Adder.StudioSelection, "Nothing was monitored. 1 studio skipped. " + ProfileGone)]
    [InlineData(Adder.StudioSelectionSync, "Nothing was added.\n" + ProfileGone)]
    [InlineData(Adder.LibrarySync, "Nothing was added. " + ProfileGone)]
    public async Task AProfileWhisparrNoLongerHasStopsEveryAddAndIsNamed(Adder adder, string said)
    {
        await using var host = await StartAsync(adder);
        await host.ChooseProfileAsync(id: 77);

        Assert.Equal(said, await MakeAsync(host, adder));
        Assert.Empty(Adds(host));
    }

    // Cove knows where Whisparr sees the library folder, and Whisparr has no root folder there.
    // Telling the user to enter that path would send them to a field that is right already.
    [Theory]
    [InlineData(Adder.MonitorStudio, "noRootFolderInThisLibraryPath /data2")]
    [InlineData(Adder.TrackStudio, "noRootFolderInThisLibraryPath /data2")]
    [InlineData(Adder.MonitorNewStudioFromMissing, "noRootFolderInThisLibraryPath /data2")]
    [InlineData(Adder.MissingCard, "noRootFolderInThisLibraryPath /data2")]
    [InlineData(Adder.MissingSelection, "Nothing was monitored. " + NoRootFolder)]
    [InlineData(Adder.SyncMyScenes, "Nothing was added.\n" + NoRootFolder)]
    [InlineData(Adder.SceneTab, "noRootFolderInThisLibraryPath /data2")]
    [InlineData(Adder.SceneSelection, "Nothing was added. 1 scene skipped.\n" + NoRootFolder)]
    [InlineData(Adder.StudioSelection, "Nothing was monitored. 1 studio skipped. " + NoRootFolder)]
    [InlineData(Adder.StudioSelectionSync, "Nothing was added.\n" + NoRootFolder)]
    [InlineData(
        Adder.LibrarySync,
        "Nothing was added. 1 scene not added to Whisparr. " + NoRootFolder)]
    public async Task ALibraryFolderWithNoRootFolderOfWhisparrStopsEveryAddAndIsNamed(Adder adder, string said)
    {
        await using var host = await StartAsync(adder);
        var library = host.AddLibraryFolder("/data2");
        await host.AddFileAsync(library + "/clips/scene.mp4", videoId: 1);
        await host.PutAsync<JsonObject>(
            "addressing/folder-mappings", new { coveRoot = library, instancePath = "/data2" });

        Assert.Equal(said, await MakeAsync(host, adder));
        Assert.Empty(Adds(host));
    }

    // The settings page asks for the path of a library folder once something was refused for it,
    // and the refusal sends the user there.
    [Theory]
    [InlineData(Adder.MonitorStudio, "noAgreedRootForThisEntity")]
    [InlineData(Adder.TrackStudio, "noAgreedRootForThisEntity")]
    [InlineData(Adder.MissingCard, "noAgreedRootForThisEntity")]
    [InlineData(Adder.SyncMyScenes, FolderNotSeen)]
    [InlineData(Adder.StudioSelectionSync, FolderNotSeen)]
    [InlineData(Adder.SceneTab, "noAgreedRootForThisEntity")]
    public async Task ALibraryFolderWhisparrDoesNotSeeStopsTheAddAndIsAskedForOnTheSettingsPage(
        Adder adder, string said)
    {
        await using var host = await StartAsync(adder);
        var unseen = host.AddLibraryFolder("/unseen");
        await host.AddFileAsync(unseen + "/scene.mp4", videoId: 1);

        Assert.Equal(said, await MakeAsync(host, adder));

        Assert.Empty(Adds(host));
        Assert.Equal(LibraryPathState.NeedsPath, await StateAsync());

        // The setup is ready without this folder, and the add still needs it.
        await host.PostAsync<SetupCheckView>("setup/check");
        Assert.Equal(LibraryPathState.NeedsPath, await StateAsync());

        async Task<LibraryPathState> StateAsync()
            => Assert.Single(
                (await host.GetAsync<FolderAgreementView>("addressing/folder-mappings")).Roots,
                root => root.Root == unseen).State;
    }

    [Theory]
    [InlineData("GET qualityprofile", 401)]
    [InlineData("GET qualityprofile", 500)]
    [InlineData("GET rootfolder", 401)]
    [InlineData("GET rootfolder", 500)]
    public async Task AListWhisparrRefusedIsNotReportedAsAnEmptyOne(string refused, int status)
    {
        await using var host = await StartAsync(Adder.MonitorStudio);
        host.Whisparr.Answering = sent => sent.ToString() == refused
            ? new HttpResponseMessage((HttpStatusCode)status)
            : null;

        Assert.Equal("instanceRefused", await MakeAsync(host, Adder.MonitorStudio));
        Assert.Empty(Adds(host));
    }

    // The tab of a scene has its own words for each reason.
    [Theory]
    [InlineData("no quality profile", "noQualityProfile")]
    [InlineData("no root folder", "noRootFolder")]
    [InlineData("GET qualityprofile", "answerTooLargeToRead")]
    public async Task TheSceneTabNamesTheReasonItsAddWasNotMade(string wrong, string refusal)
    {
        await using var host = await StartAsync(Adder.SceneTab);
        if (wrong == "no quality profile")
        {
            host.Whisparr.QualityProfiles.Clear();
        }

        if (wrong == "no root folder")
        {
            host.Whisparr.RootFolders.Clear();
        }

        host.Whisparr.Answering = sent => sent.ToString() == wrong ? WhisparrDouble.TooLong() : null;

        Assert.Equal(refusal, await MakeAsync(host, Adder.SceneTab));
        Assert.Empty(Adds(host));
    }

    // The status says the add was made, however long its answer is.
    [Theory]
    [InlineData(Adder.SceneTab, "none")]
    [InlineData(Adder.MonitorStudio, "0 files linked.")]
    [InlineData(Adder.TrackStudio, "none")]
    public async Task AnAddWithAnAnswerTooLongToReadIsMade(Adder adder, string said)
    {
        await using var host = await StartAsync(adder);
        host.Whisparr.AnsweringAfter = sent => sent.ToString() is "POST movie" or "POST studio"
            ? WhisparrDouble.TooLong(HttpStatusCode.Created)
            : null;

        Assert.Equal(said, await MakeAsync(host, adder));
        Assert.Single(Adds(host));
    }

    // Whisparr turned the add down, and the list that says why was not read.
    [Fact]
    public async Task AnAddTurnedDownBeforeTheConnectionIsLostSaysWhisparrWasNotReached()
    {
        await using var host = await StartAsync(Adder.SceneTab);
        host.Whisparr.Answering = sent => sent.ToString() switch
        {
            "POST movie" => WhisparrDouble.Json(HttpStatusCode.Conflict, "{}"),
            "GET exclusions" when host.Whisparr.Writes.Count > 0 => WhisparrDouble.Lost(),
            _ => null,
        };

        Assert.Equal("didNotReachWhisparr", await MakeAsync(host, Adder.SceneTab));
        Assert.Single(Adds(host));
    }

    // A studio with one scene that has no file, against a Whisparr that holds neither.
    private static async Task<WhisparrSyncHost> StartAsync(Adder adder)
    {
        var host = await WhisparrSyncHost.StartSetUpAsync();
        var studio = await host.Library.StudioAsync(ExampleLibrary.Studio);
        await host.Library.SceneAsync(ExampleLibrary.OwnedScene, studio);
        host.Whisparr.Knows(ExampleLibrary.OwnedScene, ExampleLibrary.Studio);
        host.Whisparr.Knows(ExampleLibrary.OtherScene, ExampleLibrary.Studio);
        ListFirst(host.Whisparr.QualityProfiles, host.Whisparr.HoldsQualityProfile("Another Profile"));
        await host.AddFileAsync(host.AddLibraryFolder(FirstReachedRootFolder) + "/a film/film.mp4");
        ListFirst(host.Whisparr.RootFolders, host.Whisparr.HoldsRootFolder(FirstReachedRootFolder));
        if (adder is Adder.SyncMyScenes or Adder.StudioSelectionSync)
        {
            host.Whisparr.HoldsStudio(ExampleLibrary.Studio);
        }

        ListFirst(
            host.Whisparr.RootFolders,
            host.Whisparr.HoldsRootFolder(FirstReachedRootFolder + "/gone", accessible: false));
        await host.HoldSetupAsync();
        return host;
    }

    private static void ListFirst(JsonArray rows, JsonObject row)
    {
        rows.Remove(row);
        rows.Insert(0, row);
    }

    // What the user is told: the refusal a route answers and what it names, or the line a job ends
    // on.
    private static async Task<string> MakeAsync(WhisparrSyncHost host, Adder adder)
    {
        var (route, body) = Press(adder);
        var answered = await host.PostAsync<JsonObject>(route, body);
        if (answered["jobId"] is not null)
        {
            return (await host.RunJobsAsync()).Summaries is [.., var said] ? said : host.LastJob.Error!;
        }

        return string.Join(' ', new[] { "kind", "goneQualityProfile", "libraryPath" }
            .Select(member => answered["refusal"]![member]?.GetValue<string>())
            .Where(said => said is not null));
    }

    private static (string Route, object? Body) Press(Adder adder)
        => adder switch
        {
            Adder.MonitorStudio => ("entity/studio/1/monitor", null),
            Adder.TrackStudio => ("entity/studio/1/missing/track", new { mode = "trackOnly" }),
            Adder.MonitorNewStudioFromMissing
                => ("entity/studio/1/missing/track", new { mode = "monitorNewReleases" }),
            Adder.MissingCard => ($"entity/studio/1/missing/{ExampleLibrary.OtherScene}/monitor", null),
            Adder.MissingSelection => (
                "entity/studio/1/missing/bulk-monitor",
                new { providerSceneIds = new[] { ExampleLibrary.OtherScene }, verb = "monitor" }),
            Adder.SyncMyScenes => ("entity/studio/1/sync-scenes", null),
            Adder.SceneTab => ("scene/1/add", null),
            Adder.SceneSelection
                => ("scenes/batch", new { entityType = "video", verb = "sync", coveIds = new[] { 1 } }),
            Adder.StudioSelection => (
                "entities/bulk-monitor",
                new { entityType = "studios", verb = "monitor", entityIds = new[] { 1 } }),
            Adder.StudioSelectionSync => (
                "entities/bulk-monitor",
                new { entityType = "studios", verb = "syncScenes", entityIds = new[] { 1 } }),
            Adder.LibrarySync => ("sync/run", new { alsoMonitor = false }),
            _ => throw new ArgumentOutOfRangeException(nameof(adder), adder, "This is no gesture."),
        };

    private static int FirstProfile(WhisparrSyncHost host)
        => host.Whisparr.QualityProfiles[0]!["id"]!.GetValue<int>();

    private static List<SentRequest> Adds(WhisparrSyncHost host)
        => [.. host.Whisparr.Writes.Where(sent => sent.ToString() is "POST studio" or "POST movie")];

    private static (int Profile, string RootFolder) NamedIn(SentRequest add)
        => (add.Json!["qualityProfileId"]!.GetValue<int>(), add.Json["rootFolderPath"]!.GetValue<string>());
}
