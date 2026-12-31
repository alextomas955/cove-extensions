using System.Net;
using Cove.Core.Interfaces;
using Microsoft.Extensions.DependencyInjection;
using WhisparrSync.Contracts;
using WhisparrSync.Missing;
using WhisparrSync.Tests.TestSupport;
using WhisparrSync.Whisparr;

namespace WhisparrSync.Tests.Missing;

public sealed class MissingJobTests
{
    // Whisparr answers a change that changes nothing with success, so it would be counted as done.
    [Theory]
    [InlineData(MissingJobs.Ticked, "monitor", "2 scenes monitored, 1 already monitored.")]
    [InlineData(MissingJobs.Ticked, "unmonitor", "2 scenes unmonitored, 1 already unmonitored.")]
    [InlineData(MissingJobs.MonitorAll, "monitor", "2 scenes monitored, 1 already monitored.")]
    [InlineData(MissingJobs.MonitorAll, "unmonitor", "2 scenes unmonitored, 1 already unmonitored.")]
    public async Task EachSceneIsChangedOnceInItsOwnRowAndTheOnesAlreadyThereAreNotSent(
        string route, string verb, string line)
    {
        var monitor = verb == "monitor";
        await using var host = await MissingJobs.StartAsync();
        MissingJobs.Holds(host, "a", monitor);
        MissingJobs.Holds(host, "b", !monitor);
        MissingJobs.Holds(host, "c", !monitor);

        var progress = await MissingJobs.RunAsync(host, route, verb, "a", "b", "c", "b");

        Assert.Equal(
            [$"PATCH movie/{MissingJobs.NumberOf(host, "b")}", $"PATCH movie/{MissingJobs.NumberOf(host, "c")}"],
            host.Whisparr.Writes.Select(sent => sent.ToString()).Order(StringComparer.Ordinal));
        Assert.All(["a", "b", "c"], scene => Assert.Equal(monitor, MissingJobs.IsMonitored(host, scene)));
        AssertEnded(host, progress, JobStatus.Completed, line);
        Assert.Equal([monitor ? 4 : 3], progress.DeclaredUnitCounts);
        Assert.Equal(["a", "b", "c"], MissingJobs.SceneUnits(progress).Select(unit => unit.UnitId).Order(StringComparer.Ordinal));
        Assert.All(progress.Units, unit => Assert.True(unit.Disposed));
    }

    [Fact]
    public async Task ATickedSceneWhisparrDoesNotHaveIsAddedAndNotSearchedFor()
    {
        await using var host = await MissingJobs.StartAsync("a");
        host.Whisparr.Knows("new", ExampleLibrary.Studio);

        var progress = await MissingJobs.RunAsync(host, MissingJobs.Ticked, "monitor", "a", "new", "new");

        var added = Assert.Single(host.Whisparr.Writes, sent => sent.Method == HttpMethod.Post);
        Assert.Equal(("POST movie", "new"), (added.ToString(), added.Json!["foreignId"]!.GetValue<string>()));
        Assert.False(added.Json!["addOptions"]!["searchForMovie"]!.GetValue<bool>());
        Assert.True(MissingJobs.IsMonitored(host, "new"));
        AssertEnded(host, progress, JobStatus.Completed, "2 scenes monitored.");
    }

    [Theory]
    [InlineData(true, "1 scene unmonitored, 1 not in Whisparr.")]
    [InlineData(false, "Nothing was unmonitored. Whisparr does not have the scenes.")]
    public async Task ATickedSceneWhisparrDoesNotHaveIsNotAddedToUnmonitorIt(bool holdsTheOther, string line)
    {
        await using var host = await MissingJobs.StartAsync();
        host.Whisparr.Knows("new", ExampleLibrary.Studio);
        if (holdsTheOther)
        {
            MissingJobs.Holds(host, "a", monitored: true);
        }

        var progress = await MissingJobs.RunAsync(host, MissingJobs.Ticked, "unmonitor", "a", "new");

        Assert.DoesNotContain(host.Whisparr.Writes, sent => sent.Method != HttpMethod.Patch);
        AssertEnded(host, progress, JobStatus.Completed, line);
        Assert.Equal(JobUnitOutcome.Skipped, progress.Units.Single(unit => unit.UnitId == "new").Outcome);
    }

