using System.Net;
using System.Text.Json.Nodes;
using Cove.Core.Entities;
using Cove.Core.Interfaces;
using WhisparrSync.Contracts;
using WhisparrSync.Identity;
using WhisparrSync.Tests.TestSupport;

namespace WhisparrSync.Tests.Monitoring;

// The studio and the performer are in Whisparr, and the scenes in Cove are not.
public sealed class SyncScenesRouteTests
{
    private const string SceneIds = "33333333-3333-4333-8333-3333333333";

    private const string Stopped =
        "Whisparr stopped answering, so nothing more was sent to it. Start Whisparr, then run this again.";

    // The refresh comes after the last add, because Whisparr shows a scene in the studio's catalogue
    // only then. The body the press carries names other rows, and none of them is asked for. Neither is a
    // scene of another studio or performer, nor one whose id is blank or of another metadata source.
    [Theory]
    [InlineData("studio", "[Whisparr Sync] Sync my scenes, Studio 1", "RefreshStudios", "studioIds")]
    [InlineData("performer", "[Whisparr Sync] Sync my scenes, Performer 2", "RefreshPerformers", "performerIds")]
    public async Task EachSceneWithAnIdIsAddedOnceUnmonitoredAndItsFileIsLinked(
        string kind, string named, string refresh, string ids)
    {
        await using var host = await HeldAsync();
        await AddSceneAsync(host, ExampleLibrary.OtherScene);
        await AddSceneAsync(host, ExampleLibrary.OtherScene);
        await host.Library.SceneAsync(null, studioId: 1, performerId: 1);
        await host.Library.SceneAsync(" ", studioId: 1, performerId: 1);
        await host.Library.SceneAsync(Scene(5), 1, 1, IdentityEndpoint.ThePornDb);
        await host.Library.SceneAsync(Scene(6), kind == "studio" ? null : 1, kind == "studio" ? 1 : null);

        var pressed = await host.PostRawAsync(
            $"entity/{kind}/1/sync-scenes", new { foreignId = Scene(9), entityId = 4242 });
        var job = Assert.Single(host.Jobs.Enqueued);
        var progress = await host.RunJobsAsync();

        Assert.Equal(HttpStatusCode.Accepted, pressed.StatusCode);
        Assert.Equal(named, job.Description);
        var held = kind == "studio" ? host.Whisparr.Studios[0] : host.Whisparr.Performers[0];
        Assert.Equal(
            [
                $"movie {ExampleLibrary.OtherScene} False",
                $"movie {ExampleLibrary.OwnedScene} False",
                $"command {refresh} [{held["id"]}]",
            ],
            host.Whisparr.Writes.Take(3).Select(sent => sent.Route == "movie"
                ? $"movie {sent.Json!["foreignId"]} {sent.Json["monitored"]!.GetValue<bool>()}"
                : $"command {sent.Json!["name"]} {sent.Json[ids]?.ToJsonString()}"));
        Assert.Equal(
            ExampleLibrary.OwnedScene,
            Assert.Single(host.Whisparr.Scenes, scene => scene["hasFile"]!.GetValue<bool>())["foreignId"]!
                .GetValue<string>());
        Assert.Equal(
            "2 scenes added, 1 file linked, 3 skipped (no StashDB ID), 1 performer now shown in Whisparr.",
            progress.Summaries[^1]);
        Assert.Equal(JobUnitOutcome.Skipped, Assert.Single(progress.Units).Outcome);
        Assert.Equal(JobStatus.Completed, host.LastJob.Status);
    }

    // Cove can hold thousands of scenes of one studio, so their ids are not all read before the first is
    // added.
    [Fact]
    public async Task EachSceneIsAddedWhileTheIdsAreStillBeingRead()
    {
        await using var host = await HeldAsync();
        await AddSceneAsync(host, ExampleLibrary.OtherScene);
        using var ids = new WatchedQueries(host, "MIN(");
        var open = new List<int>();
        host.Whisparr.Arriving = sent =>
        {
            if (sent.Is(HttpMethod.Post, "movie"))
            {
                open.Add(ids.Open);
            }

            return Task.CompletedTask;
        };

        await host.PostRawAsync("entity/studio/1/sync-scenes", new { });
        await host.RunJobsAsync();

        Assert.Equal([1, 1], open);
    }

