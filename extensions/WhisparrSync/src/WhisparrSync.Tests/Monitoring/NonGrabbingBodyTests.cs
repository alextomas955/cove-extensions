using System.Text.Json;
using System.Text.Json.Nodes;
using Cove.Core.Interfaces;
using WhisparrSync.Contracts;
using WhisparrSync.Tests.Invariants;
using WhisparrSync.Tests.TestSupport;
using WhisparrSync.Whisparr;

namespace WhisparrSync.Tests.Monitoring;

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

    // Subtracted from the mounted set below, and a caller asserts the subtraction has exactly one
    // member, so a second grabbing route cannot be absorbed here unnoticed.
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
            ComposedBody.Of(WhisparrBodyProjector.AddScene(SceneForeignId, Defaults)),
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
        ComposedBody.Of(WhisparrBodyProjector.SceneExclusion(SceneForeignId)),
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

    // Subtracted from the mounted per-scene set, which a caller asserts has exactly one member.
    public static readonly string[] GrabbingSceneVerbs = ["search"];
}

// The behavioural half of the never-search guarantee, over every add body the seam composes; the
// member-level half is in the invariant group. The guarantee is not that no
// grabbing verb is reachable. It is that exactly one named gesture reaches exactly one, and every
// other mounted verb reaches none.
public sealed class NonGrabbingBodyTests
{
    private static CancellationToken TestCt => TestContext.Current.CancellationToken;

    // A body carrying a spelling its resource does not declare is composed for another schema. The
    // instance discards it, so this product would be reading a suppression it never applied.
    [Fact]
    public void NoAddCarriesASuppressionSpellingItsResourceDoesNotDeclare()
    {
        var composed = ComposedAdds.All();

        Assert.NotEmpty(composed);
        Assert.All(
            composed,
            added => Assert.All(
                ComposedAdds.EverySuppressionSpelling.Except(added.SuppressionPaths),
                undeclared => Assert.DoesNotContain(
                    undeclared.Split('.')[^1],
                    added.Body.ToJsonString(),
                    StringComparison.Ordinal)));
    }

    // Presence is asserted apart from the value. Omission happened to be safe on the builds this
    // was measured against, which is a property of those builds rather than of the contract.
    [Fact]
    public void EveryEnumeratedAddCarriesItsResourcesSuppressionSpellingsPresentAndFalse()
        => Assert.All(
            ComposedAdds.All(),
            added =>
            {
                Assert.NotEmpty(added.SuppressionPaths);
                Assert.All(
                    added.SuppressionPaths,
                    path => Assert.NotNull(ComposedAdds.At(added.Body, path)));
                Assert.All(
                    added.SuppressionPaths,
                    path => Assert.False(ComposedAdds.At(added.Body, path)!.GetValue<bool>()));
            });

    // Searched as serialised text rather than at a known member, so a name nested at any depth is
    // caught. A composed command body is not the only way a name could arrive.
    [Fact]
    public void NoNonGrabbingBodyNamesAGrabbingCommand()
    {
        var bodies = ComposedAdds.EveryNonGrabbingBody();

        Assert.NotEmpty(bodies);
        Assert.NotEmpty(ComposedAdds.GrabbingCommandNames);
        Assert.All(
            bodies,
            body => Assert.All(
                ComposedAdds.GrabbingCommandNames,
                name => Assert.DoesNotContain(name, body.ToJsonString(), StringComparison.Ordinal)));
    }

    // Absence and false are both admissible: the flag flips and the refreshes carry no such member
    // at all, and what is refused is one present and true. The adds are asserted present-and-false
    // separately. Every spelling is read over every body, because a body cloned from what an
    // instance answered carries whatever that instance holds.
    [Fact]
    public void NoNonGrabbingBodyCarriesASuppressionSpellingSetTrue()
    {
        var bodies = ComposedAdds.EveryNonGrabbingBody();
        var paths = ComposedAdds.EverySuppressionSpelling;

        Assert.NotEmpty(bodies);
        Assert.NotEmpty(paths);
        Assert.All(
            bodies,
            body => Assert.All(
                paths,
                path => Assert.NotEqual<bool?>(
                    true, ComposedAdds.At(body, path)?.GetValue<bool>())));
    }

    // The adds are named here rather than gathered, beside the acting set the invariant group pins,
    // so an add member left without a body case fails.
    [Fact]
    public void EveryAddMemberOfTheSeamHasABodyCase()
        => Assert.Equal(
            [
                nameof(IWhisparrClient.AddMonitoredPerformerAsync),
                nameof(IWhisparrClient.AddMonitoredStudioAsync),
                nameof(IWhisparrClient.AddSceneAsync),
                nameof(IWhisparrClient.TrackPerformerCatalogueAsync),
                nameof(IWhisparrClient.TrackStudioCatalogueAsync),
            ],
            ComposedAdds.All().Select(added => added.Member).Distinct().Order());

