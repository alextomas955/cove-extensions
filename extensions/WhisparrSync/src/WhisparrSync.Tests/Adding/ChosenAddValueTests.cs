using System.Globalization;
using System.Net.Http.Json;
using System.Text;
using WhisparrSync.Contracts;
using WhisparrSync.Options;
using WhisparrSync.Tests.TestSupport;
using WhisparrSync.Whisparr;

namespace WhisparrSync.Tests.Adding;

/// <summary>A gesture that adds something to Whisparr.</summary>
public enum Adder
{
    MonitorStudio,
    TrackStudio,
    MonitorNewStudioFromMissing,
    MissingCard,
    MissingSelection,
    AddAllMyScenes,
    SceneTab,
    SceneSelection,
    StudioSelection,
    LibrarySync,
}

// The studio and its scene have no file, so nothing but the settings decides what an add names. The
// instance lists another profile and another root folder first, so an add that ignores the choice
// shows up.
public sealed class ChosenAddValueTests
{
    private const string Scene = "023bacff-8d1d-4f27-bac5-bdaf833f5616";

    private const string Folders =
        """[{"id":1,"path":"/config/library","accessible":true},{"id":2,"path":"/films/","accessible":true}]""";

    private const string ProfileGone =
        "HD Films is no longer in Whisparr. Choose another quality profile in "
            + "Settings → Extensions → Whisparr Sync.";

    private const string RootFolderGone =
        "/gone is no longer a root folder in Whisparr. Choose another in "
            + "Settings → Extensions → Whisparr Sync.";

    private static CancellationToken TestCt => TestContext.Current.CancellationToken;

    public static TheoryData<Adder> EveryAdder => [.. Enum.GetValues<Adder>()];

    [Theory]
    [MemberData(nameof(EveryAdder))]
    public async Task EveryAddNamesTheChosenProfileAndRootFolderAsWhisparrSpellsIt(Adder adder)
    {
        await using var gesture = await Gesture.CreateAsync(adder, profileId: 1, rootFolder: "/films");

        await gesture.MakeAsync();

        Assert.Equal(new AddDefaults(1, "/films/"), gesture.SingleAdd());
    }

    [Theory]
    [MemberData(nameof(EveryAdder))]
    public async Task WithNothingChosenEveryAddNamesWhatWhisparrListsFirst(Adder adder)
    {
        await using var gesture = await Gesture.CreateAsync(adder, profileId: null, rootFolder: null);

        await gesture.MakeAsync();

        Assert.Equal(new AddDefaults(4, "/config/library"), gesture.SingleAdd());
    }

    // What a save leaves that moved the address and then failed. Both profiles have the same id.
    [Fact]
    public async Task AChoiceMadeInAnotherWhisparrIsNotUsed()
    {
        await using var gesture = await Gesture.CreateAsync(
            Adder.MonitorStudio, profileId: null, rootFolder: null);
        await gesture.ChooseAsync(profileId: 1, rootFolder: "/films/", chosenAt: "http://whisparr-before:6969");

        await gesture.MakeAsync();

        Assert.Equal(new AddDefaults(4, "/config/library"), gesture.SingleAdd());
    }

    // The root folder chosen with it is gone too. The profile is the one the reader is told about,
    // because it stops every add.
    [Theory]
    [InlineData(Adder.MonitorStudio, "chosenQualityProfileGone HD Films")]
    [InlineData(Adder.TrackStudio, "chosenQualityProfileGone HD Films")]
    [InlineData(Adder.MonitorNewStudioFromMissing, "chosenQualityProfileGone HD Films")]
    [InlineData(Adder.MissingCard, "chosenQualityProfileGone HD Films")]
    [InlineData(Adder.MissingSelection, "Nothing was monitored. " + ProfileGone)]
    [InlineData(Adder.AddAllMyScenes, "chosenQualityProfileGone HD Films")]
    [InlineData(Adder.SceneTab, "chosenQualityProfileGone HD Films")]
    [InlineData(Adder.SceneSelection, "Nothing was added. 1 scene skipped. " + ProfileGone)]
    [InlineData(Adder.StudioSelection, "Nothing was monitored. 1 studio skipped. " + ProfileGone)]
    [InlineData(Adder.LibrarySync, "Nothing was added. " + ProfileGone)]
    public async Task AProfileWhisparrNoLongerHasStopsEveryAddAndIsNamed(Adder adder, string said)
    {
        await using var gesture = await Gesture.CreateAsync(adder, profileId: 7, rootFolder: "/gone");

        Assert.Equal(said, await gesture.MakeAsync());
        Assert.Empty(gesture.Adds());
    }

