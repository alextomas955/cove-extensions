using System.Globalization;
using Cove.Core.Auth;
using Cove.Core.Entities;
using Cove.Core.Interfaces;
using Microsoft.Extensions.DependencyInjection;
using WhisparrSync.Contracts;
using WhisparrSync.Scene;
using WhisparrSync.Tests.TestSupport;
using WhisparrSync.Whisparr;

namespace WhisparrSync.Tests.Scene;

public sealed class SceneBatchJobTests
{
    private const string SceneId = "3c0a6b21-9f7d-4c58-a3e2-71b0d4f5e8a9";

    private const string HiddenSceneId = "7b1e4d90-2c3a-4f81-95d6-0a8b7c6e5f43";

    // Whisparr answers a scene it holds no entry for with an empty array.
    private const string NoSceneRow = "[]";

    private static CancellationToken TestCt => TestContext.Current.CancellationToken;

    // A selection can genuinely carry one video twice, and acting twice issues two requests for it.
    // The order is asserted as well as the set, because a run reporting in another order cannot be
    // matched against the selection a user made.
    [Fact]
    public async Task TheRunActsOncePerSceneKeepingFirstAppearance()
    {
        var acted = new List<int>();

        var run = await RunOverAsync(
            [9, 4, 9, 7, 4],
            (coveId, _) =>
            {
                acted.Add(coveId);
                return Task.FromResult(SceneRefusalKind.None);
            },
            TestCt);

        Assert.Equal([9, 4, 7], acted);
        Assert.Equal(3, run.Applied);
    }

    [Fact]
    public async Task ASelectionNamingNoSceneDoesNoWorkAndOpensNoScope()
    {
        var reached = 0;

        var run = await RunOverAsync(
            [],
            (_, _) =>
            {
                reached++;
                return Task.FromResult(SceneRefusalKind.None);
            },
            TestCt);

        Assert.Equal(0, reached);
        Assert.Equal(SceneBatchJob.Untaken, run);
        Assert.Equal("Nothing was selected.", SceneBatchJob.SummaryOf(run, SceneBatchVerb.Add));
    }

    // A background run carries no principal of its own, and Cove's per-principal query filters
    // answer an anonymous reader with zero rows and no error, which here would report every scene
    // as carrying no identity. The principal is read inside the run's own body, the only place the
    // elevation can be observed.
    [Fact]
    public async Task TheRunElevatesOneScopeForTheWholeRunToSystem()
    {
        var principals = new FakePrincipalAccessor();
        var services = new ServiceCollection()
            .AddSingleton<ICurrentPrincipalAccessor>(principals)
            .BuildServiceProvider();

        var seen = new List<PrincipalKind?>();
        var scopes = new List<IServiceProvider>();

        await SceneBatchJob.RunAsync(
            [1, 2, 3],
            services.GetRequiredService<IServiceScopeFactory>(),
            ReachingEvery,
            (IServiceProvider scoped, int _, CancellationToken _) =>
            {
                scopes.Add(scoped);
                seen.Add(scoped.GetRequiredService<ICurrentPrincipalAccessor>().Current?.Kind);
                return Task.FromResult<SceneBatchActed>(SceneRefusalKind.None);
            },
            new RecordingJobProgress(),
            TestCt);

        Assert.Equal([PrincipalKind.System, PrincipalKind.System, PrincipalKind.System], seen);
        Assert.Single(scopes.Distinct());

        // Restored after the run, so the elevation is the run's own span rather than the process's.
        Assert.Null(principals.Current);
    }

    // The host stops a job by cancelling its token, so classifying that as a failure would report a
    // shutdown as a fault.
    [Fact]
    public async Task ARunStoppedPartWayEndsAsCancelledAndKeepsWhatItApplied()
    {
        using var stopping = new CancellationTokenSource();
        var acted = new List<int>();

        var run = await RunOverAsync(
            [1, 2, 3, 4],
            (coveId, _) =>
            {
                acted.Add(coveId);
                if (coveId == 2)
                {
                    stopping.Cancel();
                }

                return Task.FromResult(SceneRefusalKind.None);
            },
            stopping.Token);

        // The stop is taken between two scenes, so the scene it was raised during finishes and the
        // two after it are never reached.
        Assert.Equal([1, 2], acted);
        Assert.Equal(SceneBatchRunOutcome.Cancelled, run.Outcome);
        Assert.Equal(2, run.Applied);
        Assert.Equal(0, run.Failed);
        Assert.Equal("2 scenes added, then cancelled.", SceneBatchJob.SummaryOf(run, SceneBatchVerb.Add));
    }