    [Fact]
    public async Task AStudioThatWhisparrDoesNotHaveStartsNoJob()
    {
        await using var host = await HeldAsync();
        host.Whisparr.Studios.Clear();

        Assert.Equal(
            new SyncScenesEnqueued(null, RefusalKind.InstanceHoldsNoSuchEntity),
            await host.PostAsync<SyncScenesEnqueued>("entity/studio/1/sync-scenes"));
        Assert.Empty(host.Jobs.Enqueued);
        Assert.Empty(host.Whisparr.Writes);
    }

    // Only an add names a quality profile. The scene with the file is in Whisparr, and the other is not.
    [Theory]
    [InlineData("entity/studio/1/sync-scenes", "{}")]
    [InlineData("entities/bulk-monitor", """{"entityType":"studios","verb":"syncScenes","entityIds":[1]}""")]
    public async Task WhereNoSceneCanBeAddedTheFilesAreLinkedAndTheReasonIsStated(string route, string body)
    {
        await using var host = await HeldAsync();
        await AddSceneAsync(host, ExampleLibrary.OtherScene);
        host.Whisparr.Holds(host.Whisparr.Knows(ExampleLibrary.OwnedScene, ExampleLibrary.Studio));
        await host.ChooseProfileAsync(id: 77);

        await host.PostAsync<JsonObject>(route, JsonNode.Parse(body));
        var progress = await host.RunJobsAsync();

        Assert.Equal(
            "0 scenes added, 1 file linked.\nHD Films is no longer in Whisparr. Choose another quality profile in "
                + "Settings → Extensions → Whisparr Sync.",
            progress.Summaries[^1]);
        Assert.Single(host.Whisparr.SceneFiles);
        Assert.Empty(Added(host));
        Assert.Equal(JobUnitOutcome.Failed, progress.Units[^1].Outcome);
        Assert.Equal(JobStatus.Completed, host.LastJob.Status);
    }

    // Whisparr answers one status for a scene it already holds and for one it does not know, and an
    // add takes a scene off its exclusion list. So nothing is sent for a scene the user excluded,
    // or for one whose exclusion was not read. Whisparr itself excludes a scene older than the
    // studio's date, and the same add sent again is then taken.
    [Fact]
    public async Task EachSceneIsCountedByWhatWhisparrAnsweredForIt()
    {
        await using var host = await HeldAsync();
        host.Whisparr.Studios[0]["afterDate"] = "2015-01-01";
        var (held, excluded, older, unknown) = (Scene(1), Scene(2), Scene(3), Scene(4));
        var (broken, bare, tooLong, exclusionLost) = (Scene(5), Scene(6), Scene(7), Scene(8));
        foreach (var scene in new[] { held, excluded, broken, bare, tooLong, exclusionLost })
        {
            await AddSceneAsync(host, scene);
        }

        await host.Library.SceneAsync(unknown, studioId: 1);
        await AddSceneAsync(host, older, "2014-12-31");
        host.Whisparr.Holds(host.Whisparr.Knows(held, ExampleLibrary.Studio));
        host.Whisparr.Excludes(excluded);
        host.Whisparr.Answering = sent => (sent.ToString(), Named(sent)) switch
        {
            ("POST movie", var named) when named == broken
                => WhisparrDouble.Json(HttpStatusCode.InternalServerError, "not json"),
            ("POST movie", var named) when named == bare => WhisparrDouble.Json(HttpStatusCode.Conflict, "[]"),
            ("POST movie", var named) when named == tooLong => WhisparrDouble.TooLong(HttpStatusCode.Created),
            ("GET exclusions", var named) when named == exclusionLost
                => WhisparrDouble.Lost(),
            _ => null,
        };

        var progress = await RunAsync(host);

        Assert.Equal(
            "3 scenes added, 1 file linked, 1 skipped (excluded), 3 refused by Whisparr, 1 not confirmed by "
                + "Whisparr, 1 performer now shown in Whisparr. The reason is in Whisparr's System → Log Files.",
            progress.Summaries[^1]);
        Assert.Equal(
            [older, older],
            Added(host).Where(named => named == older || named == excluded || named == exclusionLost));
        Assert.Contains(host.Whisparr.Exclusions, row => row["foreignId"]!.GetValue<string>() == excluded);
        Assert.Equal(JobUnitOutcome.Failed, Assert.Single(progress.Units).Outcome);
        Assert.Equal(JobStatus.Completed, host.LastJob.Status);
    }