    [Theory]
    [InlineData(Adder.MonitorStudio, "chosenRootFolderGone /gone")]
    [InlineData(Adder.TrackStudio, "chosenRootFolderGone /gone")]
    [InlineData(Adder.MonitorNewStudioFromMissing, "chosenRootFolderGone /gone")]
    [InlineData(Adder.MissingCard, "chosenRootFolderGone /gone")]
    [InlineData(Adder.MissingSelection, "Nothing was monitored. " + RootFolderGone)]
    [InlineData(Adder.AddAllMyScenes, "chosenRootFolderGone /gone")]
    [InlineData(Adder.SceneTab, "chosenRootFolderGone /gone")]
    [InlineData(Adder.SceneSelection, "Nothing was added. 1 scene skipped. " + RootFolderGone)]
    [InlineData(Adder.StudioSelection, "Nothing was monitored. 1 studio skipped. " + RootFolderGone)]
    [InlineData(Adder.LibrarySync, "Nothing was added. " + RootFolderGone + " 0 imported by Whisparr.")]
    public async Task ARootFolderWhisparrNoLongerHasStopsAnAddNoFileDecidesOneFor(Adder adder, string said)
    {
        await using var gesture = await Gesture.CreateAsync(adder, profileId: 1, rootFolder: "/gone");

        Assert.Equal(said, await gesture.MakeAsync());
        Assert.Empty(gesture.Adds());
    }

    // A run is resolved again when it starts, so a choice can go between the press and the run.
    [Fact]
    public async Task ARunThatStartsAfterTheProfileWentAddsNothingAndSaysSo()
    {
        await using var gesture = await Gesture.CreateAsync(
            Adder.AddAllMyScenes, profileId: 1, rootFolder: null);
        await gesture.Host.AddAllMissingViewAsync("studio", gesture.StudioId);
        await gesture.ChooseAsync(profileId: 7, rootFolder: null);

        Assert.Equal("Nothing was added. " + ProfileGone, await gesture.RunAsync());
        Assert.Empty(gesture.Adds());
    }

    private sealed class Gesture : IAsyncDisposable
    {
        private readonly Adder _adder;
        private readonly int _videoId;

        private Gesture(MonitorHost host, Adder adder, int studioId, int videoId)
        {
            Host = host;
            _adder = adder;
            StudioId = studioId;
            _videoId = videoId;
        }

        public MonitorHost Host { get; }

        public int StudioId { get; }

        public static async Task<Gesture> CreateAsync(Adder adder, int? profileId, string? rootFolder)
        {
            var host = await MonitorHost.CreateAsync();
            host.Client
                .AnsweringCatalogueReads(false)
                .Answering(
                    nameof(IWhisparrClient.ReadSceneByRemoteIdAsync), RecordingWhisparrClient.Json(200, "[]"))
                .Answering(
                    nameof(IWhisparrClient.ReadRootFoldersAsync), RecordingWhisparrClient.Json(200, Folders))
                .Answering(
                    nameof(IWhisparrClient.AddSceneAsync), RecordingWhisparrClient.Json(201, """{"id":31}"""))
                .Answering(
                    nameof(IWhisparrClient.TrackStudioCatalogueAsync),
                    RecordingWhisparrClient.Json(201, MonitorHost.AddedStudio));
            if (adder is Adder.AddAllMyScenes)
            {
                host.Client.Answering(
                    nameof(IWhisparrClient.ReadStudioAsync),
                    RecordingWhisparrClient.Json(200, MonitorHost.AddedStudio));
            }

            var studioId = await host.SeedIdentifiedStudioAsync();
            var videoId = await host.SeedStudioSceneAsync(studioId, MonitorHost.StoredEndpoint, Scene);
            var gesture = new Gesture(host, adder, studioId, videoId);
            await gesture.ChooseAsync(profileId, rootFolder);
            return gesture;
        }