    // Skipped and failed are counted as the unit outcomes classify them, so the line and the host's
    // job view agree: a scene refused before the instance was asked is skipped, and one the
    // instance refused or never answered for is failed.
    [Fact]
    public async Task EachRefusalIsCountedUnderTheOutcomeItsUnitReports()
    {
        var answers = new Queue<SceneRefusalKind>(
        [
            SceneRefusalKind.None,
            SceneRefusalKind.WhisparrAlreadyHoldsThisScene,
            SceneRefusalKind.WhisparrHasNoEntryForScene,
            SceneRefusalKind.InstanceRefused,
            SceneRefusalKind.DidNotReachWhisparr,
            SceneRefusalKind.AnswerTooLargeToRead,
        ]);

        var run = await RunOverAsync(
            [1, 2, 3, 4, 5, 6], (_, _) => Task.FromResult(answers.Dequeue()), TestCt);

        Assert.Equal(1, run.Applied);
        Assert.Equal(1, run.AlreadyInThatState);
        Assert.Equal(1, run.Skipped);
        Assert.Equal(3, run.Failed);
    }

    [Theory]
    [InlineData(SceneBatchVerb.Add, "2 scenes added, 1 already in Whisparr, 3 skipped, 4 failed.")]
    [InlineData(SceneBatchVerb.Monitor, "2 scenes monitored, 1 already monitored, 3 skipped, 4 failed.")]
    [InlineData(SceneBatchVerb.Unmonitor, "2 scenes unmonitored, 1 already unmonitored, 3 skipped, 4 failed.")]
    [InlineData(SceneBatchVerb.Search, "Whisparr is searching for 2 scenes. 3 skipped, 4 failed.")]
    [InlineData(SceneBatchVerb.Exclude, "2 scenes excluded, 1 already excluded, 3 skipped, 4 failed.")]
    [InlineData(
        SceneBatchVerb.RemoveExclusion,
        "2 scenes removed from the exclusion list, 1 already not excluded, 3 skipped, 4 failed.")]
    public void TheLineNamesTheVerbItCarriedOut(SceneBatchVerb verb, string expected)
        => Assert.Equal(
            expected,
            SceneBatchJob.SummaryOf(new SceneBatchRun(SceneBatchRunOutcome.Completed, 2, 1, 3, 4), verb));

    [Theory]
    [InlineData(SceneBatchRunOutcome.Completed, 6, 0, 0, 0, "Whisparr is searching for 6 scenes.")]
    [InlineData(SceneBatchRunOutcome.Completed, 1, 0, 0, 0, "Whisparr is searching for 1 scene.")]
    [InlineData(
        SceneBatchRunOutcome.Completed, 2, 1, 0, 1,
        "Whisparr is searching for 2 scenes. 1 skipped, 1 not confirmed by Whisparr.")]
    [InlineData(
        SceneBatchRunOutcome.Completed, 0, 0, 0, 3,
        "Whisparr accepted the search, but Cove could not confirm it.")]
    [InlineData(
        SceneBatchRunOutcome.Completed, 0, 2, 1, 3,
        "Whisparr accepted the search, but Cove could not confirm it. 2 skipped, 1 failed.")]
    [InlineData(
        SceneBatchRunOutcome.Cancelled, 2, 0, 0, 0,
        "Whisparr is searching for 2 scenes. The job was cancelled.")]
    [InlineData(
        SceneBatchRunOutcome.StoppedAnswering, 2, 0, 3, 0,
        "Whisparr is searching for 2 scenes. 3 failed, then Whisparr stopped answering. Check that "
            + "Whisparr is running.")]
    public void ASearchSaysWhatIsSearchedForAndNeverThatItIsDone(
        object outcome, int applied, int skipped, int failed, int unconfirmed, string expected)
        => Assert.Equal(
            expected,
            SceneBatchJob.SummaryOf(
                new SceneBatchRun(
                    (SceneBatchRunOutcome)outcome, applied, 0, skipped, failed, unconfirmed),
                SceneBatchVerb.Search));

