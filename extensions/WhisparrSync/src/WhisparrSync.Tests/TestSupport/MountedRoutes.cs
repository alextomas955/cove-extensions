using System.Net.Http.Json;

namespace WhisparrSync.Tests.TestSupport;

internal enum RouteTier
{
    Read,
    Use,
    Configure,
    UseOrConfigure,
    ReadOrConfigure,
    ReadAndConfigure,
    RemoveDownloads,

    // The caller proves itself with a secret of this extension's, and holds no Cove permission.
    Secret,
}

/// <summary>One request a route answers, and what its route is for.</summary>
/// <remarks>
/// Searches is true where the user asked Whisparr to look for releases. ChecksEntity is true where
/// the caller must also be allowed to read the entity in Cove, because a job works on it as System.
/// </remarks>
internal sealed record RouteCase(
    RouteTier Tier, string Method, string Route, object? Body = null, bool Searches = false, bool ChecksEntity = false)
{
    public string Mounted => $"{Method} {Route}";

    /// <summary>The kinds of entity to ask it for. A route that names none is asked once.</summary>
    public IReadOnlyList<string> Kinds
        => Route.Contains("{kind}", StringComparison.Ordinal) ? ["studio", "performer"] : ["studio"];

    public HttpRequestMessage Request(WhisparrSyncHost host, string kind, string coveId = "1")
        => new(new HttpMethod(Method), host.Route(Route
            .Replace("{kind}", kind, StringComparison.Ordinal)
            .Replace("{coveId}", coveId, StringComparison.Ordinal)
            .Replace("{providerSceneId}", ExampleLibrary.OtherScene, StringComparison.Ordinal)
            .Replace("{sceneId}", "1", StringComparison.Ordinal)
            .Replace("{jobId}", "job-1", StringComparison.Ordinal)))
        {
            Content = Body is null ? null : JsonContent.Create(Body),
        };

    public override string ToString() => Body is null ? Mounted : $"{Mounted} {Body}";
}

/// <summary>Every route this extension mounts, written down by hand.</summary>
/// <remarks>
/// A route with several verbs in its body is here once for each, because they do different things to
/// Whisparr.
/// </remarks>
internal static class MountedRoutes
{
    private static readonly int[] One = [1];

    private static readonly string[] OtherScene = [ExampleLibrary.OtherScene];

    private static readonly object ReleaseOfNoList = new { searchId = "none", releaseId = 0 };

    private static readonly object FutureScenes = new { scope = "futureScenes" };

