using System.Text.Json.Nodes;
using WhisparrSync.Contracts;
using WhisparrSync.Tests.TestSupport;
using WhisparrSync.Whisparr;

namespace WhisparrSync.Tests.Invariants;

// These tests state which requests the seam sends. The set below is transcribed by hand rather than
// gathered from the code it checks, and the routes and commands are observed by driving every member
// of the seam over a recording handler.
public sealed class SeamRouteAndCommandTests
{
    // Every route a member of the seam sends on, transcribed from one drive of every member. The
    // generated client declares an operation for every route Whisparr serves, so a gathered set
    // would name many this product never calls.
    private static readonly string[] SentRoutes =
    [
        "api/v5/command",
        "api/v5/config/host",
        "api/v5/config/mediamanagement",
        "api/v5/config/metadatasource",
        "api/v5/config/naming",
        "api/v5/exclusions",
        "api/v5/filesystem",
        "api/v5/health",
        "api/v5/history",
        "api/v5/manualimport",
        "api/v5/movie",
        "api/v5/movie/list",
        "api/v5/moviefile",
        "api/v5/notification",
        "api/v5/notification/schema",
        "api/v5/notification/test",
        "api/v5/performer",
        "api/v5/performer/editor",
        "api/v5/qualityprofile",
        "api/v5/queue",
        "api/v5/queue/status",
        "api/v5/rootfolder",
        "api/v5/studio",
        "api/v5/studio/editor",
        "api/v5/studio/list",
        "api/v5/system/status",
    ];