    // Whisparr would download a scene the user excluded there. Unmonitoring it asks for what the
    // user wants.
    [Theory]
    [InlineData(MissingJobs.Ticked, "monitor", "1 scene monitored, 2 excluded in Whisparr.")]
    [InlineData(MissingJobs.MonitorAll, "monitor", "1 scene monitored.")]
    [InlineData(MissingJobs.Ticked, "unmonitor", "Nothing was unmonitored. 2 scenes already unmonitored, 1 not in Whisparr.")]
    public async Task AnExcludedSceneIsNotMonitored(string route, string verb, string line)
    {
        await using var host = await MissingJobs.StartAsync("a", "kept-out");
        host.Whisparr.Knows("never-added", ExampleLibrary.Studio);
        host.Whisparr.Excludes("kept-out");
        host.Whisparr.Excludes("never-added");

        var progress = await MissingJobs.RunAsync(host, route, verb, "a", "kept-out", "never-added");

        Assert.False(MissingJobs.IsMonitored(host, "kept-out"));
        Assert.Equal(verb == "monitor" ? 1 : 0, host.Whisparr.Writes.Count);
        AssertEnded(host, progress, JobStatus.Completed, line);
    }

    // The route refuses this list. The run answers for itself, because what it takes is downloaded.
    [Fact]
    public async Task ARunOverTheExcludedScenesMonitorsNone()
    {
        await using var host = await MissingJobs.StartAsync("a", "kept-out");
        host.Whisparr.Excludes("kept-out");
        host.Whisparr.Forget();
        using var scope = host.CreateScope();
        var progress = new RecordingJobProgress();

        await scope.ServiceProvider.GetRequiredService<MissingBulkJob>().RunAsync(
            new MissingBulkBatch(WhisparrEntityKind.Studio, 1, MissingBulkVerb.Monitor, Filters: "status:excluded"),
            progress,
            TestContext.Current.CancellationToken);

        Assert.Empty(host.Whisparr.Writes);
        Assert.False(MissingJobs.IsMonitored(host, "kept-out"));
    }

    [Fact]
    public async Task ExcludingTheTickedScenesUnmonitorsEachFirstAndLeavesOutTheOnesExcludedAlready()
    {
        await using var host = await MissingJobs.StartAsync("quiet", "out");
        MissingJobs.Holds(host, "loud", monitored: true);
        host.Whisparr.Knows("new", ExampleLibrary.Studio);
        host.Whisparr.Excludes("out");

        var progress = await MissingJobs.RunAsync(
            host, MissingJobs.Ticked, "exclude", "loud", "quiet", "out", "new", "quiet");

        Assert.Equal(
            [$"PATCH movie/{MissingJobs.NumberOf(host, "loud")}", "POST exclusions", "POST exclusions", "POST exclusions"],
            host.Whisparr.Writes.Select(sent => sent.ToString()));
        Assert.False(MissingJobs.IsMonitored(host, "loud"));
        Assert.Equal(
            ["loud", "new", "out", "quiet"],
            host.Whisparr.Exclusions.Select(row => row["foreignId"]!.GetValue<string>()).Order(StringComparer.Ordinal));
        Assert.All(host.Whisparr.Exclusions, row => Assert.NotEmpty(row["movieTitle"]!.GetValue<string>()));
        AssertEnded(host, progress, JobStatus.Completed, "3 scenes excluded, 1 already excluded.");
        Assert.Empty((await host.MissingPageAsync()).Cards);
    }

    [Theory]
    [InlineData("out,out-2", "2 scenes removed from the exclusion list.")]
    [InlineData("out,a", "1 scene removed from the exclusion list, 1 already not excluded.")]
    public async Task RemovingTheExclusionOfTheTickedScenesListsThemAgain(string ticked, string line)
    {
        await using var host = await MissingJobs.StartAsync("a", "out", "out-2");
        host.Whisparr.Excludes("out");
        host.Whisparr.Excludes("out-2");

        var progress = await MissingJobs.RunAsync(host, MissingJobs.Ticked, "removeExclusion", ticked.Split(','));

        Assert.All(host.Whisparr.Writes, sent => Assert.Equal(HttpMethod.Delete, sent.Method));
        AssertEnded(host, progress, JobStatus.Completed, line);
        Assert.Subset(
            (await host.MissingPageAsync()).Cards.Select(card => card.ProviderSceneId).ToHashSet(StringComparer.Ordinal),
            ticked.Split(',').ToHashSet(StringComparer.Ordinal));
    }