    // Whisparr took the command, so the run did not fail. Cove does not know that the search runs, so
    // the scene is not reported as done.
    [Fact]
    public async Task ASearchWhisparrTookAndCoveCouldNotConfirmIsNotCountedAsDone()
    {
        var progress = new RecordingJobProgress();
        await using var host = await MonitorHost.CreateAsync();
        host.Client
            .Answering(
                nameof(IWhisparrClient.SearchScenesAsync),
                RecordingWhisparrClient.Json(201, """{"id":77,"status":"queued"}"""))
            .Answering(nameof(IWhisparrClient.ReadCommandAsync), RecordingWhisparrClient.Json(404, ""));
        var coveId = await SeedSceneAsync(host, """[{"id":812,"monitored":true}]""");

        await EnqueueAsync(host, "search", coveId);
        await host.Jobs.RunLastAsync(progress, TestCt);

        Assert.Equal(
            "Whisparr accepted the search, but Cove could not confirm it.", ReportedIn(progress));
        Assert.Equal(JobUnitOutcome.Failed, Assert.Single(progress.Units).Outcome);
    }

    [Fact]
    public void ALaterZeroFigureIsLeftOut()
        => Assert.Equal(
            "Nothing was monitored. 1 scene failed.",
            SceneBatchJob.SummaryOf(
                new SceneBatchRun(SceneBatchRunOutcome.Completed, 0, 0, 0, 1), SceneBatchVerb.Monitor));

    [Fact]
    public async Task TheRunsOneLineReportsCountsAndNamesNoScene()
    {
        var progress = new RecordingJobProgress();
        await using var host = await MonitorHost.CreateAsync();
        host.Client.Answering(nameof(RecordingWhisparrClient.AddSceneAsync), RecordingWhisparrClient.Json(200, "{}"));
        var coveId = await SeedSceneAsync(host, NoSceneRow);

        await EnqueueAsync(host, "add", coveId);
        await host.Jobs.RunLastAsync(progress, TestCt);

        // The whole line rather than a substring of it. A count's own digits can spell an id, so a
        // substring check cannot establish that no id is in the line, while an equality can.
        Assert.Equal("1 scene added.", progress.Summaries[^1]);
        Assert.DoesNotContain(SceneId, ReportedIn(progress), StringComparison.Ordinal);
    }

    // A scene the instance holds no entry for has no identifier for the command to name. A scene it
    // holds and does not monitor is outside a selection's search, which the single-scene route
    // would still send.
    [Theory]
    [InlineData(NoSceneRow, nameof(SceneRefusalKind.WhisparrHasNoEntryForScene))]
    [InlineData("""[{"id":812,"monitored":false}]""", nameof(SceneRefusalKind.WhisparrIsNotMonitoringThisScene))]
    public async Task ASearchOverASceneOutsideItsScopeCountsItAsSkippedAndSendsNothing(
        string row, string refusal)
    {
        var progress = new RecordingJobProgress();
        await using var host = await MonitorHost.CreateAsync();
        var coveId = await SeedSceneAsync(host, row);

        await EnqueueAsync(host, "search", coveId);
        await host.Jobs.RunLastAsync(progress, TestCt);

        Assert.Equal("Nothing was searched. 1 scene skipped.", ReportedIn(progress));
        Assert.Empty(host.Client.Acting);
        Assert.Equal(
            [
                new ReportedUnit(
                    coveId.ToString(CultureInfo.InvariantCulture),
                    JobUnitOutcome.Skipped,
                    refusal,
                    Disposed: true),
            ],
            progress.Units);
    }

