using System.Net;
using System.Text.Json.Nodes;
using Cove.Core.Entities;
using Cove.Core.Interfaces;
using WhisparrSync.Contracts;
using WhisparrSync.Identity;
using WhisparrSync.Tests.TestSupport;

namespace WhisparrSync.Tests.Monitoring;

// "Add my scenes": the press, the job it starts, what Whisparr holds afterwards and what the reader is
// told. The studio and the performer are in Whisparr, and the scenes in Cove are not.
public sealed class AddAllMissingRouteTests
{
    private const string SceneIds = "33333333-3333-4333-8333-3333333333";

    private const string Stopped =
        "Whisparr stopped answering, so nothing more was sent to it. Start Whisparr, then run this again.";

    // The refresh comes after the last add, because Whisparr shows a scene in the studio's catalogue
    // only then. The body the press carries names other rows, and none of them is asked for. Neither is a
    // scene of another studio or performer, nor one whose id is blank or of another metadata source.
    [Theory]
    [InlineData("studio", "[Whisparr Sync] Add my scenes, Studio 1", "RefreshStudios", "studioIds")]
    [InlineData("performer", "[Whisparr Sync] Add my scenes, Performer 2", "RefreshPerformers", "performerIds")]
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
            $"entity/{kind}/1/add-all-missing", new { foreignId = Scene(9), entityId = 4242 });
        var job = Assert.Single(host.Jobs.Enqueued);
        var progress = await host.RunJobsAsync();

        Assert.Equal(HttpStatusCode.Accepted, pressed.StatusCode);
        Assert.Equal(named, job.Description);
        var held = kind == "studio" ? host.Whisparr.Studios[0] : host.Whisparr.Performers[0];
        Assert.Equal(
            [
                $"movie {ExampleLibrary.OwnedScene} False",
                $"movie {ExampleLibrary.OtherScene} False",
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
            "2 scenes added. 1 folder created, 1 file linked, 1 imported by Whisparr, "
                + "1 performer listed in Whisparr.",
            progress.Summaries[^1]);
        Assert.Equal(JobStatus.Completed, host.Jobs.GetAllJobs()[^1].Status);
    }

    // Cove can hold thousands of scenes of one studio, so their ids are not all read before the first is
    // added.
    [Fact]
    public async Task EachSceneIsAddedWhileTheIdsAreStillBeingRead()
    {
        await using var host = await HeldAsync();
        await AddSceneAsync(host, ExampleLibrary.OtherScene);
        using var ids = new WatchedQueries(host, "SELECT DISTINCT");
        var open = new List<int>();
        host.Whisparr.Arriving = sent =>
        {
            if (sent.Is(HttpMethod.Post, "movie"))
            {
                open.Add(ids.Open);
            }

            return Task.CompletedTask;
        };

        await host.PostRawAsync("entity/studio/1/add-all-missing", new { });
        await host.RunJobsAsync();

        Assert.Equal([1, 1], open);
    }

    [Theory]
    [InlineData(MonitorRefusalKind.InstanceHoldsNoSuchEntity)]
    [InlineData(MonitorRefusalKind.NoQualityProfile)]
    [InlineData(MonitorRefusalKind.NoRootFolder)]
    public async Task WhereNoSceneCouldBeAddedThePressStartsNoJob(MonitorRefusalKind refusal)
    {
        await using var host = await HeldAsync();
        switch (refusal)
        {
            case MonitorRefusalKind.InstanceHoldsNoSuchEntity:
                host.Whisparr.Studios.Clear();
                break;
            case MonitorRefusalKind.NoQualityProfile:
                host.Whisparr.QualityProfiles.Clear();
                break;
            default:
                host.Whisparr.RootFolders.Clear();
                break;
        }

        Assert.Equal(
            new AddAllMissingEnqueued(null, refusal),
            await host.PostAsync<AddAllMissingEnqueued>("entity/studio/1/add-all-missing"));
        Assert.Empty(host.Jobs.Enqueued);
        Assert.Empty(host.Whisparr.Writes);
    }

    // Whisparr answers one status for a scene it already holds and for one it does not know, and takes
    // a scene it is asked for off its exclusion list. So a scene a person excluded is asked for by
    // nobody, and neither is one whose exclusion was not read. Whisparr itself excludes a scene older
    // than the studio's date, and the same add sent again then lands.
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

        Assert.StartsWith(
            "3 scenes added, 1 already in Whisparr, 1 excluded in Whisparr, 3 refused by Whisparr, "
                + "1 not confirmed by Whisparr. ",
            progress.Summaries[^1],
            StringComparison.Ordinal);
        Assert.Equal(
            [older, older],
            Added(host).Where(named => named == older || named == excluded || named == exclusionLost));
        Assert.Contains(host.Whisparr.Exclusions, row => row["foreignId"]!.GetValue<string>() == excluded);
        Assert.Equal(JobUnitOutcome.Failed, Assert.Single(progress.Units).Outcome);
        Assert.Equal(JobStatus.Completed, host.Jobs.GetAllJobs()[^1].Status);
    }

    // A studio whose every scene is in Whisparr is read again too, for the scenes Cove does not have.
    [Fact]
    public async Task WhereWhisparrHoldsEverySceneTheCatalogueIsStillRefreshed()
    {
        await using var host = await HeldAsync();
        host.Whisparr.Holds(host.Whisparr.Knows(ExampleLibrary.OwnedScene, ExampleLibrary.Studio));

        var progress = await RunAsync(host);

        Assert.StartsWith(
            "Nothing was added. 1 scene already in Whisparr. ", progress.Summaries[^1], StringComparison.Ordinal);
        Assert.Contains(host.Whisparr.Writes, sent => sent.Json!["name"]?.GetValue<string>() == "RefreshStudios");
    }

    [Fact]
    public async Task AStudioWithNoSceneThatHasAnIdSendsNothingAndSaysSo()
    {
        await using var host = await HeldAsync();
        var studio = await host.AddStudioAsync(Scene(9), monitored: true);
        await host.Library.SceneAsync(null, studio);

        var progress = await RunAsync(host, studio);

        Assert.StartsWith(
            "Nothing was added. No video has an ID from the metadata source Whisparr uses.",
            progress.Summaries[^1],
            StringComparison.Ordinal);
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

        Assert.StartsWith(
            "Nothing was added. Whisparr refused all 2 scenes. The reason is in Whisparr's System → Log Files. ",
            progress.Summaries[^1],
            StringComparison.Ordinal);
        AssertFailed(host, progress.Summaries[^1]);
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
        AssertFailed(host, Stopped);
    }

    // A dropped connection is no Whisparr that has stopped, so only a row of them ends the job.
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
        Assert.StartsWith(
            "1 scene added, 4 not confirmed by Whisparr. ", progress.Summaries[^1], StringComparison.Ordinal);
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
            "the second scene" => sent.Is(HttpMethod.Get, "exclusions") && Named(sent) == ExampleLibrary.OtherScene,
            "the refresh" => sent.Is(HttpMethod.Post, "command"),
            _ => host.Whisparr.Commands.Count > 0,
        }
            ? stopping.CancelAsync()
            : Task.CompletedTask;

        await host.PostAsync<AddAllMissingEnqueued>("entity/studio/1/add-all-missing");
        var progress = await host.RunJobsAsync(stopping);

        Assert.Equal("1 scene added, then cancelled.", progress.Summaries[^1]);
        Assert.Equal(JobStatus.Cancelled, host.Jobs.GetAllJobs()[^1].Status);
        Assert.Equal([ExampleLibrary.OwnedScene], Added(host));
        Assert.Equal(
            during == "the second scene" ? 0 : 1, host.Whisparr.Writes.Count(sent => sent.Route == "command"));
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
            "1 scene added. No files were linked. ", progress.Summaries[^1], StringComparison.Ordinal);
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

        Assert.StartsWith("4 scenes added. ", progress.Summaries[^1], StringComparison.Ordinal);
        Assert.EndsWith(
            ", then Whisparr stopped answering. Check that Whisparr is running.",
            progress.Summaries[^1],
            StringComparison.Ordinal);
        AssertFailed(host, Stopped);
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

    // Whisparr is not locked to its metadata source, so each step of the job reads it again. The setup
    // check at the link step still reads it, and the read after that does not.
    [Fact]
    public async Task AMetadataSourceThatIsNotReadAtTheLinkStepIsReportedBesideTheAddedScene()
    {
        await using var host = await HeldAsync(locked: false);
        var reads = 0;
        host.Whisparr.Answering = sent =>
            host.Whisparr.Commands.Count > 0 && sent.Is(HttpMethod.Get, "config/metadatasource") && ++reads > 1
                ? WhisparrDouble.Json(HttpStatusCode.OK, "{}")
                : null;

        var progress = await RunAsync(host);

        Assert.Equal(
            "1 scene added. No files were linked. Cove could not read which metadata source Whisparr uses.",
            progress.Summaries[^1]);
        Assert.Equal(JobStatus.Failed, host.Jobs.GetAllJobs()[^1].Status);
    }

    // The job can wait behind others for a long time after the press.
    [Theory]
    [InlineData("setup", "Nothing was changed. Whisparr Sync setup is not finished.")]
    [InlineData("quality profile", "Nothing was added. Whisparr has no quality profile. Add one in Whisparr's Settings → Profiles.")]
    [InlineData("chosen quality profile", "Nothing was added. HD Films is no longer in Whisparr. Choose another quality profile in Settings → Extensions → Whisparr Sync.")]
    [InlineData("studio", "Nothing was added. Whisparr does not have this studio or performer.")]
    [InlineData("ID", "Nothing was added. This studio or performer has no ID from the metadata source Whisparr uses. Add it under \"Remote IDs\" in its Edit dialog.")]
    [InlineData("single ID", "Nothing was added. This studio or performer has more than one ID from the metadata source Whisparr uses. Remove the wrong ones under \"Remote IDs\" in its Edit dialog.")]
    public async Task WhatWentWhileTheJobWaitedStopsItBeforeTheFirstAdd(string gone, string said)
    {
        await using var host = await HeldAsync();
        await host.PostAsync<AddAllMissingEnqueued>("entity/studio/1/add-all-missing");
        switch (gone)
        {
            case "setup":
                host.Whisparr.Notifications.Clear();
                break;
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
        AssertFailed(host, progress.Summaries[^1]);
        Assert.Empty(host.Whisparr.Writes);
    }

    private static async Task<WhisparrSyncHost> HeldAsync(bool locked = true)
    {
        var host = await ExampleLibrary.StartAsync(held: false);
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
            (await host.PostAsync<AddAllMissingEnqueued>($"entity/studio/{studio}/add-all-missing")).JobId);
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

    private static void AssertFailed(WhisparrSyncHost host, string said)
        => Assert.Equal(
            (JobStatus.Failed, said), (host.Jobs.GetAllJobs()[^1].Status, host.Jobs.GetAllJobs()[^1].Error));
}
