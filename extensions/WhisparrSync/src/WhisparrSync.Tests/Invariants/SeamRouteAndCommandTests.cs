using System.Text.Json.Nodes;
using WhisparrSync.Contracts;
using WhisparrSync.Tests.TestSupport;
using WhisparrSync.Whisparr;

namespace WhisparrSync.Tests.Invariants;

// These tests state which requests the declared surface can express and which it cannot. The sets
// below are transcribed by hand rather than gathered from the code they check, and the routes and
// commands are observed by driving every member of the seam over a recording handler.
public sealed class SeamRouteAndCommandTests
{
    // The routes this product composes itself, transcribed by hand from the seam's own constants.
    private static readonly string[] DeclaredRoutes =
    [
        "api/v5/notification",
        "api/v5/studio",
        "api/v5/performer",
        "api/v5/exclusions",
        "api/v5/movie",
    ];

    // Every route a member of the seam sends on, transcribed from one drive of every member. The
    // generated client declares an operation for every route Whisparr serves, so a gathered set
    // would name many this product never calls.
    private static readonly string[] SentRoutes =
    [
        "api/v5/command",
        "api/v5/config/mediamanagement",
        "api/v5/config/metadatasource",
        "api/v5/config/naming",
        "api/v5/exclusions",
        "api/v5/filesystem",
        "api/v5/history",
        "api/v5/manualimport",
        "api/v5/movie",
        "api/v5/movie/list",
        "api/v5/notification",
        "api/v5/notification/schema",
        "api/v5/performer",
        "api/v5/performer/editor",
        "api/v5/qualityprofile",
        "api/v5/rootfolder",
        "api/v5/studio",
        "api/v5/studio/editor",
        "api/v5/studio/list",
        "api/v5/system/status",
    ];

    // The acting members are named here rather than gathered, so a member that could add something
    // and was not written down fails.
    [Fact]
    [Trait(SafetyInvariant.Trait, SafetyInvariant.EveryAddIsNonGrabbing)]
    public void EveryMemberThatCanAddToAnInstanceIsAnActingMember()
        => Assert.Equal(
            [
                nameof(IWhisparrClient.AddMonitoredPerformerAsync),
                nameof(IWhisparrClient.AddMonitoredStudioAsync),
                nameof(IWhisparrClient.AddSceneAsync),
                nameof(IWhisparrClient.AddSceneExclusionAsync),
                nameof(IWhisparrClient.AttachOwnedFilesAsync),
                nameof(IWhisparrClient.MoveEntityFolderAsync),
                nameof(IWhisparrClient.RefreshCatalogueAsync),
                nameof(IWhisparrClient.RemoveSceneExclusionAsync),
                nameof(IWhisparrClient.SetPerformerMonitoredAsync),
                nameof(IWhisparrClient.SetSceneMonitoredAsync),
                nameof(IWhisparrClient.SetStudioMonitoredAsync),
                nameof(IWhisparrClient.SetStudioScopeAsync),
                nameof(IWhisparrClient.TrackPerformerCatalogueAsync),
                nameof(IWhisparrClient.TrackStudioCatalogueAsync),
            ],
            OutboundSeam.MembersOf(WhisparrVerbClass.Act));

    // Exact equality both times. A fifth verb class fails here rather than being classed by whoever
    // added it, and a route the client can issue that nobody transcribed fails here rather than
    // reaching an instance unnamed.
    [Fact]
    [Trait(SafetyInvariant.Trait, SafetyInvariant.OnlyAnExplicitSearchGrabs)]
    public void TheVerbClassVocabularyAndTheDeclaredRoutesAreExactlyTheTranscribedSets()
    {
        Assert.Equal(
            [
                WhisparrVerbClass.Read,
                WhisparrVerbClass.Configure,
                WhisparrVerbClass.Act,
                WhisparrVerbClass.Grab,
            ],
            Enum.GetValues<WhisparrVerbClass>());

        Assert.Equal(DeclaredRoutes.Order().ToList(), RoutesDeclaredByTheSeam().Order().ToList());
    }

    // The drive table names every member once, so a member added to the seam and left out of it fails
    // here before the two drives below can miss it.
    [Fact]
    [Trait(SafetyInvariant.Trait, SafetyInvariant.OnlyAnExplicitSearchGrabs)]
    public void TheDriveReachesEveryMemberOfTheSeam()
        => Assert.Equal(
            typeof(IWhisparrClient).GetMethods().Select(method => method.Name).Order().ToList(),
            Drives.Select(drive => drive.Member).Order().ToList());