    // A scene that was excluded in Whisparr itself can still be monitored there. The tab shows no line of
    // a job whose every unit succeeded.
    [Theory]
    [InlineData("loud,quiet", "2 scenes removed from the exclusion list. Whisparr still monitors 1 scene and can download it.")]
    [InlineData("loud,loud-2", "2 scenes removed from the exclusion list. Whisparr still monitors 2 scenes and can download them.")]
    public async Task RemovingTheExclusionOfAMonitoredSceneSaysThatWhisparrCanDownloadIt(string ticked, string line)
    {
        await using var host = await MissingJobs.StartAsync("quiet");
        MissingJobs.Holds(host, "loud", monitored: true);
        MissingJobs.Holds(host, "loud-2", monitored: true);
        foreach (var scene in ticked.Split(','))
        {
            host.Whisparr.Excludes(scene);
        }

        var progress = await MissingJobs.RunAsync(host, MissingJobs.Ticked, "removeExclusion", ticked.Split(','));

        Assert.Empty(host.Whisparr.Exclusions);
        AssertEnded(host, progress, JobStatus.Completed, line);
        Assert.All(progress.Units, unit => Assert.Equal(
            unit.UnitId == "quiet" ? JobUnitOutcome.Succeeded : JobUnitOutcome.Skipped, unit.Outcome));
    }

    // Which of them Whisparr monitors is not known, and an excluded scene that stays monitored is
    // downloaded.
    [Theory]
    [InlineData("exclude", "0 scenes excluded, 1 not confirmed by Whisparr.")]
    [InlineData("removeExclusion", "Nothing was removed from the exclusion list.")]
    public async Task NoExclusionIsChangedWhereWhisparrsScenesWereNotRead(string verb, string line)
    {
        await using var host = await MissingJobs.StartAsync("a");
        if (verb == "removeExclusion")
        {
            host.Whisparr.Excludes("a");
        }

        host.Whisparr.LosesTheConnectionOn(HttpMethod.Post, "movie/list");

        var progress = await MissingJobs.RunAsync(host, MissingJobs.Ticked, verb, "a");

        Assert.Empty(host.Whisparr.Writes);
        Assert.StartsWith(line, Assert.Single(progress.Summaries), StringComparison.Ordinal);
    }

    // Whisparr turns down an add of a scene it has, so a job that worked from the list the tab was drawn
    // from would leave the scene as it is.
    [Fact]
    public async Task ATickedSceneWhisparrGainedSinceTheTabWasDrawnIsChangedToo()
    {
        await using var host = await MissingJobs.StartAsync("a");
        await host.MissingPageAsync();
        MissingJobs.Holds(host, "gained");

        await MissingJobs.RunAsync(host, MissingJobs.Ticked, "monitor", "gained");

        Assert.True(MissingJobs.IsMonitored(host, "gained"));
        Assert.Equal(HttpMethod.Patch, Assert.Single(host.Whisparr.Writes).Method);
    }

    // The add is turned down and leaves the scene unmonitored, so it is not one that was monitored already.
    [Fact]
    public async Task ATickedSceneWhisparrGainsDuringTheJobIsCountedAsRefused()
    {
        await using var host = await MissingJobs.StartAsync("a");
        host.Whisparr.Knows("late", ExampleLibrary.Studio);
        host.Whisparr.Arriving = sent =>
        {
            if (sent.Is(HttpMethod.Post, "movie"))
            {
                MissingJobs.Holds(host, "late");
            }

            return Task.CompletedTask;
        };

        var progress = await MissingJobs.RunAsync(host, MissingJobs.Ticked, "monitor", "a", "late");

        Assert.False(MissingJobs.IsMonitored(host, "late"));
        AssertEnded(host, progress, JobStatus.Completed, "1 scene monitored, 1 refused by Whisparr.");
    }

    [Theory]
    [InlineData(MissingJobs.Ticked)]
    [InlineData(MissingJobs.MonitorAll)]
    public async Task ASceneMonitoredInWhisparrSinceTheTabWasDrawnIsNotSentAgain(string route)
    {
        await using var host = await MissingJobs.StartAsync("a", "b");
        await host.MissingPageAsync();
        host.Whisparr.Scenes[0]["monitored"] = true;

        var progress = await MissingJobs.RunAsync(host, route, "monitor", "a", "b");

        Assert.Single(host.Whisparr.Writes);
        AssertEnded(host, progress, JobStatus.Completed, "1 scene monitored, 1 already monitored.");
    }