    public static IReadOnlyList<RouteCase> Cases { get; } =
    [
        new(RouteTier.Secret, "POST", "callback", new { eventType = "Test" }),

        new(RouteTier.Read, "GET", "access"),
        new(RouteTier.Read, "GET", "activity"),
        new(RouteTier.Read, "GET", "entity/{kind}/{coveId}/missing"),
        new(RouteTier.Read, "GET", "entity/{kind}/{coveId}/missing/count"),
        new(RouteTier.Read, "GET", "entity/{kind}/{coveId}/monitoring"),
        new(RouteTier.Read, "POST", "entity/{kind}/scene-count", new { entityIds = One }),
        new(RouteTier.Read, "GET", "scene/{coveId}"),
        new(RouteTier.Read, "GET", "setup"),
        new(RouteTier.Read, "GET", "whisparr-health"),
        new(RouteTier.Read, "POST", "library/{kind}/status", new { coveIds = One }),
        new(RouteTier.Read, "POST", "setup/read-again"),

        new(RouteTier.UseOrConfigure, "GET", "adding/quality-profiles"),
        new(RouteTier.ReadOrConfigure, "GET", "waiting/count"),
        new(RouteTier.Configure, "GET", "addressing/folder-mappings"),
        new(RouteTier.Configure, "PUT", "addressing/folder-mappings",
            new { coveRoot = "/library", instancePath = WhisparrDouble.RootFolder }),
        new(RouteTier.Configure, "POST", "callback/register",
            new { callbackAddress = "http://cove:9999/api/extensions/com.alextomas955.whisparrsync/callback" }),
        new(RouteTier.Configure, "GET", "callback/status"),
        new(RouteTier.Configure, "POST", "connection/test",
            new { address = WhisparrDouble.Address, apiKey = WhisparrDouble.ApiKey }),
        new(RouteTier.Configure, "GET", "import/banner"),
        new(RouteTier.Configure, "POST", "import/banner/dismiss", new { roots = Array.Empty<object>(), recordsContained = 0 }),
        new(RouteTier.Configure, "POST", "import/banner/retry",
            new { root = WhisparrDouble.RootFolder, path = WhisparrDouble.RootFolder + "/held/scene.mp4" }),
        new(RouteTier.Configure, "GET", "downloads/pause"),
        new(RouteTier.Configure, "POST", "downloads/pause"),
        new(RouteTier.Configure, "POST", "downloads/resume"),
        new(RouteTier.ReadAndConfigure, "GET", "downloads/stuck"),
        new(RouteTier.ReadAndConfigure, "GET", "downloads/stuck/after-reject"),
        new(RouteTier.Configure, "GET", "settings"),
        new(RouteTier.Configure, "PUT", "settings", new { newVideoBehavior = "link" }),
        new(RouteTier.Configure, "PUT", "settings", new
        {
            qualityProfile = new { id = 4, name = "HD-1080p" },
            qualityProfileAddress = WhisparrDouble.Address,
        }),
        new(RouteTier.Configure, "POST", "setup/check"),
        new(RouteTier.Configure, "POST", "setup/renaming", new { action = "leaveOff" }),
        new(RouteTier.Configure, "POST", "setup/setting", new { setting = "hardLinks" }),
        new(RouteTier.Configure, "GET", "sync/preview"),
        new(RouteTier.Configure, "POST", "sync/preview"),
        new(RouteTier.Configure, "POST", "sync/run", new { alsoMonitor = true }),

        new(RouteTier.Use, "GET", "downloads/stuck/import/{sceneId}"),
        new(RouteTier.Use, "POST", "downloads/stuck/import", new { downloadId = "D1", sceneId = 1 }),
        new(RouteTier.Use, "POST", "downloads/stuck/reject", new { downloadId = "D1", heldId = 1 }),
        new(RouteTier.RemoveDownloads, "POST", "downloads/stuck/reject-and-delete", new { downloadId = "D1", heldId = 1 }),

        new(RouteTier.Use, "POST", "entities/bulk-monitor", Entities("monitor")),
        new(RouteTier.Use, "POST", "entities/bulk-monitor", Entities("unmonitor")),
        new(RouteTier.Use, "POST", "entities/bulk-monitor", Entities("syncScenes")),
        new(RouteTier.Use, "POST", "entities/bulk-monitor", Entities("searchAllMonitored"), Searches: true),

        new(RouteTier.Use, "POST", "entity/{kind}/{coveId}/sync-scenes"),
        new(RouteTier.Use, "POST", "entity/{kind}/{coveId}/monitor", FutureScenes),
        new(RouteTier.Use, "POST", "entity/{kind}/{coveId}/monitor", new { scope = "allScenes" }),
        new(RouteTier.Use, "POST", "entity/{kind}/{coveId}/unmonitor"),
        new(RouteTier.Use, "POST", "entity/{kind}/{coveId}/search-all-monitored", Searches: true),
        new(RouteTier.Use, "POST", "entity/{kind}/{coveId}/quality-profile", new { qualityProfileId = 4 }),
        new(RouteTier.Use, "POST", "entity/{kind}/{coveId}/search-name", new { searchName = "Northern Films" }),

        new(RouteTier.Use, "POST", "entity/{kind}/{coveId}/missing/track", new { mode = "trackOnly" }),
        new(RouteTier.Use, "POST", "entity/{kind}/{coveId}/missing/track", new { mode = "monitorNewReleases" }),
        new(RouteTier.Use, "POST", "entity/{kind}/{coveId}/missing/track", new { mode = "monitorAllScenes" }),
        new(RouteTier.Use, "POST", "entity/{kind}/{coveId}/missing/monitor-all", ChecksEntity: true),
        new(RouteTier.Use, "POST", "entity/{kind}/{coveId}/missing/unmonitor-all", ChecksEntity: true),
        new(RouteTier.Use, "POST", "entity/{kind}/{coveId}/missing/bulk-monitor", Missing("monitor"), ChecksEntity: true),
        new(RouteTier.Use, "POST", "entity/{kind}/{coveId}/missing/bulk-monitor", Missing("unmonitor"), ChecksEntity: true),
        new(RouteTier.Use, "POST", "entity/{kind}/{coveId}/missing/bulk-monitor", Missing("search"), Searches: true, ChecksEntity: true),
        new(RouteTier.Use, "POST", "entity/{kind}/{coveId}/missing/bulk-monitor", Missing("exclude"), ChecksEntity: true),
        new(RouteTier.Use, "POST", "entity/{kind}/{coveId}/missing/bulk-monitor", Missing("removeExclusion"), ChecksEntity: true),
        new(RouteTier.Use, "POST", "entity/{kind}/{coveId}/missing/{providerSceneId}/monitor", ChecksEntity: true),
        new(RouteTier.Use, "POST", "entity/{kind}/{coveId}/missing/{providerSceneId}/unmonitor", ChecksEntity: true),
        new(RouteTier.Use, "POST", "entity/{kind}/{coveId}/missing/{providerSceneId}/search", Searches: true, ChecksEntity: true),
        new(RouteTier.Use, "POST", "entity/{kind}/{coveId}/missing/{providerSceneId}/find-releases", Searches: true, ChecksEntity: true),
        new(RouteTier.Use, "GET", "entity/{kind}/{coveId}/missing/{providerSceneId}/releases", ChecksEntity: true),
        new(RouteTier.Use, "POST", "entity/{kind}/{coveId}/missing/{providerSceneId}/download-release", ReleaseOfNoList, ChecksEntity: true),
        new(RouteTier.Use, "POST", "entity/{kind}/{coveId}/missing/{providerSceneId}/exclude", ChecksEntity: true),
        new(RouteTier.Use, "POST", "entity/{kind}/{coveId}/missing/{providerSceneId}/remove-exclusion", ChecksEntity: true),

        new(RouteTier.Use, "POST", "scene/{coveId}/add"),
        new(RouteTier.Use, "POST", "scene/{coveId}/monitor"),
        new(RouteTier.Use, "POST", "scene/{coveId}/unmonitor"),
        new(RouteTier.Use, "POST", "scene/{coveId}/exclude"),
        new(RouteTier.Use, "POST", "scene/{coveId}/remove-exclusion"),
        new(RouteTier.Use, "POST", "scene/{coveId}/link-file"),
        new(RouteTier.Use, "POST", "scene/{coveId}/search", Searches: true),
        new(RouteTier.Use, "POST", "scene/{coveId}/find-releases", Searches: true),
        new(RouteTier.Use, "GET", "scene/{coveId}/releases"),
        new(RouteTier.Use, "POST", "scene/{coveId}/download-release", ReleaseOfNoList),
        new(RouteTier.Use, "POST", "scene/{coveId}/quality-profile", new { qualityProfileId = 4 }),

        new(RouteTier.RemoveDownloads, "POST", "entity/{kind}/{coveId}/missing/{providerSceneId}/remove-download", ChecksEntity: true),
        new(RouteTier.RemoveDownloads, "POST", "scene/{coveId}/remove-download"),

        new(RouteTier.Use, "POST", "scenes/batch", Scenes("sync")),
        new(RouteTier.Use, "POST", "scenes/batch", Scenes("monitor")),
        new(RouteTier.Use, "POST", "scenes/batch", Scenes("unmonitor")),
        new(RouteTier.Use, "POST", "scenes/batch", Scenes("exclude")),
        new(RouteTier.Use, "POST", "scenes/batch", Scenes("removeExclusion")),
        new(RouteTier.Use, "POST", "scenes/batch", Scenes("search"), Searches: true),
        new(RouteTier.Use, "POST", "scenes/batch", Scenes("searchBetterFiles"), Searches: true),
    ];

    private static object Entities(string verb)
        => new { entityType = "studios", verb, scope = "allScenes", entityIds = One };

    private static object Scenes(string verb) => new { entityType = "video", verb, coveIds = One };

    private static object Missing(string verb) => new { providerSceneIds = OtherScene, verb };
}