    // The resource carries the user's own flags, so a clone that left them alone would re-assert
    // them on a request this product originated. What the resource carried is asserted first, so a
    // fixture losing either spelling fails here rather than making the rest vacuous. Overwritten
    // rather than removed: removal would rest on the instance defaulting an absent member to
    // false, which was never measured.
    [Fact]
    public void AScopeChangeOverwritesBothSuppressionSpellingsOnWhatTheInstanceHeld()
    {
        // What a resource cloned back out can be carrying.
        string[] paths = [ComposedAdds.TopLevelSuppression, ComposedAdds.SceneSuppression];
        var scopeChanges = ComposedAdds.EveryScopeChange();

        // The resource holds both spellings true, so overwriting is what is being asserted.
        Assert.All(
            paths,
            path => Assert.True(ComposedAdds.At(ComposedAdds.Held(), path)!.GetValue<bool>()));

        Assert.NotEmpty(scopeChanges);
        Assert.All(
            scopeChanges,
            body =>
            {
                Assert.All(paths, path => Assert.NotNull(ComposedAdds.At(body, path)));
                Assert.All(
                    paths, path => Assert.False(ComposedAdds.At(body, path)!.GetValue<bool>()));
            });
    }

    // The member set is asserted rather than a spelling's absence, so a field the instance holds
    // for that scene cannot ride out on this request whatever it is called. Read off the composed
    // body, so no search flag is absent by an omission default nobody measured.
    [Fact]
    public void TheSceneMonitorBodyCarriesTheFlagAndNoOtherMember()
    {
        foreach (var monitored in new[] { true, false })
        {
            var body = ComposedBody.Of(WhisparrBodyProjector.SceneMonitorPatch(monitored));

            Assert.Equal(["monitored"], body.Select(member => member.Key).ToList());
            Assert.Equal(monitored, body["monitored"]!.GetValue<bool>());
            Assert.All(
                ComposedAdds.EverySuppressionSpelling,
                path => Assert.Null(ComposedAdds.At(body, path)));
        }
    }

    // The instance validates the title as non-empty and binds it as movieTitle, so the spelling is
    // asserted as well as the presence: a body naming the identifier alone, or naming a plain
    // title, is refused and nothing is excluded. The instance's own exclusion form always carries
    // a type. The member set is asserted too, so the reason stays the instance's own to fill.
    [Fact]
    public void TheSceneExclusionBodyCarriesTheForeignIdAMovieTitleAndTheSceneType()
    {
        var body = ComposedBody.Of(WhisparrBodyProjector.SceneExclusion("9b6a0f8e-5f2c-4a1d-8b7e-2c3d4e5f6a7b"));

        Assert.Equal(
            ["foreignId", "movieTitle", "type"], body.Select(member => member.Key).Order().ToList());
        Assert.Equal(
            "9b6a0f8e-5f2c-4a1d-8b7e-2c3d4e5f6a7b", body["foreignId"]!.GetValue<string>());
        Assert.False(string.IsNullOrWhiteSpace(body["movieTitle"]!.GetValue<string>()));
        Assert.Contains(
            "9b6a0f8e-5f2c-4a1d-8b7e-2c3d4e5f6a7b", body["movieTitle"]!.GetValue<string>());
        Assert.Equal("scene", body["type"]!.GetValue<string>());
        Assert.All(
            ComposedAdds.EverySuppressionSpelling,
            path => Assert.Null(ComposedAdds.At(body, path)));
    }

    // Every index rather than the last: a grab issued before the add would be just as acquiring.
    // Paired with an assertion that the log holds an acting verb, so a gesture that reached the
    // instance not at all cannot satisfy this.
    [Fact]
    public async Task AWholeMonitorGestureOnEachKindHoldsNoGrabbingVerbAtAnyPosition()
    {
        await using var host = await MonitorHost.CreateAsync();
        var studioId = await host.SeedStudioAsync(
            MonitorHost.StoredEndpoint, MonitorHost.StudioRemoteIdValue);
        var performerId = await host.SeedPerformerAsync(
            MonitorHost.StoredEndpoint, MonitorHost.PerformerRemoteIdValue);

        Assert.Equal(
            MonitorRefusalKind.None, (await host.MonitorAsync("studio", studioId)).Refusal);
        Assert.Equal(
            MonitorRefusalKind.None, (await host.MonitorAsync("performer", performerId)).Refusal);

        Assert.Contains(
            host.Client.Verbs,
            verb => Invariants.OutboundSeam.VerbClassByMember[verb] == WhisparrVerbClass.Act);
        Assert.All(
            host.Client.Verbs,
            verb => Assert.NotEqual(
                WhisparrVerbClass.Grab, Invariants.OutboundSeam.VerbClassByMember[verb]));
    }