    // The change can land without its answer, and only Whisparr knows.
    [Theory]
    [InlineData(MissingJobs.Ticked)]
    [InlineData(MissingJobs.MonitorAll)]
    public async Task AChangeWithNoAnswerIsNotSentAgainAndThePageShowsIt(string route)
    {
        await using var host = await MissingJobs.StartAsync("a");
        await host.MissingPageAsync();
        host.Whisparr.AnsweringAfter = sent => sent.Method == HttpMethod.Patch ? WhisparrDouble.Lost() : null;

        var progress = await MissingJobs.RunAsync(host, route, "monitor", "a");

        Assert.Single(host.Whisparr.Writes);
        AssertEnded(host, progress, JobStatus.Failed, "0 scenes monitored, 1 not confirmed by Whisparr.");
        Assert.Equal(WhisparrEntityState.Monitored, Assert.Single((await host.MissingPageAsync()).Cards).State);
    }

    [Theory]
    [InlineData(MissingJobs.Ticked, "monitor")]
    [InlineData(MissingJobs.MonitorAll, "unmonitor")]
    public async Task TheScenesOfAStudioFoundByItsNameAreChanged(string route, string verb)
    {
        await using var host = await MissingJobs.StartAsync();
        MissingJobs.Holds(host, "a", verb != "monitor");
        await using (var db = host.NewContext())
        {
            db.RemoveRange(db.Studios.SelectMany(studio => studio.RemoteIds));
            await db.SaveChangesAsync(TestContext.Current.CancellationToken);
        }

        host.Whisparr.ProvidersKnow(WhisparrEntityKind.Studio, "Studio 1", ExampleLibrary.Studio);

        await MissingJobs.RunAsync(host, route, verb, "a");

        Assert.Equal(verb == "monitor", MissingJobs.IsMonitored(host, "a"));
    }

    // The tab can be narrowed, and the user presses for what it shows. Each request to a provider is
    // counted against the user's key, so it is asked only about the scenes the run would change, and
    // not for its own count, which is for a page.
    [Theory]
    [InlineData("?q=pool", "a", "c")]
    [InlineData("?filters=status:unmonitored&q=pool", "a")]
    [InlineData("?filters=year:2024", "b", "c")]
    [InlineData("?q=%20%20&filters=%20", "a", "b", "c")]
    public async Task EveryListedSceneIsTheOnesTheTabShows(string narrowing, params string[] shown)
    {
        await using var host = await MissingJobs.StartAsync();
        foreach (var (scene, title, date, monitored) in new[]
        {
            ("a", "A Pool Party", "2023-01-01", false),
            ("b", "Something Else", "2024-01-01", false),
            ("c", "Poolside", "2024-01-01", true),
        })
        {
            host.Whisparr.Holds(host.Whisparr.Knows(scene, ExampleLibrary.Studio, title: title, date: date), monitored);
        }

        var page = await host.MissingPageAsync(query: narrowing);
        await host.PostAsync<JobEnqueued>("entity/studio/1/missing/monitor-all" + narrowing);
        host.Whisparr.Forget();
        var progress = await host.RunJobsAsync();

        Assert.Equal(shown, page.Cards.Select(card => card.ProviderSceneId).Order(StringComparer.Ordinal));
        Assert.Equal(shown, MissingJobs.SceneUnits(progress).Select(unit => unit.UnitId).Order(StringComparer.Ordinal));
        var asked = Assert.Single(host.Whisparr.Requests, sent => sent.Address.Host != "whisparr").Json!;
        Assert.Contains("fingerprints", asked["query"]!.GetValue<string>(), StringComparison.Ordinal);
        Assert.Equal(
            shown.Where(scene => scene != "c"),
            asked["variables"]!.AsObject().Select(scene => scene.Value!.GetValue<string>()).Order(StringComparer.Ordinal));
    }