    // The drive table and the verb-class table name every member once, so a member added to the seam
    // and left out of either fails here before a drive or a class lookup can miss it.
    [Fact]
    [Trait(SafetyInvariant.Trait, SafetyInvariant.OnlyAnExplicitSearchGrabs)]
    public void TheDriveAndTheVerbClassesReachEveryMemberOfTheSeam()
    {
        var members = typeof(IWhisparrClient).GetMethods().Select(method => method.Name).Order().ToList();

        Assert.Equal(members, Drives.Select(drive => drive.Member).Order().ToList());
        Assert.Equal(members, OutboundSeam.VerbClassByMember.Keys.Order().ToList());
    }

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
            [nameof(IWhisparrClient.SearchMonitoredAsync), nameof(IWhisparrClient.SearchScenesAsync)],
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
        (nameof(IWhisparrClient.IsCatalogueReadPendingAsync),
            c => c.IsCatalogueReadPendingAsync(WhisparrEntityKind.Studio, 4, TestCt)),
        (nameof(IWhisparrClient.CreateNotificationAsync),
            c => c.CreateNotificationAsync(new JsonObject(), TestCt)),
        (nameof(IWhisparrClient.UpdateNotificationAsync),
            c => c.UpdateNotificationAsync(3, new JsonObject(), TestCt)),
        (nameof(IWhisparrClient.TestNotificationAsync),
            c => c.TestNotificationAsync(new JsonObject(), TestCt)),
        (nameof(IWhisparrClient.ReadStudioAsync), c => c.ReadStudioAsync("studio-1", TestCt)),
        (nameof(IWhisparrClient.AddMonitoredStudioAsync),
            c => c.AddMonitoredStudioAsync("studio-1", MonitorScope.AllScenes, Defaults, TestCt)),
        (nameof(IWhisparrClient.SetStudioMonitoredAsync),
            c => c.SetStudioMonitoredAsync(4, monitored: true, TestCt)),
        (nameof(IWhisparrClient.MonitorStudioAtAsync),
            c => c.MonitorStudioAtAsync(4, MonitorScope.AllScenes, TestCt)),
        (nameof(IWhisparrClient.SetStudioScopeAsync),
            c => c.SetStudioScopeAsync(4, MonitorScope.AllScenes, TestCt)),
        (nameof(IWhisparrClient.ReadPerformerAsync), c => c.ReadPerformerAsync("performer-1", TestCt)),
        (nameof(IWhisparrClient.AddMonitoredPerformerAsync),
            c => c.AddMonitoredPerformerAsync("performer-1", Defaults, TestCt)),
        (nameof(IWhisparrClient.SetPerformerMonitoredAsync),
            c => c.SetPerformerMonitoredAsync(11, monitored: true, TestCt)),
        (nameof(IWhisparrClient.AddSceneAsync), c => c.AddSceneAsync("scene-1", monitored: false, Defaults, TestCt)),
        (nameof(IWhisparrClient.RefreshCatalogueAsync),
            c => c.RefreshCatalogueAsync(WhisparrEntityKind.Studio, 4, TestCt)),
        (nameof(IWhisparrClient.MoveEntityFolderAsync),
            c => c.MoveEntityFolderAsync(9, "/config/library", "/config/library/tushy", TestCt)),
        (nameof(IWhisparrClient.ReadInstanceFolderAsync),
            c => c.ReadInstanceFolderAsync("/config/library/", TestCt)),
        (nameof(IWhisparrClient.ReadFileAsync),
            c => c.ReadFileAsync(new OwnedFilePlacement("/config/library/a.mp4", 9), TestCt)),
        (nameof(IWhisparrClient.ReadRecordedFilesAsync), c => c.ReadRecordedFilesAsync(9, TestCt)),
        (nameof(IWhisparrClient.ReadMediaManagementAsync), c => c.ReadMediaManagementAsync(TestCt)),
        (nameof(IWhisparrClient.ReadNamingSettingsAsync), c => c.ReadNamingSettingsAsync(TestCt)),
        (nameof(IWhisparrClient.SetRenamingAsync),
            c => c.SetRenamingAsync(new RenamingFlags(Movies: true, Scenes: true), enabled: false, TestCt)),
        (nameof(IWhisparrClient.SetMediaManagementAsync),
            c => c.SetMediaManagementAsync("copyUsingHardlinks", enabled: true, TestCt)),
        (nameof(IWhisparrClient.ReadHostSettingsAsync), c => c.ReadHostSettingsAsync(TestCt)),
        (nameof(IWhisparrClient.AttachOwnedFilesAsync),
            c => c.AttachOwnedFilesAsync(
                new JsonArray(new JsonObject { ["path"] = "/config/library/a.mp4" }), TestCt)),
        (nameof(IWhisparrClient.ReadSceneByRemoteIdAsync),
            c => c.ReadSceneByRemoteIdAsync("scene-1", TestCt)),
        (nameof(IWhisparrClient.ReduceExclusionsAsync),
            c => c.ReduceExclusionsAsync(["scene-1"], TestCt)),
        (nameof(IWhisparrClient.FindSceneExclusionAsync),
            c => c.FindSceneExclusionAsync("scene-1", TestCt)),
        (nameof(IWhisparrClient.AddSceneExclusionAsync),
            c => c.AddSceneExclusionAsync("scene-1", "A scene", TestCt)),
        (nameof(IWhisparrClient.TakeOverSceneExclusionAsync),
            c => c.TakeOverSceneExclusionAsync(12, "scene-1", "A scene", TestCt)),
        (nameof(IWhisparrClient.RemoveSceneExclusionAsync),
            c => c.RemoveSceneExclusionAsync(12, TestCt)),
        (nameof(IWhisparrClient.ReadHeldEntitiesAsync),
            c => c.ReadHeldEntitiesAsync(WhisparrEntityKind.Studio, ["studio-1"], TestCt)),
        (nameof(IWhisparrClient.ReadHeldSceneCardsAsync),
            c => c.ReadHeldSceneCardsAsync(["scene-1"], TestCt)),
        (nameof(IWhisparrClient.ReadDownloadsAsync), c => c.ReadDownloadsAsync([31], TestCt)),
        (nameof(IWhisparrClient.ReadHealthAsync), c => c.ReadHealthAsync(TestCt)),
        (nameof(IWhisparrClient.ReadQueueStatusAsync), c => c.ReadQueueStatusAsync(TestCt)),
        (nameof(IWhisparrClient.ReadEntityCatalogueAsync),
            c => c.ReadEntityCatalogueAsync(WhisparrEntityKind.Studio, "studio-1", TestCt)),
        (nameof(IWhisparrClient.TrackStudioCatalogueAsync),
            c => c.TrackStudioCatalogueAsync("studio-1", Defaults, TestCt)),
        (nameof(IWhisparrClient.TrackPerformerCatalogueAsync),
            c => c.TrackPerformerCatalogueAsync("performer-1", Defaults, TestCt)),
        (nameof(IWhisparrClient.TrackHeldStudioAsync), c => c.TrackHeldStudioAsync(4, TestCt)),
        (nameof(IWhisparrClient.TrackHeldPerformerAsync), c => c.TrackHeldPerformerAsync(11, TestCt)),
        (nameof(IWhisparrClient.ListPerformersAsync), c => c.ListPerformersAsync([11, 12], TestCt)),
        (nameof(IWhisparrClient.RefreshPerformersAsync), c => c.RefreshPerformersAsync([11, 12], TestCt)),
        (nameof(IWhisparrClient.SetSceneMonitoredAsync),
            c => c.SetSceneMonitoredAsync(41, monitored: true, TestCt)),
        (nameof(IWhisparrClient.SearchMonitoredAsync),
            c => c.SearchMonitoredAsync(WhisparrEntityKind.Studio, [4], TestCt)),
        (nameof(IWhisparrClient.SearchScenesAsync), c => c.SearchScenesAsync([41], TestCt)),
    ];

    // A list route answers a list, the paged queue a page, and every other route an object. None
    // carries rows, so each member composes its request and reads back an empty answer.
    private static string AnswerFor(string path)
    {
        if (path.EndsWith("/queue", StringComparison.Ordinal))
        {
            return """{"records":[]}""";
        }

        return path.EndsWith("/movie", StringComparison.Ordinal)
            || path.EndsWith("/exclusions", StringComparison.Ordinal)
            || path.EndsWith("/studio", StringComparison.Ordinal)
            || path.EndsWith("/performer", StringComparison.Ordinal)
            || path.EndsWith("/manualimport", StringComparison.Ordinal)
            || path.EndsWith("/list", StringComparison.Ordinal)
                ? "[]"
                : "{}";
    }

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
}