        public async Task ChooseAsync(
            int? profileId, string? rootFolder, string chosenAt = MonitorHost.StoredAddress)
        {
            var stored = await Host.Options.LoadAsync(TestCt);
            await Host.Options.SaveAsync(
                stored with
                {
                    Connection = stored.Connection! with
                    {
                        ChosenAddValues = new ChosenAddValues
                        {
                            Address = chosenAt,
                            QualityProfile = profileId is { } id
                                ? new ChosenQualityProfile { Id = id, Name = "HD Films" }
                                : null,
                            RootFolder = rootFolder,
                        },
                    },
                },
                TestCt);
        }

        // What the reader is told: the refusal and the name a route answers with, or the line a run
        // ends on.
        public async Task<string> MakeAsync()
        {
            switch (_adder)
            {
                case Adder.MonitorStudio:
                    var monitored = await Host.MonitorAsync("studio", StudioId);
                    return Said(monitored.Refusal, monitored.GoneChoice);
                case Adder.TrackStudio:
                    return await TrackAsync(MissingEntryMode.TrackOnly);
                case Adder.MonitorNewStudioFromMissing:
                    return await TrackAsync(MissingEntryMode.MonitorNewReleases);
                case Adder.MissingCard:
                    var card = await PostAsync<MissingSceneActionResult>(
                        Host.RouteFor("studio", StudioId, "missing/" + Scene + "/monitor"), null);
                    return Said(card.Refusal, card.GoneChoice);
                case Adder.MissingSelection:
                    return await RunAsync(
                        Host.RouteFor("studio", StudioId, "missing/bulk-monitor"),
                        $$"""{"providerSceneIds":["{{Scene}}"]}""");
                case Adder.AddAllMyScenes:
                    var enqueued = await Host.AddAllMissingViewAsync("studio", StudioId);
                    return enqueued.JobId is null
                        ? Said(enqueued.Refusal, enqueued.GoneChoice)
                        : await RunAsync();
                case Adder.SceneTab:
                    var scene = await Host.SceneActionAsync(_videoId, "add");
                    return Said(scene.Refusal, scene.GoneChoice);
                case Adder.SceneSelection:
                    return await RunAsync(
                        Host.RouteUnder("/scenes/batch"),
                        string.Create(
                            CultureInfo.InvariantCulture,
                            $$"""{"entityType":"video","verb":"add","coveIds":[{{_videoId}}]}"""));
                case Adder.StudioSelection:
                    return await RunAsync(
                        Host.RouteUnder("/entities/bulk-monitor"),
                        string.Create(
                            CultureInfo.InvariantCulture,
                            $$"""{"entityType":"studios","verb":"monitor","entityIds":[{{StudioId}}]}"""));
                case Adder.LibrarySync:
                    return await RunAsync(Host.RouteUnder("/sync/run"), """{"alsoMonitor":false}""");
                default:
                    throw new InvalidOperationException($"{_adder} is no gesture.");
            }
        }

        // A run that did nothing ends as a failure, which carries the same line as its summary.
        public async Task<string> RunAsync()
        {
            var progress = new RecordingJobProgress();
            await Record.ExceptionAsync(() => Host.Jobs.RunLastAsync(progress, TestCt));
            return progress.Summaries[^1];
        }

        public IReadOnlyList<AddDefaults> Adds()
            => [.. Host.Client.Acting.Select(sent => sent.Defaults).OfType<AddDefaults>()];

        public AddDefaults SingleAdd() => Assert.Single(Adds());

        public ValueTask DisposeAsync() => Host.DisposeAsync();

        private async Task<string> TrackAsync(MissingEntryMode mode)
        {
            var tracked = await PostAsync<MissingTrackResult>(
                Host.RouteFor("studio", StudioId, "missing/track"),
                JsonContent.Create(new MissingEntryRequest(mode)));
            return Said(tracked.Outcome, tracked.GoneChoice);
        }

        private async Task<string> RunAsync(string route, string body)
        {
            using var content = new StringContent(body, Encoding.UTF8, "application/json");
            (await Host.Http.PostAsync(route, content, TestCt)).EnsureSuccessStatusCode();
            return await RunAsync();
        }

        private async Task<T> PostAsync<T>(string route, HttpContent? content)
        {
            var answered = await Host.Http.PostAsync(route, content, TestCt);
            answered.EnsureSuccessStatusCode();
            return (await answered.Content.ReadFromJsonAsync<T>(TestCt))!;
        }

        private static string Said(Enum refusal, string? goneChoice)
        {
            var name = refusal.ToString();
            return $"{char.ToLowerInvariant(name[0])}{name[1..]} {goneChoice}";
        }
    }
}