    // A filter that the page knows and the run does not would monitor every scene of the performer.
    [Fact]
    public async Task OnlyTheListedScenesOfTheChosenStudioAreMonitored()
    {
        const string narrowing = "?filters=studio:north";
        await using var host = await ExampleLibrary.StartAsync(held: false);
        host.Whisparr.HoldsPerformer(ExampleLibrary.Performer);
        foreach (var (scene, studio) in new[] { ("a", "north"), ("b", "arbor"), ("c", "north"), ("d", null) })
        {
            host.Whisparr.Holds(host.Whisparr.Knows(scene, studio, [ExampleLibrary.Performer]), monitored: false);
        }

        var page = await host.MissingPageAsync("performer", narrowing);
        await host.PostAsync<JobEnqueued>("entity/performer/1/missing/monitor-all" + narrowing);
        await host.RunJobsAsync();

        Assert.Equal(["a", "c"], page.Cards.Select(card => card.ProviderSceneId).Order(StringComparer.Ordinal));
        Assert.Equal(
            ["a", "c"],
            new[] { "a", "b", "c", "d" }.Where(scene => MissingJobs.IsMonitored(host, scene)));
    }

    // A list that did not arrive is not one with nothing in it, and without the exclusions the job
    // would take scenes the user excluded.
    [Theory]
    [InlineData(MissingJobs.Ticked, "monitor", "works")]
    [InlineData(MissingJobs.Ticked, "monitor", "exclusions")]
    [InlineData(MissingJobs.Ticked, "unmonitor", "works")]
    [InlineData(MissingJobs.Ticked, "search", "works")]
    [InlineData(MissingJobs.Ticked, "search", "exclusions")]
    [InlineData(MissingJobs.MonitorAll, "monitor", "works")]
    [InlineData(MissingJobs.MonitorAll, "monitor", "exclusions")]
    [InlineData(MissingJobs.Ticked, "monitor", "metadatasource",
        "Whisparr refused the request. The reason is in Whisparr's System → Log Files.")]
    [InlineData(MissingJobs.Ticked, "search", "metadatasource",
        "Whisparr refused the request. The reason is in Whisparr's System → Log Files.")]
    [InlineData(MissingJobs.MonitorAll, "monitor", "metadatasource",
        "Whisparr refused the request. The reason is in Whisparr's System → Log Files.")]
    public async Task ARunThatCannotReadItsScenesWritesNothingAndFails(
        string route, string verb, string unread, string because = "Cove could not read the list of scenes. Try again.")
    {
        await using var host = await MissingJobs.StartAsync("a");
        host.Whisparr.MetadataSource["locked"] = false;
        await MissingJobs.QueueAsync(host, route, verb, "a", "b");
        host.Whisparr.AnswersAfterTheChecks(
            sent => sent.Route.EndsWith(unread, StringComparison.Ordinal) ? WhisparrDouble.Error() : null);

        var progress = await host.RunJobsAsync();

        Assert.Empty(host.Whisparr.Writes);
        AssertEnded(host, progress, JobStatus.Failed, $"Nothing was {verb}ed. {because}");
        Assert.Empty(progress.Units);
    }

    [Theory]
    [InlineData(MissingJobs.Ticked, "monitor", "Nothing was monitored.")]
    [InlineData(MissingJobs.Ticked, "search", "Nothing was searched.")]
    [InlineData(MissingJobs.MonitorAll, "monitor", "Nothing was monitored.")]
    public async Task AListTooLongToReadIsNamedAsTheReason(string route, string verb, string nothing)
    {
        await using var host = await MissingJobs.StartAsync("a");
        var rows = string.Join(',', Enumerable.Range(0, WhisparrInstance.MaxCatalogueScenes + 1)
            .Select(at => $$"""{"foreignId":"s{{at}}"}"""));
        host.Whisparr.Answering = sent
            => MissingJobs.IsWorks(sent) ? WhisparrDouble.Json(HttpStatusCode.OK, $"[{rows}]") : null;

        var progress = await MissingJobs.RunAsync(host, route, verb, "a");

        AssertEnded(host, progress, JobStatus.Failed, nothing + " Whisparr's answer is too large for Cove to read.");
    }

    // Whisparr can lose the last scene between the press and the job.
    [Fact]
    public async Task ARunOverAnEmptyListSaysThatThereWasNothingToSend()
    {
        await using var host = await MissingJobs.StartAsync();

        var progress = await MissingJobs.RunAsync(host, MissingJobs.MonitorAll, "monitor");

        Assert.Empty(host.Whisparr.Writes);
        AssertEnded(
            host, progress, JobStatus.Completed, "Nothing was monitored. Cove found no scene to send to Whisparr.");
    }