    // A studio whose every scene is in Whisparr is read again too, for the scenes Cove does not have.
    [Fact]
    public async Task WhereWhisparrHoldsEverySceneItStillGetsTheFilesAndReadsTheStudioAgain()
    {
        await using var host = await HeldAsync();
        host.Whisparr.Holds(host.Whisparr.Knows(ExampleLibrary.OwnedScene, ExampleLibrary.Studio));

        var progress = await RunAsync(host);

        Assert.Equal("0 scenes added, 1 file linked.", progress.Summaries[^1]);
        Assert.Single(host.Whisparr.SceneFiles);
        Assert.Contains(host.Whisparr.Writes, sent => sent.Json!["name"]?.GetValue<string>() == "RefreshStudios");
    }

    [Fact]
    public async Task AStudioWithNoSceneThatHasAnIdSendsNothingAndSaysSo()
    {
        await using var host = await HeldAsync();
        var studio = await host.AddStudioAsync(Scene(9), monitored: true);
        await host.Library.SceneAsync(null, studio);

        var progress = await RunAsync(host, studio);

        Assert.Equal("Nothing was added. 1 scene skipped (no StashDB ID).", progress.Summaries[^1]);
        Assert.Empty(host.Whisparr.Writes);
    }

    [Fact]
    public async Task AJobWhoseEverySceneWasRefusedFails()
    {
        await using var host = await HeldAsync();
        await AddSceneAsync(host, ExampleLibrary.OtherScene);
        host.Whisparr.Answering = sent => sent.Is(HttpMethod.Post, "movie")
            ? WhisparrDouble.Json(HttpStatusCode.BadRequest, "[]")
            : null;

        var progress = await RunAsync(host);

        Assert.Equal(
            "Nothing was added. 2 scenes refused by Whisparr. The reason is in Whisparr's System → Log Files.",
            progress.Summaries[^1]);
        host.AssertFailed(progress.Summaries[^1]);
    }

    [Fact]
    public async Task AJobStopsOnceWhisparrStopsAnsweringAndSaysWhy()
    {
        await using var host = await HeldAsync();
        for (var number = 1; number <= 4; number++)
        {
            await AddSceneAsync(host, Scene(number));
        }

        host.Whisparr.LosesTheConnectionOn(HttpMethod.Post, "movie");

        var progress = await RunAsync(host);

        Assert.Equal(3, Added(host).Count());
        Assert.Equal(Added(host).Distinct(), Added(host));
        Assert.DoesNotContain(host.Whisparr.Writes, sent => sent.Route == "command");
        Assert.Equal(
            "0 scenes added, 3 not confirmed by Whisparr, then Whisparr stopped answering. "
                + "Check that Whisparr is running.",
            progress.Summaries[^1]);
        host.AssertFailed(Stopped);
    }

    // One dropped connection does not say that Whisparr has stopped, so only a row of them ends the
    // job.
    [Fact]
    public async Task AnAddThatIsAnsweredBetweenLostOnesKeepsTheJobGoing()
    {
        await using var host = await HeldAsync();
        for (var number = 1; number <= 4; number++)
        {
            await AddSceneAsync(host, Scene(number));
        }

        var adds = 0;
        host.Whisparr.Answering = sent
            => sent.Is(HttpMethod.Post, "movie") && ++adds != 3 ? WhisparrDouble.Lost() : null;

        var progress = await RunAsync(host);

        Assert.Equal(5, Added(host).Distinct().Count());
        Assert.Equal("1 scene added, 4 not confirmed by Whisparr.", progress.Summaries[^1]);
    }