    // The instance would take all three on a scene it excludes, so the run is what keeps the
    // exclusion. Each row is one the verb would otherwise act on.
    [Theory]
    [InlineData("add", NoSceneRow)]
    [InlineData("monitor", """[{"id":812,"monitored":false}]""")]
    [InlineData("search", """[{"id":812,"monitored":true}]""")]
    public async Task AnExcludedSceneIsRefusedUnsent(string verb, string row)
    {
        var progress = new RecordingJobProgress();
        await using var host = await MonitorHost.CreateAsync();
        host.Client.Excluded[SceneId] = 1;
        var coveId = await SeedSceneAsync(host, row);

        await EnqueueAsync(host, verb, coveId);
        await host.Jobs.RunLastAsync(progress, TestCt);

        Assert.Empty(host.Client.Acting);
        Assert.Equal(
            [
                new ReportedUnit(
                    coveId.ToString(CultureInfo.InvariantCulture),
                    JobUnitOutcome.Skipped,
                    nameof(SceneRefusalKind.SceneIsExcluded),
                    Disposed: true),
            ],
            progress.Units);
    }

    [Theory]
    [InlineData("monitor", """[{"id":812,"monitored":true}]""", "Nothing was monitored. 1 scene already monitored.")]
    [InlineData("unmonitor", """[{"id":812,"monitored":false}]""", "Nothing was unmonitored. 1 scene already unmonitored.")]
    public async Task ASceneAlreadyInTheStateAskedForIsSentNothingAndCountedApart(
        string verb, string row, string summary)
    {
        var progress = new RecordingJobProgress();
        await using var host = await MonitorHost.CreateAsync();
        host.Client.Answering(
            nameof(IWhisparrClient.SetSceneMonitoredAsync), RecordingWhisparrClient.Json(200, "{}"));
        var coveId = await SeedSceneAsync(host, row);

        await EnqueueAsync(host, verb, coveId);
        await host.Jobs.RunLastAsync(progress, TestCt);

        Assert.Empty(host.Client.Acting);
        Assert.Equal(summary, progress.Summaries[^1]);
        Assert.Equal(JobUnitOutcome.Succeeded, Assert.Single(progress.Units).Outcome);
    }

    [Fact]
    public async Task ASelectionWhoseEverySceneWasRefusedIsRecordedAsFailed()
    {
        var progress = new RecordingJobProgress();
        await using var host = await MonitorHost.CreateAsync();
        host.Client.Answering(
            nameof(IWhisparrClient.SetSceneMonitoredAsync), RecordingWhisparrClient.Json(400, "{}"));
        var coveId = await SeedSceneAsync(host, """[{"id":812,"monitored":false}]""");

        await EnqueueAsync(host, "monitor", coveId);
        var failure = await Assert.ThrowsAsync<InvalidOperationException>(
            () => host.Jobs.RunLastAsync(progress, TestCt));

        Assert.Equal("Nothing was monitored. 1 scene failed.", failure.Message);
        Assert.Equal(failure.Message, ReportedIn(progress));
    }

    // A scene the list already names is already in the state asked for, so no second exclusion is
    // sent for it and it is counted apart from an applied one.
    [Fact]
    public async Task ExcludingSendsOnlyTheUnlistedSceneAndCountsAListedOneAsAlreadyDone()
    {
        var progress = new RecordingJobProgress();
        await using var host = await MonitorHost.CreateAsync();
        host.Client.Answering(
            nameof(RecordingWhisparrClient.AddSceneExclusionAsync), RecordingWhisparrClient.Json(200, "{}"));
        var excluded = await host.SeedSceneUnderIdentifiedStudioAsync(MonitorHost.StoredEndpoint, SceneId);
        var notExcluded = await host.SeedSceneUnderIdentifiedStudioAsync(
            MonitorHost.StoredEndpoint, HiddenSceneId);
        host.Client.Excluded[SceneId] = 57;

        await EnqueueAsync(host, "exclude", excluded, notExcluded);
        await host.Jobs.RunLastAsync(progress, TestCt);

        var sent = Assert.Single(host.Client.Acting);
        Assert.Equal(nameof(IWhisparrClient.AddSceneExclusionAsync), sent.Verb);
        Assert.Equal(HiddenSceneId, sent.ForeignId);
        Assert.Equal("1 scene excluded, 1 already excluded.", progress.Summaries[^1]);
        Assert.Equal(
            new ReportedUnit(
                excluded.ToString(CultureInfo.InvariantCulture),
                JobUnitOutcome.Succeeded,
                nameof(SceneRefusalKind.SceneIsAlreadyExcluded),
                Disposed: true),
            Assert.Single(
                progress.Units,
                unit => unit.UnitId == excluded.ToString(CultureInfo.InvariantCulture)));
    }