    [Theory]
    [InlineData(MissingJobs.Ticked, 0, JobStatus.Failed,
        "Nothing was monitored. Whisparr refused all 2 scenes. The reason is in Whisparr's System → Log Files.")]
    [InlineData(MissingJobs.MonitorAll, 0, JobStatus.Failed,
        "Nothing was monitored. Whisparr refused all 2 scenes. The reason is in Whisparr's System → Log Files.")]
    [InlineData(MissingJobs.Ticked, 1, JobStatus.Completed, "1 scene monitored, 1 refused by Whisparr.")]
    [InlineData(MissingJobs.MonitorAll, 1, JobStatus.Completed, "1 scene monitored, 1 refused by Whisparr.")]
    public async Task ARunFailsOnlyWhereWhisparrTookNoChange(string route, int taken, JobStatus status, string line)
    {
        await using var host = await MissingJobs.StartAsync("a", "b");
        host.Whisparr.Answering = sent
            => sent.Method == HttpMethod.Patch && host.Whisparr.Writes.Count > taken ? WhisparrDouble.Error() : null;

        var progress = await MissingJobs.RunAsync(host, route, "monitor", "a", "b");

        AssertEnded(host, progress, status, line);
        Assert.Equal(taken, MissingJobs.SceneUnits(progress).Count(unit => unit.Outcome == JobUnitOutcome.Succeeded));
        Assert.Equal(2 - taken, MissingJobs.SceneUnits(progress).Count(unit => unit.Outcome == JobUnitOutcome.Failed));
    }

    // Whisparr refused none of the scenes it could not be given, so its log has no reason.
    [Theory]
    [InlineData("new,other", false, JobStatus.Failed,
        "Nothing was monitored. Whisparr has no quality profile. Add one in Whisparr's Settings → Profiles.")]
    [InlineData("a,new", false, JobStatus.Completed,
        "1 scene monitored, 1 not added to Whisparr. Whisparr has no quality profile. Add one in Whisparr's Settings → Profiles.")]
    [InlineData("a,new", true, JobStatus.Failed,
        "Nothing was monitored. 1 scene refused by Whisparr, 1 not added to Whisparr. Whisparr has no quality profile. "
            + "Add one in Whisparr's Settings → Profiles.")]
    public async Task ASceneThatCannotBeAddedIsCountedApartWithTheReason(
        string ticked, bool refuses, JobStatus status, string line)
    {
        await using var host = await MissingJobs.StartAsync("a");
        host.Whisparr.QualityProfiles.Clear();
        host.Whisparr.Answering = sent
            => refuses && sent.Method == HttpMethod.Patch ? WhisparrDouble.Error() : null;

        var progress = await MissingJobs.RunAsync(host, MissingJobs.Ticked, "monitor", ticked.Split(','));

        Assert.DoesNotContain(host.Whisparr.Writes, sent => sent.Method == HttpMethod.Post);
        AssertEnded(host, progress, status, line);
    }

    // A page can find Whisparr down and hold that for a few seconds, while it is answering again.
    [Theory]
    [InlineData(MissingJobs.Ticked, "monitor")]
    [InlineData(MissingJobs.Ticked, "search")]
    [InlineData(MissingJobs.MonitorAll, "monitor")]
    public async Task ARunAsksAWhisparrThatAPageFoundDown(string route, string verb)
    {
        await using var host = await MissingJobs.StartAsync("a");
        await MissingJobs.QueueAsync(host, route, verb, "a");
        host.Whisparr.Unreachable = true;
        Assert.False((await host.PostAsync<SetupCheckView>("setup/check")).Ready);
        host.Whisparr.Unreachable = false;

        await host.RunJobsAsync();

        Assert.Single(host.Whisparr.Writes);
        Assert.Equal(JobStatus.Completed, host.Jobs.GetAllJobs().Single().Status);
    }