    [Theory]
    [InlineData("the second scene")]
    [InlineData("the refresh")]
    [InlineData("the link step")]
    public async Task ACancelledJobSaysWhatItAddedAndSendsNoMore(string during)
    {
        await using var host = await HeldAsync();
        if (during == "the second scene")
        {
            await AddSceneAsync(host, ExampleLibrary.OtherScene);
        }

        using var stopping = new CancellationTokenSource();
        host.Whisparr.Arriving = sent => during switch
        {
            "the second scene" => sent.Is(HttpMethod.Get, "exclusions") && Named(sent) == ExampleLibrary.OwnedScene,
            "the refresh" => sent.Is(HttpMethod.Post, "command"),
            _ => host.Whisparr.Commands.Count > 0,
        }
            ? stopping.CancelAsync()
            : Task.CompletedTask;

        await host.PostAsync<SyncScenesEnqueued>("entity/studio/1/sync-scenes");
        var progress = await host.RunJobsAsync(stopping);

        Assert.Equal("1 scene added, then cancelled.", progress.Summaries[^1]);
        Assert.Equal(JobStatus.Cancelled, host.LastJob.Status);
        Assert.Equal(
            [during == "the second scene" ? ExampleLibrary.OtherScene : ExampleLibrary.OwnedScene], Added(host));
        Assert.Equal(
            during == "the second scene" ? 0 : 1, host.Whisparr.Writes.Count(sent => sent.Route == "command"));
    }

    // The first file is given, and the next scene is then read for its own.
    [Fact]
    public async Task AJobCancelledAmongTheFilesSaysHowManyItLinked()
    {
        await using var host = await HeldAsync();
        await host.AddFileAsync(
            host.LibraryFolder + "/other/scene.mp4", await AddSceneAsync(host, ExampleLibrary.OtherScene));
        using var stopping = new CancellationTokenSource();
        host.Whisparr.Arriving = sent => sent.Is(HttpMethod.Get, "movie") && host.Whisparr.SceneFiles.Count == 1
            ? stopping.CancelAsync()
            : Task.CompletedTask;

        await host.PostAsync<SyncScenesEnqueued>("entity/studio/1/sync-scenes");
        var progress = await host.RunJobsAsync(stopping);

        Assert.Equal("2 scenes added, 1 file linked, then cancelled.", progress.Summaries[^1]);
        Assert.Equal(JobStatus.Cancelled, host.LastJob.Status);
    }

    [Fact]
    public async Task ASecondRunSaysThatWhisparrHasEverything()
    {
        await using var host = await HeldAsync();
        await RunAsync(host);
        host.Whisparr.FinishRefreshes();
        host.Whisparr.Forget();

        var progress = await RunAsync(host);

        Assert.Equal("Whisparr already has all your scenes and files.", progress.Summaries[^1]);
        Assert.Equal(JobUnitOutcome.Succeeded, Assert.Single(progress.Units).Outcome);
        Assert.Single(host.Whisparr.Scenes);
    }