    [Fact]
    public async Task ExcludingReadsWhatWhisparrMonitorsOnceForTheSelectionAndUnmonitorsThoseScenes()
    {
        var progress = new RecordingJobProgress();
        await using var host = await MonitorHost.CreateAsync();
        host.Client
            .Answering(nameof(IWhisparrClient.SetSceneMonitoredAsync), RecordingWhisparrClient.Json(200, "{}"))
            .Answering(nameof(IWhisparrClient.AddSceneExclusionAsync), RecordingWhisparrClient.Json(201, "{}"));
        var excluded = await host.SeedSceneUnderIdentifiedStudioAsync(MonitorHost.StoredEndpoint, SceneId);
        var notExcluded = await host.SeedSceneUnderIdentifiedStudioAsync(
            MonitorHost.StoredEndpoint, HiddenSceneId);
        host.Client.Excluded[SceneId] = 57;
        host.Client.HeldSceneCards[SceneId] = new(Monitored: true, HasFile: false, InstanceId: 41);
        host.Client.HeldSceneCards[HiddenSceneId] = new(Monitored: true, HasFile: false, InstanceId: 42);

        await EnqueueAsync(host, "exclude", excluded, notExcluded);
        await host.Jobs.RunLastAsync(progress, TestCt);

        Assert.Equal(
            [
                (nameof(IWhisparrClient.SetSceneMonitoredAsync), (int?)41),
                (nameof(IWhisparrClient.SetSceneMonitoredAsync), 42),
                (nameof(IWhisparrClient.AddSceneExclusionAsync), null),
            ],
            host.Client.Acting.Select(sent => (sent.Verb, sent.EntityId)));
        Assert.Equal([SceneId, HiddenSceneId], Assert.Single(host.Client.SceneBatchReads));
        Assert.Equal("2 scenes excluded.", progress.Summaries[^1]);
    }

    // Whisparr excludes a scene itself for its release date, and Add my scenes adds such a scene. Once
    // a person excludes it, the same run leaves it out.
    [Fact]
    public async Task ExcludingASceneWhisparrExcludedForItsDateKeepsItOutOfAddMyScenes()
    {
        var progress = new RecordingJobProgress();
        await using var host = await MonitorHost.CreateAsync();
        host.Client
            .AnsweringCatalogueReads(false)
            .Answering(
                nameof(IWhisparrClient.ReadStudioAsync), RecordingWhisparrClient.Json(200, MonitorHost.AddedStudio))
            .Answering(
                nameof(IWhisparrClient.TakeOverSceneExclusionAsync), RecordingWhisparrClient.Json(202, "{}"))
            .Answering(nameof(IWhisparrClient.RefreshCatalogueAsync), RecordingWhisparrClient.Json(200, "{}"))
            .Answering(nameof(IWhisparrClient.AddSceneAsync), RecordingWhisparrClient.Json(201, "{}"));
        host.Client.Excluded[SceneId] = 57;
        host.Client.DateGated.Add(SceneId);
        var studioId = await host.SeedStudioAsync(
            MonitorHost.StoredEndpoint, MonitorHost.StudioRemoteIdValue);
        var coveId = await host.SeedStudioSceneAsync(studioId, MonitorHost.StoredEndpoint, SceneId);

        await EnqueueAsync(host, "exclude", coveId);
        await host.Jobs.RunLastAsync(progress, TestCt);

        var sent = Assert.Single(host.Client.Acting);
        Assert.Equal(nameof(IWhisparrClient.TakeOverSceneExclusionAsync), sent.Verb);
        Assert.Equal((57, SceneId), (sent.EntityId, sent.ForeignId));
        Assert.Equal("1 scene excluded.", progress.Summaries[^1]);

        await host.AddAllMissingViewAsync("studio", studioId);
        var adding = new RecordingJobProgress();
        await host.Jobs.RunLastAsync(adding, TestCt);

        Assert.DoesNotContain(nameof(IWhisparrClient.AddSceneAsync), host.Client.Verbs);
        Assert.StartsWith(
            "Nothing was added. 1 scene excluded in Whisparr. ", adding.Summaries[^1], StringComparison.Ordinal);
    }

