using WhisparrSync.Contracts;
using WhisparrSync.Tests.TestSupport;
using WhisparrSync.Whisparr;

namespace WhisparrSync.Tests.Scene;

// Both halves read the instance's exclusion list before they act. What the instance answers to an
// exclusion it already holds was never measured against a real build, so the excluding half asks
// the list first instead of sending and reading the answer.
public sealed class SceneExclusionRouteTests
{
    private const string SceneId = "3c0a6b21-9f7d-4c58-a3e2-71b0d4f5e8a9";

    // The exclusion row's own identifier, which is what the removing route names.
    private const int ExclusionOnTheInstance = 57;

    private const int SceneOnTheInstance = 41;

    private const string Exclude = "exclude";

    private const string RemoveExclusion = "remove-exclusion";

    // The per-scene route answers a list whether or not the instance holds the scene, so a case
    // that needs the scene read to establish something answers with one.
    private const string SceneTheInstanceHolds =
        """
        [{"id":41,"monitored":true,"hasFile":false}]
        """;

    // Whisparr turns down the first add of a scene older than the studio's date and excludes it, so a
    // reader who removed the exclusion and pressed Add again would meet the same refusal every time.
    [Fact]
    public async Task ASceneOlderThanItsStudiosDateIsAddedByOnePress()
    {
        await using var host = await MonitorHost.CreateAsync();
        host.Client
            .Answering(nameof(IWhisparrClient.ReadSceneByRemoteIdAsync), RecordingWhisparrClient.Json(200, "[]"))
            .Answering(nameof(IWhisparrClient.AddSceneAsync), RecordingWhisparrClient.Json(201, "{}"));
        host.Client.DateGated.Add(SceneId);
        var coveId = await host.SeedSceneUnderIdentifiedStudioAsync(MonitorHost.StoredEndpoint, SceneId);

        var result = await host.SceneActionAsync(coveId, "add");

        Assert.Equal(SceneRefusalKind.None, result.Refusal);
        Assert.Equal(
            2, host.Client.Verbs.Count(verb => verb == nameof(IWhisparrClient.AddSceneAsync)));
    }