    // Driven rather than read off a constant, because the generated client composes the route and
    // only a request it made shows what it composed. The equality runs both directions: a member
    // reaching a route nobody wrote down fails, and so does a transcribed route no call drives.
    [Fact]
    [Trait(SafetyInvariant.Trait, SafetyInvariant.OnlyAnExplicitSearchGrabs)]
    public async Task EveryRouteTheSeamSendsOnWasTranscribed()
    {
        var handler = BodyRecordingHandler.AnsweringByPath(AnswerFor);
        using var http = new HttpClient(handler);
        var instance = TestWhisparrClient.Over(http, handler);

        // The status read runs before any instance is bound, so it sits on the transport. Driven
        // here all the same: its route is one this product sends on.
        await TestWhisparrClient.TransportOver(http, handler)
            .ReadStatusAsync(TestWhisparrClient.Instance, TestWhisparrClient.ApiKey, TestCt);
        foreach (var drive in Drives)
        {
            await drive.Call(instance);
        }

        Assert.Equal(
            SentRoutes.Order().ToList(),
            handler.Requests
                .Select(request => TranscribedRouteFor(request.Path))
                .Distinct()
                .Order()
                .ToList());
    }

    // Every member is driven on a handler of its own and every command it posts is read back by name.
    // A search command is one whose name asks the instance to look for a release, which is what makes
    // it a grab; a member that sent one and is not on this list would download on a path no user
    // named as a search.
    [Fact]
    [Trait(SafetyInvariant.Trait, SafetyInvariant.OnlyAnExplicitSearchGrabs)]
    public async Task OnlyTheTwoSearchMembersSendASearchCommand()
    {
        var searching = new List<string>();
        var anyCommand = false;
        foreach (var drive in Drives)
        {
            var handler = BodyRecordingHandler.AnsweringByPath(AnswerFor);
            using var http = new HttpClient(handler);
            await drive.Call(TestWhisparrClient.Over(http, handler));

            var commands = handler.Requests
                .Where(request => request.Method == HttpMethod.Post
                    && request.Path.EndsWith("/command", StringComparison.Ordinal))
                .Select(request => JsonNode.Parse(request.Body)?["name"]?.GetValue<string>())
                .ToList();
            anyCommand |= commands.Count > 0;
            if (commands.Any(name => name?.EndsWith("Search", StringComparison.Ordinal) == true))
            {
                searching.Add(drive.Member);
            }
        }

        // The positive control: a drive that posted no command at all would leave the list empty.
        Assert.True(anyCommand);
        Assert.Equal(
            [nameof(IWhisparrClient.SearchMonitoredAsync), nameof(IWhisparrClient.SearchSceneAsync)],
            searching.Order());
    }

    private static CancellationToken TestCt => TestContext.Current.CancellationToken;

    private static AddDefaults Defaults => new(4, "/config/library");