    // What Whisparr took before the stop stays, so the line counts it.
    [Theory]
    [InlineData(MissingJobs.Ticked)]
    [InlineData(MissingJobs.MonitorAll)]
    public async Task ARunCancelledPartWaySaysWhatItHadDone(string route)
    {
        await using var host = await MissingJobs.StartAsync("a", "b", "c");
        using var stopping = new CancellationTokenSource();
        await MissingJobs.QueueAsync(host, route, "monitor", "a", "b", "c");
        host.Whisparr.Arriving = _ => host.Whisparr.Writes.Count == 2 ? stopping.CancelAsync() : Task.CompletedTask;

        var progress = await host.RunJobsAsync(stopping);

        Assert.Equal(2, host.Whisparr.Writes.Count);
        AssertEnded(host, progress, JobStatus.Cancelled, "1 scene monitored, then cancelled.");
    }

    [Theory]
    [InlineData(MissingJobs.Ticked)]
    [InlineData(MissingJobs.MonitorAll)]
    public async Task ARunCancelledBeforeItsFirstSceneSaysThatNothingWasDone(string route)
    {
        await using var host = await MissingJobs.StartAsync("a");
        using var stopping = new CancellationTokenSource();
        await MissingJobs.QueueAsync(host, route, "monitor", "a");
        host.Whisparr.Arriving = sent => MissingJobs.IsWorks(sent) ? stopping.CancelAsync() : Task.CompletedTask;

        var progress = await host.RunJobsAsync(stopping);

        AssertEnded(host, progress, JobStatus.Cancelled, "Nothing was monitored. The job was cancelled.");
    }

    [Theory]
    [InlineData(MissingJobs.Ticked)]
    [InlineData(MissingJobs.MonitorAll)]
    public async Task ARunStopsAskingAWhisparrThatStoppedAnswering(string route)
    {
        await using var host = await MissingJobs.StartAsync("a", "b", "c", "d", "e");
        host.Whisparr.Answering = sent => sent.Method == HttpMethod.Patch ? WhisparrDouble.Lost() : null;

        var progress = await MissingJobs.RunAsync(host, route, "monitor", "a", "b", "c", "d", "e");

        Assert.Equal(3, host.Whisparr.Writes.Count);
        AssertEnded(
            host,
            progress,
            JobStatus.Failed,
            "0 scenes monitored, 3 not confirmed by Whisparr, then Whisparr stopped answering. Check that Whisparr is running.",
            "Whisparr stopped answering, so nothing more was sent to it. Start Whisparr, then run this again.");
    }

    [Theory]
    [InlineData("POST", "movie/list")]
    [InlineData("GET", "exclusions")]
    public async Task AnExcludeStopsWhereOneOfItsReadsIsLost(string method, string path)
    {
        await using var host = await MissingJobs.StartAsync("a", "b", "c", "d", "e");
        host.Whisparr.LosesTheConnectionOn(new HttpMethod(method), path);

        var progress = await MissingJobs.RunAsync(host, MissingJobs.Ticked, "exclude", "a", "b", "c", "d", "e");

        Assert.Empty(host.Whisparr.Writes);
        AssertEnded(
            host,
            progress,
            JobStatus.Failed,
            "0 scenes excluded, 3 not confirmed by Whisparr, then Whisparr stopped answering. Check that Whisparr is running.",
            "Whisparr stopped answering, so nothing more was sent to it. Start Whisparr, then run this again.");
    }

    // One command names every scene, by the number each has in Whisparr. It takes a number it does not
    // know, and then searches for nothing.
    [Theory]
    [InlineData("a,b,new,out", "Whisparr is searching for 2 scenes. 1 skipped because Whisparr does not have it. "
        + "1 skipped because it is excluded in Whisparr.")]
    [InlineData("a,new,new-2,out,out-2", "Whisparr is searching for 1 scene. 2 skipped because Whisparr does not have them. "
        + "2 skipped because they are excluded in Whisparr.")]
    public async Task ASearchSendsOneCommandForTheScenesWhisparrHasAndCountsTheOthers(string ticked, string line)
    {
        await using var host = await MissingJobs.StartAsync("a", "b", "out", "out-2");
        host.Whisparr.Excludes("out");
        host.Whisparr.Excludes("out-2");
        var held = ticked.Split(',').Where(scene => scene.Length == 1).ToList();

        var progress = await MissingJobs.RunAsync(host, MissingJobs.Ticked, "search", [.. ticked.Split(','), "a"]);

        var command = Assert.Single(host.Whisparr.Writes);
        Assert.Equal(("POST command", "MoviesSearch"), (command.ToString(), command.Json!["name"]!.GetValue<string>()));
        Assert.Equal(
            held.Select(scene => MissingJobs.NumberOf(host, scene)),
            command.Json["movieIds"]!.AsArray().Select(id => id!.GetValue<int>()));
        AssertEnded(host, progress, JobStatus.Completed, line);
        Assert.Equal(
            ticked.Split(',').Select(scene => held.Contains(scene) ? JobUnitOutcome.Succeeded : JobUnitOutcome.Skipped),
            progress.Units.Select(unit => unit.Outcome!.Value));
    }