    // A scene with no file is not one of those whose files are linked.
    [Fact]
    public async Task TheLineOfARunningJobSaysItsPartAndHowFarThatIs()
    {
        await using var host = await HeldAsync();
        await host.AddFileAsync(
            host.LibraryFolder + "/other/scene.mp4", await AddSceneAsync(host, ExampleLibrary.OtherScene));
        await AddSceneAsync(host, Scene(1));
        await host.Library.SceneAsync(null, studioId: 1);
        await host.Library.SceneAsync(" ", studioId: 1);
        await host.Library.SceneAsync(Scene(5), studioId: 1, endpoint: IdentityEndpoint.ThePornDb);
        var progress = new RecordingJobProgress();
        var adds = new List<string?>();
        host.Whisparr.Arriving = sent =>
        {
            if (sent.Is(HttpMethod.Post, "movie"))
            {
                adds.Add(progress.Reports[^1].SubTask);
            }

            return Task.CompletedTask;
        };

        await host.PostAsync<SyncScenesEnqueued>("entity/studio/1/sync-scenes");
        await host.Jobs.RunQueuedAsync(progress, TestContext.Current.CancellationToken);

        Assert.Equal(["Adding scenes, 0 of 3.", "Adding scenes, 1 of 3.", "Adding scenes, 2 of 3."], adds);
        Assert.Equal(
            [
                "Adding scenes, 0 of 3.",
                "Adding scenes, 1 of 3.",
                "Adding scenes, 2 of 3.",
                "Adding scenes, 3 of 3.",
                "Linking files, 0 of 2 scenes.",
                "Linking files, 1 of 2 scenes.",
                "Linking files, 2 of 2 scenes.",
            ],
            progress.Reports.Select(report => report.SubTask).Distinct());
        var bar = progress.Reports.Select(report => report.Fraction).ToList();
        Assert.Equal(bar.Order(), bar);
        Assert.Equal(1d, bar[^1]);
    }

    [Theory]
    [InlineData("entity/studio/1/sync-scenes", "{}", "this studio's scene list")]
    [InlineData("entity/performer/1/sync-scenes", "{}", "this performer's scene list")]
    [InlineData(
        "entities/bulk-monitor",
        """{"entityType":"studios","verb":"syncScenes","entityIds":[1,2]}""",
        "these studios' scene lists")]
    public async Task AWaitForWhisparrIsAPartOfItsOwn(string route, string body, string lists)
    {
        await using var host = await HeldAsync(clock: new WakesAtOnce());
        await host.AddStudioAsync(Scene(9), monitored: false);
        await AddSceneAsync(host, ExampleLibrary.OtherScene);
        AfterTheRefresh(host, () => host.Whisparr.Commands[^1]["status"] = "started");
        host.Whisparr.Arriving = sent =>
        {
            if (sent.Is(HttpMethod.Get, "command")
                && host.Whisparr.Requests.Count(earlier => earlier.Is(HttpMethod.Get, "command")) == 2)
            {
                host.Whisparr.Commands.Single(one => one["status"]!.GetValue<string>() == "started")["status"] = "completed";
            }

            return Task.CompletedTask;
        };

        await host.PostAsync<JsonObject>(route, JsonNode.Parse(body));
        var progress = await host.RunJobsAsync();

        Assert.Equal(
            [
                "Adding scenes, 0 of 2.",
                "Adding scenes, 1 of 2.",
                "Adding scenes, 2 of 2.",
                $"Waiting for Whisparr to finish reading {lists}. This can take several minutes.",
                "Linking files, 0 of 1 scene.",
                "Linking files, 1 of 1 scene.",
            ],
            progress.Reports.Select(report => report.SubTask).Distinct());
    }

    // Each of the three would show as a grab in Whisparr: a monitored add, its search flag, and a search.
    [Theory]
    [InlineData("entity/studio/1/sync-scenes", "{}")]
    [InlineData("entity/performer/1/sync-scenes", "{}")]
    [InlineData("entities/bulk-monitor", """{"entityType":"studios","verb":"syncScenes","entityIds":[1]}""")]
    [InlineData("scenes/batch", """{"entityType":"video","verb":"sync","coveIds":[1,2]}""")]
    public async Task ASyncAsksWhisparrForNoDownload(string route, string body)
    {
        await using var host = await HeldAsync();
        await AddSceneAsync(host, ExampleLibrary.OtherScene);

        await host.PostAsync<JsonObject>(route, JsonNode.Parse(body));
        await host.RunJobsAsync();

        var adds = host.Whisparr.Writes.Where(sent => sent.Is(HttpMethod.Post, "movie")).ToList();
        Assert.Equal(2, adds.Count);
        Assert.All(adds, sent => Assert.Equal(
            (false, false),
            (sent.Json!["monitored"]!.GetValue<bool>(),
                sent.Json["addOptions"]!["searchForMovie"]!.GetValue<bool>())));
        Assert.DoesNotContain(
            host.Whisparr.Writes,
            sent => sent.Route == "command"
                && sent.Json!["name"]!.GetValue<string>().Contains("Search", StringComparison.Ordinal));
        Assert.All(host.Whisparr.Scenes, scene => Assert.False(scene["monitored"]!.GetValue<bool>()));
        Assert.Single(host.Whisparr.SceneFiles);
    }

