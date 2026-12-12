using System.Text.Json;
using System.Text.Json.Nodes;
using WhisparrSync.Contracts;
using WhisparrSync.Whisparr;

namespace WhisparrSync.Tests.TestSupport;

// One add body the seam composes, named by the member that sends it. SuppressionPaths holds every
// acquisition-suppressing member the resource this add names declares, transcribed from that
// resource's own schema.
internal sealed record ComposedAdd(
    string Member,
    WhisparrEntityKind Kind,
    MonitorScope? Scope,
    JsonObject Body,
    IReadOnlyList<string> SuppressionPaths);

// Every add body this product can compose, one case per add member of the seam and scope. The name
// and path lists below are transcribed by hand, because a list read out of the code it checks would
// agree with that code whatever it said.
internal static class ComposedAdds
{
    // Every command name the instance runs as a release search.
    public static readonly string[] GrabbingCommandNames =
    [
        "StudiosSearch",
        "PerformersSearch",
        "MoviesSearch",
        "MissingMoviesSearch",
        "CutoffUnmetMoviesSearch",
    ];

    // Subtracted from the mounted set below. A caller asserts the subtraction equals this list, so a
    // grabbing route that is not mounted fails.
    public static readonly string[] GrabbingEntityVerbs = ["search-all-monitored"];

    // A scene the library holds that an instance's catalogue does not.
    private const string SceneForeignId = "3c0a6b21-9f7d-4c58-a3e2-71b0d4f5e8a9";

    // The one-entity path every entity verb hangs off, as the emitted document spells it.
    private const string EntityPathPrefix = "/entity/{kind}/{coveId}/";

    private static readonly AddDefaults Defaults = new(4, "/config/library");

    private static readonly DateTimeOffset Now = new(2026, 9, 2, 0, 0, 0, TimeSpan.Zero);

    // Both acquisition-suppressing spellings set true, as an instance answers for a studio added in
    // its own interface with search-on-add ticked. A scope change clones this body, so a fixture
    // without them could not fail an assertion about what such a body says.
    private const string HeldStudio = """
        {"id":4,"foreignId":"44e8ac11-9ed4-42e5-a9f4-bc2c138a5a6e","monitored":true,
         "afterDate":"2026-09-02","qualityProfileId":4,"rootFolderPath":"/config/library","tags":[7],
         "searchOnAdd":true,"addOptions":{"searchForMovie":true}}
        """;

    // Transcribed from the studio and performer resources the instance declares. Neither declares
    // an add-options member, so a body carrying one sends a member the instance discards.
    public const string TopLevelSuppression = "searchOnAdd";

    public const string SceneSuppression = "addOptions.searchForMovie";

    // The set that lets an add be asserted against the spellings it does not declare: a body
    // carrying one of those is composed for a schema other than the one it is being sent to.
    public static readonly string[] EverySuppressionSpelling = [TopLevelSuppression, SceneSuppression];

    public static IReadOnlyList<ComposedAdd> All() =>
    [
        new ComposedAdd(
            nameof(IWhisparrClient.AddMonitoredStudioAsync),
            WhisparrEntityKind.Studio,
            MonitorScope.FutureScenes,
            ComposedBody.Of(WhisparrBodyProjector.AddStudio(
                MonitorHost.StudioRemoteIdValue, MonitorScope.FutureScenes, Defaults, Now)),
            [TopLevelSuppression]),
        new ComposedAdd(
            nameof(IWhisparrClient.AddMonitoredStudioAsync),
            WhisparrEntityKind.Studio,
            MonitorScope.AllScenes,
            ComposedBody.Of(WhisparrBodyProjector.AddStudio(
                MonitorHost.StudioRemoteIdValue, MonitorScope.AllScenes, Defaults, Now)),
            [TopLevelSuppression]),

        // One case and no scope: this product sets no date gate on a performer.
        new ComposedAdd(
            nameof(IWhisparrClient.AddMonitoredPerformerAsync),
            WhisparrEntityKind.Performer,
            null,
            ComposedBody.Of(WhisparrBodyProjector.AddPerformer(
                MonitorHost.PerformerRemoteIdValue, Defaults)),
            [TopLevelSuppression]),

        // One catalogue item registered per scene, with the monitor type covering that scene
        // alone and the add method recording that a person asked for it.
        new ComposedAdd(
            nameof(IWhisparrClient.AddSceneAsync),
            WhisparrEntityKind.Studio,
            null,
            ComposedBody.Of(WhisparrBodyProjector.AddScene(SceneForeignId, monitored: false, Defaults)),
            [SceneSuppression]),

        // The add is the same shape for both kinds, and the route it goes to is what differs.
        new ComposedAdd(
            nameof(IWhisparrClient.TrackStudioCatalogueAsync),
            WhisparrEntityKind.Studio,
            null,
            ComposedBody.Of(WhisparrBodyProjector.TrackStudio(MonitorHost.StudioRemoteIdValue, Defaults)),
            [TopLevelSuppression]),
        new ComposedAdd(
            nameof(IWhisparrClient.TrackPerformerCatalogueAsync),
            WhisparrEntityKind.Performer,
            null,
            ComposedBody.Of(
                WhisparrBodyProjector.TrackPerformer(MonitorHost.PerformerRemoteIdValue, Defaults)),
            [TopLevelSuppression]),
    ];