    // The removing route names the exclusion row's own identifier, not the scene's. A scene the list
    // does not name is already in the state asked for, so it is counted apart from a refusal.
    [Fact]
    public async Task RemovingExclusionsTakesEachListedSceneOffByItsRowAndCountsAnUnlistedOneAsAlreadyDone()
    {
        var progress = new RecordingJobProgress();
        await using var host = await MonitorHost.CreateAsync();
        host.Client.Answering(
            nameof(RecordingWhisparrClient.RemoveSceneExclusionAsync), RecordingWhisparrClient.Json(200, "{}"));
        var excluded = await host.SeedSceneUnderIdentifiedStudioAsync(MonitorHost.StoredEndpoint, SceneId);
        var notExcluded = await host.SeedSceneUnderIdentifiedStudioAsync(
            MonitorHost.StoredEndpoint, HiddenSceneId);
        host.Client.Excluded[SceneId] = 57;

        await EnqueueAsync(host, "removeExclusion", excluded, notExcluded);
        await host.Jobs.RunLastAsync(progress, TestCt);

        var sent = Assert.Single(host.Client.Acting);
        Assert.Equal(nameof(IWhisparrClient.RemoveSceneExclusionAsync), sent.Verb);
        Assert.Equal(57, sent.EntityId);
        Assert.Equal(
            "1 scene removed from the exclusion list, 1 already not excluded.", progress.Summaries[^1]);
        Assert.Equal(
            new ReportedUnit(
                notExcluded.ToString(CultureInfo.InvariantCulture),
                JobUnitOutcome.Succeeded,
                nameof(SceneRefusalKind.SceneIsNotExcluded),
                Disposed: true),
            Assert.Single(
                progress.Units,
                unit => unit.UnitId == notExcluded.ToString(CultureInfo.InvariantCulture)));
    }

    // The run acts elevated, so the only thing that keeps an account off a scene it cannot see is
    // the caller copied at the request.
    [Fact]
    public async Task ASceneTheCallerCannotReadIsRefusedUnsentAndTheOtherIsStillAdded()
    {
        var progress = new RecordingJobProgress();
        await using var host = await MonitorHost.CreateAsync();
        host.Client
            .Answering(
                nameof(IWhisparrClient.ReadSceneByRemoteIdAsync), RecordingWhisparrClient.Json(200, NoSceneRow))
            .Answering(nameof(RecordingWhisparrClient.AddSceneAsync), RecordingWhisparrClient.Json(200, "{}"));
        var studioId = await host.SeedStudioAsync(
            MonitorHost.StoredEndpoint, MonitorHost.StudioRemoteIdValue);
        var reachable = await host.SeedStudioSceneAsync(
            studioId, MonitorHost.StoredEndpoint, SceneId);
        var hidden = await host.SeedStudioSceneAsync(
            studioId, MonitorHost.StoredEndpoint, HiddenSceneId);
        host.Authz.Denying(EntityKinds.Video, hidden);

        await EnqueueAsync(host, "add", reachable, hidden);
        await host.Jobs.RunLastAsync(progress, TestCt);

        Assert.Equal(
            new ReportedUnit(
                hidden.ToString(CultureInfo.InvariantCulture),
                JobUnitOutcome.Skipped,
                nameof(SceneRefusalKind.CallerMayNotReachThisScene),
                Disposed: true),
            Assert.Single(
                progress.Units,
                unit => unit.UnitId == hidden.ToString(CultureInfo.InvariantCulture)));
        var added = Assert.Single(
            host.Client.Acting, call => call.Verb == nameof(IWhisparrClient.AddSceneAsync));
        Assert.Equal(SceneId, added.ForeignId);
        Assert.False(added.Monitored);
        Assert.Equal("1 scene added, 1 skipped.", progress.Summaries[^1]);
    }