    // The scenes are in Whisparr and their files are not linked, which a completed job alone hides.
    [Fact]
    public async Task ASetupThatIsIncompleteAtTheLinkStepIsReportedBesideTheAddedScene()
    {
        await using var host = await HeldAsync();
        AfterTheRefresh(host, host.Whisparr.Notifications.Clear);

        var progress = await RunAsync(host);

        Assert.Equal(JobUnitOutcome.Failed, Assert.Single(progress.Units).Outcome);
        Assert.StartsWith(
            "1 scene added.\nNo files were linked. ", progress.Summaries[^1], StringComparison.Ordinal);
    }

    [Fact]
    public async Task AWhisparrThatStopsAnsweringAtTheLinkStepFailsTheJob()
    {
        await using var host = await HeldAsync();
        for (var number = 1; number <= 3; number++)
        {
            await host.AddFileAsync(
                $"{host.LibraryFolder}/{number}/scene.mp4", await AddSceneAsync(host, Scene(number)));
        }

        host.Whisparr.LosesTheConnectionOn(HttpMethod.Get, "movie");

        var progress = await RunAsync(host);

        Assert.Equal(
            "4 scenes added, 3 not confirmed by Whisparr, then Whisparr stopped answering. Check that Whisparr is "
                + "running.",
            progress.Summaries[^1]);
        host.AssertFailed(Stopped);
    }

    // The settings page asks for the path of the folder from what the job recorded. The file in it is not
    // linked, which a completed job alone hides.
    [Fact]
    public async Task ALibraryFolderWhisparrDoesNotSeeIsRecordedForTheSettings()
    {
        await using var host = await HeldAsync();
        var folder = host.AddLibraryFolder("/not/a/root/folder");
        await host.AddFileAsync(
            folder + "/unseen/unseen.mp4", await AddSceneAsync(host, ExampleLibrary.OtherScene));

        var progress = await RunAsync(host);

        Assert.Equal(JobUnitOutcome.Failed, Assert.Single(progress.Units).Outcome);
        Assert.Equal(
            folder, Assert.Single((await host.StoredOptionsAsync()).InstanceSettings.OutboundRefusals).Root);
    }

    // The same folder stops the adds and the links, and the page shows two reasons at most.
    [Fact]
    public async Task ALibraryFolderThatStopsTheAddsAndTheLinksIsNamedOnce()
    {
        await using var host = await HeldAsync();
        var folder = host.AddLibraryFolder("/not/a/root/folder");
        foreach (var scene in new[] { Scene(1), Scene(2), Scene(3) })
        {
            await host.AddFileAsync($"{folder}/{scene}/scene.mp4", await AddSceneAsync(host, scene));
        }

        host.Whisparr.Holds(host.Whisparr.Knows(Scene(1), ExampleLibrary.Studio));
        host.Whisparr.Holds(host.Whisparr.Knows(Scene(2), ExampleLibrary.Studio));
        File.Delete($"{folder}/{Scene(2)}/scene.mp4");

        var reasons = (await RunAsync(host)).Summaries[^1].Split('\n')[1..];

        Assert.Empty(Added(host));
        Assert.Collection(
            reasons,
            reason => Assert.StartsWith($"Nothing under {folder} was linked: ", reason, StringComparison.Ordinal),
            reason => Assert.Equal("Some files were not linked: they are not on disk.", reason));
    }