    // The refreshes and the rescan reach the same command route a search would, so they are searched
    // for a grabbing command name alongside the adds.
    public static IReadOnlyList<JsonObject> EveryNonGrabbingBody() =>
    [
        .. All().Select(added => added.Body),
        ComposedBody.Of(WhisparrBodyProjector.SetStudioMonitored(4, monitored: true)),
        ComposedBody.Of(WhisparrBodyProjector.SetStudioMonitored(4, monitored: false)),
        ComposedBody.Of(WhisparrBodyProjector.SetPerformerMonitored(11, monitored: true)),
        ComposedBody.Of(WhisparrBodyProjector.SetPerformerMonitored(11, monitored: false)),
        ComposedBody.Of(WhisparrBodyProjector.SceneMonitorPatch(monitored: true)),
        ComposedBody.Of(WhisparrBodyProjector.SceneMonitorPatch(monitored: false)),
        ComposedBody.Of(WhisparrBodyProjector.SceneExclusion(SceneForeignId, "A scene")),
        .. EveryScopeChange(),
        AsSent(WhisparrBodyProjector.RefreshCatalogue(WhisparrEntityKind.Studio, 4)),
        AsSent(WhisparrBodyProjector.RefreshCatalogue(WhisparrEntityKind.Performer, 11)),
        AsSent(WhisparrBodyProjector.RescanScene(9)),
    ];

    // The command route carries the verb's name beside the payload's members.
    private static JsonObject AsSent((string Name, JsonObject Payload) command)
    {
        var body = (JsonObject)command.Payload.DeepClone();
        body["name"] = command.Name;
        return body;
    }

    // The one verb this product composes by cloning a whole instance response rather than field
    // for field, so its body carries members this product never wrote.
    public static IReadOnlyList<JsonObject> EveryScopeChange() =>
    [
        WhisparrBodyProjector.WithScope(Held(), MonitorScope.FutureScenes, Now),
        WhisparrBodyProjector.WithScope(Held(), MonitorScope.AllScenes, Now),
    ];

    // Absent and false read the same off a value, so a caller asserts on this being non-null
    // separately from asserting what it holds.
    public static JsonNode? At(JsonObject body, string path)
    {
        ArgumentNullException.ThrowIfNull(body);
        ArgumentNullException.ThrowIfNull(path);

        JsonNode? node = body;
        foreach (var segment in path.Split('.'))
        {
            node = (node as JsonObject)?[segment];
        }

        return node;
    }

    public static JsonObject Held()
        => (JsonObject)JsonNode.Parse(HeldStudio)!;

    // Read out of the emitted document, so a route mounted later is covered by the never-search
    // assertions without an edit. The document comes from the shipped registrations.
    public static IReadOnlyList<string> MountedEntityVerbs()
    {
        using var document = JsonDocument.Parse(File.ReadAllText(WireDocument.Path()));

        return
        [
            .. document.RootElement.GetProperty("paths").EnumerateObject()
                .Where(path => path.Value.TryGetProperty("post", out _))
                .Where(path => path.Name.Contains(EntityPathPrefix, StringComparison.Ordinal))
                .Select(path => path.Name[
                    (path.Name.IndexOf(EntityPathPrefix, StringComparison.Ordinal)
                        + EntityPathPrefix.Length)..])
                .Where(verb => !verb.Contains('/', StringComparison.Ordinal))
                .Order(StringComparer.Ordinal)
        ];
    }

    // The scene-segment placeholder every per-scene route names its scene in.
    private const string SceneSegment = "{providerSceneId}";

    // A second enumeration: these hang off a scene segment rather than off the entity, so they
    // never appear in the one-segment set above.
    public static IReadOnlyList<string> MountedSceneVerbs()
    {
        using var document = JsonDocument.Parse(File.ReadAllText(WireDocument.Path()));

        return
        [
            .. document.RootElement.GetProperty("paths").EnumerateObject()
                .Where(path => path.Value.TryGetProperty("post", out _))
                .Where(path => path.Name.Contains(SceneSegment, StringComparison.Ordinal))
                .Select(path => path.Name[
                    (path.Name.IndexOf(SceneSegment, StringComparison.Ordinal)
                        + SceneSegment.Length + 1)..])
                .Order(StringComparer.Ordinal)
        ];
    }

    // Subtracted from the mounted per-scene set, as the entity list above is.
    public static readonly string[] GrabbingSceneVerbs = ["search"];
}