    [Fact]
    public async Task ExcludingASceneTheListAlreadyNamesAnswersAlreadyExcludedAndSendsNothing()
    {
        await using var host = await MonitorHost.CreateAsync();
        var coveId = await host.SeedSceneUnderIdentifiedStudioAsync(MonitorHost.StoredEndpoint, SceneId);
        host.Client.Excluded[SceneId] = ExclusionOnTheInstance;
        host.Client.HeldSceneCards[SceneId] = Held(monitored: false);

        var result = await host.SceneActionAsync(coveId, Exclude);

        Assert.Equal(SceneRefusalKind.SceneIsAlreadyExcluded, result.Refusal);
        Assert.False(result.SearchIsWithWhisparr);
        Assert.Equal([SceneId], host.Client.ExclusionLookups);
        Assert.Empty(host.Client.Acting);
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task ExcludingASceneWhisparrDoesNotMonitorSendsOnlyTheSceneIdentifierAndItsCoveTitle(
        bool whisparrHasIt)
    {
        await using var host = await MonitorHost.CreateAsync();
        if (whisparrHasIt)
        {
            host.Client.HeldSceneCards[SceneId] = Held(monitored: false);
        }

        host.Client.Answering(nameof(RecordingWhisparrClient.AddSceneExclusionAsync), RecordingWhisparrClient.Json(200, "{}"));
        var coveId = await host.SeedSceneUnderIdentifiedStudioAsync(
            MonitorHost.StoredEndpoint, SceneId, "Poolside Afternoon");

        var result = await host.SceneActionAsync(coveId, Exclude);

        Assert.Equal(SceneRefusalKind.None, result.Refusal);
        var sent = Assert.Single(host.Client.Acting);
        Assert.Equal(nameof(IWhisparrClient.AddSceneExclusionAsync), sent.Verb);
        Assert.Equal(SceneId, sent.ForeignId);
        Assert.Equal("Poolside Afternoon", sent.Title);
    }

    // Whisparr downloads a monitored scene even while it is on the exclusion list, and the tab offers
    // no way to unmonitor an excluded one. So the unmonitor goes first.
    [Fact]
    public async Task ExcludingAMonitoredSceneUnmonitorsItBeforeItIsExcluded()
    {
        await using var host = await MonitorHost.CreateAsync();
        host.Client
            .Answering(nameof(IWhisparrClient.SetSceneMonitoredAsync), RecordingWhisparrClient.Json(200, "{}"))
            .Answering(nameof(IWhisparrClient.AddSceneExclusionAsync), RecordingWhisparrClient.Json(201, "{}"));
        host.Client.HeldSceneCards[SceneId] = Held(monitored: true);
        var coveId = await host.SeedSceneUnderIdentifiedStudioAsync(MonitorHost.StoredEndpoint, SceneId);

        var result = await host.SceneActionAsync(coveId, Exclude);

        Assert.Equal(SceneRefusalKind.None, result.Refusal);
        Assert.Equal(
            [nameof(IWhisparrClient.SetSceneMonitoredAsync), nameof(IWhisparrClient.AddSceneExclusionAsync)],
            host.Client.Acting.Select(sent => sent.Verb));
        Assert.Equal(
            (SceneOnTheInstance, false),
            (host.Client.Acting[0].EntityId, host.Client.Acting[0].Monitored));
    }

    [Fact]
    public async Task ExcludingAnExcludedSceneThatIsStillMonitoredUnmonitorsItAndCountsAsDone()
    {
        await using var host = await MonitorHost.CreateAsync();
        host.Client.Answering(
            nameof(IWhisparrClient.SetSceneMonitoredAsync), RecordingWhisparrClient.Json(200, "{}"));
        host.Client.Excluded[SceneId] = ExclusionOnTheInstance;
        host.Client.HeldSceneCards[SceneId] = Held(monitored: true);
        var coveId = await host.SeedSceneUnderIdentifiedStudioAsync(MonitorHost.StoredEndpoint, SceneId);

        var result = await host.SceneActionAsync(coveId, Exclude);

        Assert.Equal(SceneRefusalKind.None, result.Refusal);
        var sent = Assert.Single(host.Client.Acting);
        Assert.Equal(nameof(IWhisparrClient.SetSceneMonitoredAsync), sent.Verb);
        Assert.Equal((SceneOnTheInstance, false), (sent.EntityId, sent.Monitored));
    }

    [Fact]
    public async Task AMonitoredSceneWhisparrWillNotUnmonitorIsNotExcluded()
    {
        await using var host = await MonitorHost.CreateAsync();
        host.Client.Answering(
            nameof(IWhisparrClient.SetSceneMonitoredAsync), RecordingWhisparrClient.Json(500, "{}"));
        host.Client.HeldSceneCards[SceneId] = Held(monitored: true);
        var coveId = await host.SeedSceneUnderIdentifiedStudioAsync(MonitorHost.StoredEndpoint, SceneId);

        var result = await host.SceneActionAsync(coveId, Exclude);

        Assert.Equal(SceneRefusalKind.InstanceRefused, result.Refusal);
        Assert.Equal(
            [nameof(IWhisparrClient.SetSceneMonitoredAsync)], host.Client.Acting.Select(sent => sent.Verb));
    }

    [Fact]
    public async Task AnExclusionThatFailsAfterTheUnmonitorIsAFailureAndASecondPressFinishesIt()
    {
        await using var host = await MonitorHost.CreateAsync();
        host.Client
            .Answering(nameof(IWhisparrClient.SetSceneMonitoredAsync), RecordingWhisparrClient.Json(200, "{}"))
            .Answering(
                nameof(IWhisparrClient.AddSceneExclusionAsync),
                RecordingWhisparrClient.Json(500, "{}"),
                RecordingWhisparrClient.Json(201, "{}"));
        host.Client.HeldSceneCards[SceneId] = Held(monitored: true);
        var coveId = await host.SeedSceneUnderIdentifiedStudioAsync(MonitorHost.StoredEndpoint, SceneId);

        var first = await host.SceneActionAsync(coveId, Exclude);
        host.Client.HeldSceneCards.Remove(SceneId);
        host.Client.HeldSceneCards.Add(SceneId, Held(monitored: false));
        var second = await host.SceneActionAsync(coveId, Exclude);

        Assert.Equal(SceneRefusalKind.InstanceRefused, first.Refusal);
        Assert.Equal(SceneRefusalKind.None, second.Refusal);
        Assert.Equal(
            [
                nameof(IWhisparrClient.SetSceneMonitoredAsync),
                nameof(IWhisparrClient.AddSceneExclusionAsync),
                nameof(IWhisparrClient.AddSceneExclusionAsync),
            ],
            host.Client.Acting.Select(sent => sent.Verb));
    }

    // Excluding the scene and reporting success would leave a monitored one downloading.
    [Fact]
    public async Task AnExcludeThatCannotReadWhetherTheSceneIsMonitoredSendsNothing()
    {
        await using var host = await MonitorHost.CreateAsync();
        host.Client.Unreachable.Add(nameof(IWhisparrClient.ReadHeldSceneCardsAsync));
        var coveId = await host.SeedSceneUnderIdentifiedStudioAsync(MonitorHost.StoredEndpoint, SceneId);

        var result = await host.SceneActionAsync(coveId, Exclude);

        Assert.Equal(SceneRefusalKind.DidNotReachWhisparr, result.Refusal);
        Assert.Empty(host.Client.Acting);
    }

    [Fact]
    public async Task RemovingAnExclusionTheListNamesSendsTheExclusionsOwnIdentifier()
    {
        await using var host = await MonitorHost.CreateAsync();
        host.Client.Answering(nameof(RecordingWhisparrClient.RemoveSceneExclusionAsync), RecordingWhisparrClient.Json(200, "{}"));
        var coveId = await host.SeedSceneUnderIdentifiedStudioAsync(MonitorHost.StoredEndpoint, SceneId);
        host.Client.Excluded[SceneId] = ExclusionOnTheInstance;

        var result = await host.SceneActionAsync(coveId, RemoveExclusion);

        Assert.Equal(SceneRefusalKind.None, result.Refusal);
        var sent = Assert.Single(host.Client.Acting);
        Assert.Equal(nameof(IWhisparrClient.RemoveSceneExclusionAsync), sent.Verb);
        Assert.Equal(ExclusionOnTheInstance, sent.EntityId);
        Assert.Null(sent.ForeignId);
        Assert.False(result.SearchIsWithWhisparr);
    }

    [Fact]
    public async Task RemovingAnExclusionTheListDoesNotNameAnswersNotExcludedAndSendsNothing()
    {
        await using var host = await MonitorHost.CreateAsync();
        var coveId = await host.SeedSceneUnderIdentifiedStudioAsync(MonitorHost.StoredEndpoint, SceneId);

        var result = await host.SceneActionAsync(coveId, RemoveExclusion);

        Assert.Equal(SceneRefusalKind.SceneIsNotExcluded, result.Refusal);
        Assert.Equal([SceneId], host.Client.ExclusionLookups);
        Assert.Empty(host.Client.Acting);
    }

    // A list read that produced no whole answer is not a list naming no exclusion. Reporting it as
    // such would state an absence the instance never stated.
    [Theory]
    [InlineData(Exclude)]
    [InlineData(RemoveExclusion)]
    public async Task AListReadThatDidNotCompleteRefusesEitherHalfAndSendsNothing(string verb)
    {
        await using var host = await MonitorHost.CreateAsync();
        var coveId = await host.SeedSceneUnderIdentifiedStudioAsync(MonitorHost.StoredEndpoint, SceneId);
        host.Client.ExclusionLookupDoesNotArrive = true;

        var result = await host.SceneActionAsync(coveId, verb);

        Assert.Equal(SceneRefusalKind.DidNotReachWhisparr, result.Refusal);
        Assert.Empty(host.Client.Acting);
    }

    // The scene's own row carries no exclusion member, so the list is the only thing that
    // establishes it. Both directions are asserted, because a read answering a constant would
    // agree with one.
    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public async Task TheReadReportsWhetherTheInstancesListNamesTheScene(bool onTheList)
    {
        await using var host = await MonitorHost.CreateAsync();
        host.Client.Answering(
            nameof(RecordingWhisparrClient.ReadSceneByRemoteIdAsync),
            RecordingWhisparrClient.Json(200, SceneTheInstanceHolds));
        var coveId = await host.SeedSceneUnderIdentifiedStudioAsync(MonitorHost.StoredEndpoint, SceneId);
        if (onTheList)
        {
            host.Client.Excluded[SceneId] = ExclusionOnTheInstance;
        }

        var view = await host.SceneDetailAsync(coveId);

        Assert.Equal(SceneRefusalKind.None, view.Refusal);
        Assert.Equal(onTheList, view.State == WhisparrEntityState.Excluded);
        Assert.Equal([SceneId], host.Client.ExclusionLookups);
    }

    // Reporting the scene as not excluded would let an excluded scene read as monitored, because
    // the state vocabulary tests exclusion first.
    [Fact]
    public async Task AListReadThatDidNotCompleteRefusesTheRead()
    {
        await using var host = await MonitorHost.CreateAsync();
        host.Client.Answering(
            nameof(RecordingWhisparrClient.ReadSceneByRemoteIdAsync),
            RecordingWhisparrClient.Json(200, SceneTheInstanceHolds));
        var coveId = await host.SeedSceneUnderIdentifiedStudioAsync(MonitorHost.StoredEndpoint, SceneId);
        host.Client.ExclusionLookupDoesNotArrive = true;

        var view = await host.SceneDetailAsync(coveId);

        Assert.Equal(SceneRefusalKind.DidNotReachWhisparr, view.Refusal);
        Assert.Equal(WhisparrEntityState.StatusUnknown, view.State);
    }

    private static WhisparrHeldCard Held(bool monitored)
        => new(monitored, HasFile: false, InstanceId: SceneOnTheInstance);
}