    [Theory]
    [InlineData("out", "Nothing was searched. 1 skipped because it is excluded in Whisparr.")]
    [InlineData("new,new-2", "Nothing was searched. Whisparr does not have the scenes.")]
    public async Task ASearchForNoSceneOfWhisparrsSendsNoCommand(string ticked, string line)
    {
        await using var host = await MissingJobs.StartAsync("out");
        host.Whisparr.Excludes("out");

        var progress = await MissingJobs.RunAsync(host, MissingJobs.Ticked, "search", ticked.Split(','));

        Assert.Empty(host.Whisparr.Writes);
        AssertEnded(host, progress, JobStatus.Completed, line);
        Assert.All(progress.Units, unit => Assert.Equal(JobUnitOutcome.Skipped, unit.Outcome));
    }

    // Whisparr can be searching already, so a command that got no answer is not sent again.
    [Theory]
    [InlineData("taken", JobStatus.Completed, "Whisparr accepted the search, but Cove could not confirm it.")]
    [InlineData("lost", JobStatus.Failed, "Nothing was searched. Cove could not reach Whisparr. Check that Whisparr is running.")]
    [InlineData("refused", JobStatus.Failed,
        "Nothing was searched. Whisparr refused the search. The reason is in Whisparr's System → Log Files.")]
    public async Task ASearchThatIsNotConfirmedIsNotReportedAsRunning(string command, JobStatus status, string line)
    {
        await using var host = await MissingJobs.StartAsync("a");
        host.Whisparr.AnsweringAfter = sent => (command, sent.Method.Method) switch
        {
            ("lost", "POST") => WhisparrDouble.Lost(),
            ("refused", "POST") => WhisparrDouble.Error(),
            ("taken", "GET") when sent.Route.StartsWith("command/", StringComparison.Ordinal) => WhisparrDouble.Error(),
            _ => null,
        };

        var progress = await MissingJobs.RunAsync(host, MissingJobs.Ticked, "search", "a");

        Assert.Single(host.Whisparr.Writes);
        AssertEnded(host, progress, status, line);
        Assert.Equal(JobUnitOutcome.Failed, Assert.Single(progress.Units).Outcome);
    }

    // Whisparr can have the command from the moment it is sent, and it searches whatever becomes of the job.
    [Theory]
    [InlineData("POST command", 1, "The job was cancelled. Whisparr can still start the search.")]
    [InlineData("GET command", 1, "The job was cancelled. Whisparr can still start the search.")]
    [InlineData("GET exclusions", 0, "Nothing was searched. The job was cancelled.")]
    [InlineData("GET config/host", 0, "Nothing was searched. The job was cancelled.")]
    public async Task ACancelledSearchSaysWhetherWhisparrCanStillStartIt(string stopsAt, int commands, string line)
    {
        await using var host = await MissingJobs.StartAsync("a");
        using var stopping = new CancellationTokenSource();
        await MissingJobs.QueueAsync(host, MissingJobs.Ticked, "search", "a");
        host.Whisparr.Arriving = sent => sent.ToString().StartsWith(stopsAt, StringComparison.Ordinal)
            ? stopping.CancelAsync()
            : Task.CompletedTask;

        var progress = await host.RunJobsAsync(stopping);

        Assert.Equal(commands, host.Whisparr.Writes.Count);
        AssertEnded(host, progress, JobStatus.Cancelled, line);
    }

    // A failed job shows its error, which is the same line unless Whisparr stopped answering.
    private static void AssertEnded(
        WhisparrSyncHost host, RecordingJobProgress progress, JobStatus status, string line, string? error = null)
    {
        var job = Assert.Single(host.Jobs.GetAllJobs());
        Assert.Equal(
            (status, line, status == JobStatus.Failed ? error ?? line : null),
            (job.Status, Assert.Single(progress.Summaries), job.Error));
    }
}