    // One call per member, with arguments that reach the request each member composes.
    private static IReadOnlyList<(string Member, Func<IWhisparrClient, Task> Call)> Drives { get; } =
    [
        (nameof(IWhisparrClient.ReadNotificationSchemaAsync), c => c.ReadNotificationSchemaAsync(TestCt)),
        (nameof(IWhisparrClient.ListNotificationsAsync), c => c.ListNotificationsAsync(TestCt)),
        (nameof(IWhisparrClient.ReadRootFoldersAsync), c => c.ReadRootFoldersAsync(TestCt)),
        (nameof(IWhisparrClient.ReadMetadataSourceAsync), c => c.ReadMetadataSourceAsync(TestCt)),
        (nameof(IWhisparrClient.ReadQualityProfilesAsync), c => c.ReadQualityProfilesAsync(TestCt)),
        (nameof(IWhisparrClient.ReadHistoryAsync), c => c.ReadHistoryAsync(1, 10, TestCt)),
        (nameof(IWhisparrClient.ReadCommandAsync), c => c.ReadCommandAsync(8123, TestCt)),
        (nameof(IWhisparrClient.CreateNotificationAsync),
            c => c.CreateNotificationAsync(new JsonObject(), TestCt)),
        (nameof(IWhisparrClient.UpdateNotificationAsync),
            c => c.UpdateNotificationAsync(3, new JsonObject(), TestCt)),
        (nameof(IWhisparrClient.ReadStudioAsync), c => c.ReadStudioAsync("studio-1", TestCt)),
        (nameof(IWhisparrClient.AddMonitoredStudioAsync),
            c => c.AddMonitoredStudioAsync("studio-1", MonitorScope.AllScenes, Defaults, TestCt)),
        (nameof(IWhisparrClient.SetStudioMonitoredAsync),
            c => c.SetStudioMonitoredAsync(4, monitored: true, TestCt)),
        (nameof(IWhisparrClient.SetStudioScopeAsync),
            c => c.SetStudioScopeAsync(4, MonitorScope.AllScenes, TestCt)),
        (nameof(IWhisparrClient.ReadPerformerAsync), c => c.ReadPerformerAsync("performer-1", TestCt)),
        (nameof(IWhisparrClient.AddMonitoredPerformerAsync),
            c => c.AddMonitoredPerformerAsync("performer-1", Defaults, TestCt)),
        (nameof(IWhisparrClient.SetPerformerMonitoredAsync),
            c => c.SetPerformerMonitoredAsync(11, monitored: true, TestCt)),
        (nameof(IWhisparrClient.AddSceneAsync), c => c.AddSceneAsync("scene-1", Defaults, TestCt)),
        (nameof(IWhisparrClient.RefreshCatalogueAsync),
            c => c.RefreshCatalogueAsync(WhisparrEntityKind.Studio, 4, TestCt)),
        (nameof(IWhisparrClient.MoveEntityFolderAsync),
            c => c.MoveEntityFolderAsync(9, "/config/library", "/config/library/tushy", TestCt)),
        (nameof(IWhisparrClient.ReadInstanceFolderAsync),
            c => c.ReadInstanceFolderAsync("/config/library/", TestCt)),
        (nameof(IWhisparrClient.ReadFileAsync),
            c => c.ReadFileAsync(new OwnedFilePlacement("/config/library/a.mp4", 9), TestCt)),
        (nameof(IWhisparrClient.ReadHardlinkSettingAsync), c => c.ReadHardlinkSettingAsync(TestCt)),
        (nameof(IWhisparrClient.ReadNamingSettingsAsync), c => c.ReadNamingSettingsAsync(TestCt)),
        (nameof(IWhisparrClient.ListImportableFilesAsync),
            c => c.ListImportableFilesAsync("/config/library", TestCt)),
        (nameof(IWhisparrClient.AttachOwnedFilesAsync),
            c => c.AttachOwnedFilesAsync(
                new JsonArray(new JsonObject { ["path"] = "/config/library/a.mp4" }), TestCt)),
        (nameof(IWhisparrClient.ReadEntityPresenceAsync),
            c => c.ReadEntityPresenceAsync(WhisparrEntityKind.Performer, "performer-1", TestCt)),
        (nameof(IWhisparrClient.ReadSceneByRemoteIdAsync),
            c => c.ReadSceneByRemoteIdAsync("scene-1", TestCt)),
        (nameof(IWhisparrClient.ReduceHeldScenesAsync),
            c => c.ReduceHeldScenesAsync(["scene-1"], TestCt)),
        (nameof(IWhisparrClient.ReduceExclusionsAsync),
            c => c.ReduceExclusionsAsync(["scene-1"], TestCt)),
        (nameof(IWhisparrClient.FindSceneExclusionAsync),
            c => c.FindSceneExclusionAsync("scene-1", TestCt)),
        (nameof(IWhisparrClient.AddSceneExclusionAsync),
            c => c.AddSceneExclusionAsync("scene-1", TestCt)),
        (nameof(IWhisparrClient.RemoveSceneExclusionAsync),
            c => c.RemoveSceneExclusionAsync(12, TestCt)),
        (nameof(IWhisparrClient.ReadHeldEntitiesAsync),
            c => c.ReadHeldEntitiesAsync(WhisparrEntityKind.Studio, ["studio-1"], TestCt)),
        (nameof(IWhisparrClient.ReadHeldSceneCardsAsync),
            c => c.ReadHeldSceneCardsAsync(["scene-1"], TestCt)),
        (nameof(IWhisparrClient.ReadEntityCatalogueAsync),
            c => c.ReadEntityCatalogueAsync(WhisparrEntityKind.Studio, "studio-1", TestCt)),
        (nameof(IWhisparrClient.TrackStudioCatalogueAsync),
            c => c.TrackStudioCatalogueAsync("studio-1", Defaults, TestCt)),
        (nameof(IWhisparrClient.TrackPerformerCatalogueAsync),
            c => c.TrackPerformerCatalogueAsync("performer-1", Defaults, TestCt)),
        (nameof(IWhisparrClient.SetSceneMonitoredAsync),
            c => c.SetSceneMonitoredAsync(41, monitored: true, TestCt)),
        (nameof(IWhisparrClient.SearchMonitoredAsync),
            c => c.SearchMonitoredAsync(WhisparrEntityKind.Studio, [4], TestCt)),
        (nameof(IWhisparrClient.SearchSceneAsync), c => c.SearchSceneAsync(41, TestCt)),
    ];

    // A list route answers a list and every other route an object. Neither carries rows, so each
    // member composes its request and reads back an empty answer.
    private static string AnswerFor(string path)
        => path.EndsWith("/movie", StringComparison.Ordinal)
            || path.EndsWith("/exclusions", StringComparison.Ordinal)
            || path.EndsWith("/studio", StringComparison.Ordinal)
            || path.EndsWith("/performer", StringComparison.Ordinal)
            || path.EndsWith("/manualimport", StringComparison.Ordinal)
            || path.EndsWith("/list", StringComparison.Ordinal)
                ? "[]"
                : "{}";

    // A route naming one entity carries its identifier as a further segment, so the transcribed
    // route is a whole-segment prefix of what was sent. The longest match wins: several transcribed
    // routes are whole-segment prefixes of others, and a first match would fold them together. An
    // unmatched path maps to itself, so the equality names it.
    private static string TranscribedRouteFor(string path)
    {
        var sent = path.TrimStart('/');
        return SentRoutes
            .Where(route => string.Equals(sent, route, StringComparison.Ordinal)
                || sent.StartsWith(route + "/", StringComparison.Ordinal))
            .OrderByDescending(route => route.Length)
            .FirstOrDefault() ?? sent;
    }

    private static IEnumerable<string> RoutesDeclaredByTheSeam()
        => OutboundSeamTypes.DeclaredLiterals()
            .Where(value => value.StartsWith("api/", StringComparison.Ordinal));
}