    // The job can wait behind others for a long time after the press.
    [Theory]
    [InlineData("quality profile", "Nothing was added.\nWhisparr has no quality profile. Add one in Whisparr's Settings → Profiles.")]
    [InlineData("chosen quality profile", "Nothing was added.\nHD Films is no longer in Whisparr. Choose another quality profile in Settings → Extensions → Whisparr Sync.")]
    [InlineData("studio", "Nothing was added. Whisparr does not have this studio or performer.")]
    [InlineData("ID", "Nothing was added. This studio or performer has no ID from the metadata source Whisparr uses. Add it under \"Remote IDs\" in its Edit dialog.")]
    [InlineData("single ID", "Nothing was added. This studio or performer has more than one ID from the metadata source Whisparr uses. Remove the wrong ones under \"Remote IDs\" in its Edit dialog.")]
    public async Task WhatWentWhileTheJobWaitedStopsItBeforeTheFirstAdd(string gone, string said)
    {
        await using var host = await HeldAsync();
        await host.PostAsync<SyncScenesEnqueued>("entity/studio/1/sync-scenes");
        switch (gone)
        {
            case "quality profile":
                host.Whisparr.QualityProfiles.Clear();
                break;
            case "chosen quality profile":
                await host.ChooseProfileAsync(id: 77);
                break;
            case "ID" or "single ID":
                await using (var db = host.NewContext())
                {
                    if (gone == "ID")
                    {
                        db.RemoveRange(db.Set<StudioRemoteId>());
                    }
                    else
                    {
                        db.Add(new StudioRemoteId
                        {
                            StudioId = 1,
                            Endpoint = LibrarySeed.StashDb,
                            RemoteId = ExampleLibrary.OtherScene,
                        });
                    }

                    await db.SaveChangesAsync(TestContext.Current.CancellationToken);
                }

                break;
            default:
                host.Whisparr.Studios.Clear();
                break;
        }

        var progress = await host.RunJobsAsync();

        Assert.StartsWith(said, progress.Summaries[^1], StringComparison.Ordinal);
        host.AssertFailed(progress.Summaries[^1]);
        Assert.Empty(host.Whisparr.Writes);
    }

    private static async Task<WhisparrSyncHost> HeldAsync(bool locked = true, TimeProvider? clock = null)
    {
        var host = await ExampleLibrary.StartAsync(held: false, clock: clock);
        host.Whisparr.HoldsStudio(ExampleLibrary.Studio, monitored: false);
        host.Whisparr.HoldsPerformer(ExampleLibrary.Performer, monitored: false);
        host.Whisparr.MetadataSource["locked"] = locked;
        await host.HoldSetupAsync();
        return host;
    }

    private static string Scene(int number) => SceneIds + (10 + number);

    private static Task<int> AddSceneAsync(WhisparrSyncHost host, string foreignId, string date = "2020-01-01")
    {
        host.Whisparr.Knows(foreignId, ExampleLibrary.Studio, date: date);
        return host.Library.SceneAsync(foreignId, studioId: 1, performerId: 1);
    }

    private static async Task<RecordingJobProgress> RunAsync(WhisparrSyncHost host, int studio = 1)
    {
        Assert.NotNull(
            (await host.PostAsync<SyncScenesEnqueued>($"entity/studio/{studio}/sync-scenes")).JobId);
        return await host.RunJobsAsync();
    }

    // The refresh is the last request of the adding.
    private static void AfterTheRefresh(WhisparrSyncHost host, Action act)
        => host.Whisparr.AnsweringAfter = sent =>
        {
            if (sent.Is(HttpMethod.Post, "command"))
            {
                act();
            }

            return null;
        };

    private static string? Named(SentRequest sent)
        => sent.Method == HttpMethod.Get ? sent.Query("stashId") : (sent.Json as JsonObject)?["foreignId"]?.GetValue<string>();

    private static IEnumerable<string> Added(WhisparrSyncHost host)
        => host.Whisparr.Writes.Where(sent => sent.Route == "movie").Select(sent => Named(sent)!);
}