    // Every index rather than the last, for the reason the whole-gesture case above gives. Each
    // verb is driven on its own host and its log asserted non-empty, so a verb that reached the
    // instance not at all cannot satisfy this.
    [Fact]
    public async Task EveryMountedEntityVerbButTheSearchReachesNoGrabbingVerb()
    {
        var mounted = ComposedAdds.MountedEntityVerbs();
        var nonGrabbing = mounted
            .Except(ComposedAdds.GrabbingEntityVerbs, StringComparer.Ordinal)
            .ToList();

        Assert.NotEmpty(mounted);
        Assert.Equal(
            ComposedAdds.GrabbingEntityVerbs,
            mounted.Except(nonGrabbing, StringComparer.Ordinal));
        Assert.Single(mounted.Except(nonGrabbing, StringComparer.Ordinal));

        List<string> recorded = [];
        foreach (var verb in nonGrabbing)
        {
            await using var host = await MonitorHost.CreateAsync(
                libraryConfig: new CoveConfiguration { CovePaths = [new CovePath { Path = "/library" }] });
            host.Client.Answering(nameof(RecordingWhisparrClient.SetStudioScopeAsync), MonitorHost.Json(200, "{}"));
            host.Client.Answering(nameof(RecordingWhisparrClient.ListImportableFilesAsync), MonitorHost.Json(200, "{}"));
            host.Client.Answering(nameof(RecordingWhisparrClient.SetStudioMonitoredAsync), MonitorHost.Json(200, "{}"));
            host.Client
                .Answering(
                    nameof(IWhisparrClient.ReadStudioAsync),
                    MonitorHost.Json(200, """{"id":9,"monitored":false}"""))
                .Answering(
                    nameof(IWhisparrClient.ReadHardlinkSettingAsync),
                    MonitorHost.Json(200, """{"copyUsingHardlinks":true}"""))
                .AnsweringThatNamesAreLeftAlone();

            var studioId = await host.SeedStudioAsync(
                MonitorHost.StoredEndpoint, MonitorHost.StudioRemoteIdValue);
            await host.SeedStudioFileAsync(studioId, "/library/vixen/2026");
            await host.ShareTheLibraryMountAsync();

            var answered = await host.PostRawAsync(
                "studio", studioId, verb, """{"scope":"futureScenes"}""");
            Assert.True(answered.IsSuccessStatusCode, verb);

            // Driven to completion: a verb whose work is enqueued has issued nothing yet, and the
            // requests that would grab are the run's rather than the route's.
            if (host.Jobs.Enqueued.Count > 0)
            {
                await host.Jobs.RunLastAsync(new RecordingJobProgress(), TestCt);
            }

            Assert.NotEmpty(host.Client.Verbs);
            Assert.All(
                host.Client.Verbs,
                sent => Assert.NotEqual(
                    WhisparrVerbClass.Grab, Invariants.OutboundSeam.VerbClassByMember[sent]));
            recorded.AddRange(host.Client.Verbs);
        }

        Assert.Contains(
            recorded, sent => Invariants.OutboundSeam.VerbClassByMember[sent] == WhisparrVerbClass.Act);
    }

    // The same rule as the entity-verb case above, over the per-scene routes.
    [Fact]
    public async Task EveryMountedSceneVerbButTheSearchReachesNoGrabbingVerb()
    {
        const string sceneId = "3c0a6b21-9f7d-4c58-a3e2-71b0d4f5e8a9";

        var mounted = ComposedAdds.MountedSceneVerbs();
        var nonGrabbing = mounted
            .Except(ComposedAdds.GrabbingSceneVerbs, StringComparer.Ordinal)
            .ToList();

        Assert.NotEmpty(mounted);
        Assert.Equal(
            ComposedAdds.GrabbingSceneVerbs,
            mounted.Except(nonGrabbing, StringComparer.Ordinal));
        Assert.Single(mounted.Except(nonGrabbing, StringComparer.Ordinal));

        List<string> recorded = [];
        foreach (var verb in nonGrabbing)
        {
            await using var host = await MonitorHost.CreateAsync();
            host.Client.Answering(nameof(RecordingWhisparrClient.AddSceneAsync), MonitorHost.Json(200, "{}"));
            var studioId = await host.SeedStudioAsync(
                MonitorHost.StoredEndpoint, MonitorHost.StudioRemoteIdValue);

            var answered = await host.PostRawAsync(
                "studio", studioId, $"missing/{sceneId}/{verb}", "{}");
            Assert.True(answered.IsSuccessStatusCode, verb);

            Assert.NotEmpty(host.Client.Verbs);
            Assert.All(
                host.Client.Verbs,
                sent => Assert.NotEqual(
                    WhisparrVerbClass.Grab, Invariants.OutboundSeam.VerbClassByMember[sent]));
            recorded.AddRange(host.Client.Verbs);
        }

        Assert.Contains(
            recorded, sent => Invariants.OutboundSeam.VerbClassByMember[sent] == WhisparrVerbClass.Act);
    }
}