    // Read is the permission that decides whether Cove hides the scene from the account.
    [Fact]
    public async Task TheSelectedScenesAreAuthorizedUnderTheVideoReadPermission()
    {
        await using var host = await MonitorHost.CreateAsync();
        var coveId = await SeedSceneAsync(host, NoSceneRow);

        await EnqueueAsync(host, "search", coveId);
        await host.Jobs.RunLastAsync(new RecordingJobProgress(), TestCt);

        Assert.Equal([(Permissions.VideosRead, EntityKinds.Video, coveId)], host.Authz.Asked);
    }

    private static Task<IReadOnlyList<int>> ReachingEvery(
        IServiceProvider services, IReadOnlyList<int> coveIds, CancellationToken ct)
        => Task.FromResult(coveIds);

    [Fact]
    public async Task ASelectionWhoseWhisparrStopsAnsweringStopsActingAndFailsSayingWhy()
    {
        var progress = new RecordingJobProgress();
        await using var host = await MonitorHost.CreateAsync();
        host.Client.Unreachable.Add(nameof(IWhisparrClient.ReadSceneByRemoteIdAsync));
        var coveIds = new List<int>();
        for (var scene = 1; scene <= 5; scene++)
        {
            coveIds.Add(await host.SeedSceneUnderIdentifiedStudioAsync(
                MonitorHost.StoredEndpoint, $"{scene:x8}-0000-4000-8000-000000000000"));
        }

        await EnqueueAsync(host, "unmonitor", [.. coveIds]);
        var failure = await Assert.ThrowsAsync<WhisparrStoppedAnsweringException>(
            () => host.Jobs.RunLastAsync(progress, TestCt));

        Assert.Equal(
            "Whisparr stopped answering, so nothing more was sent to it. Start Whisparr, then run "
                + "this again.",
            failure.Message);
        Assert.Equal(
            3,
            host.Client.Verbs.Count(verb => verb == nameof(IWhisparrClient.ReadSceneByRemoteIdAsync)));
        Assert.Equal(
            "Nothing was unmonitored. 3 scenes failed, then Whisparr stopped answering. Check that Whisparr is running.",
            progress.Summaries[^1]);
    }

    private static string ReportedIn(RecordingJobProgress progress)
        => Assert.Single(progress.Summaries);

    private static Task<SceneBatchRun> RunOverAsync(
        int[] coveIds,
        Func<int, CancellationToken, Task<SceneRefusalKind>> act,
        CancellationToken ct)
        => SceneBatchJob.RunAsync(
            coveIds,
            new ServiceCollection().BuildServiceProvider()
                .GetRequiredService<IServiceScopeFactory>(),
            ReachingEvery,
            async (_, coveId, sceneCt) => await act(coveId, sceneCt),
            new RecordingJobProgress(),
            ct);

    private static async Task EnqueueAsync(MonitorHost host, string verb, params int[] coveIds)
    {
        var answered = await host.PostSceneBatchAsync(
            string.Create(
                CultureInfo.InvariantCulture,
                $$"""{"entityType":"video","verb":"{{verb}}","coveIds":[{{string.Join(',', coveIds)}}]}"""));
        answered.EnsureSuccessStatusCode();
    }

    private static async Task<int> SeedSceneAsync(MonitorHost host, string row)
    {
        host.Client.Answering(
            nameof(IWhisparrClient.ReadSceneByRemoteIdAsync),
            RecordingWhisparrClient.Json(200, row));
        return await host.SeedSceneUnderIdentifiedStudioAsync(MonitorHost.StoredEndpoint, SceneId);
    }
}
