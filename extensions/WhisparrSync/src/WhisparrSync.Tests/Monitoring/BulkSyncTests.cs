using System.Net;
using Cove.Core.Auth;
using Cove.Core.Entities;
using Cove.Core.Interfaces;
using WhisparrSync.Api;
using WhisparrSync.Contracts;
using WhisparrSync.Tests.TestSupport;

namespace WhisparrSync.Tests.Monitoring;

// Studio 1 has one scene with a file, and studio 2 one more. Whisparr has the studios and no scene.
public sealed class BulkSyncTests
{
    private const string Second = "11111111-1111-4111-8111-111111111113";

    private const string SceneOfSecond = "33333333-3333-4333-8333-333333333333";

    [Fact]
    public async Task EachStudioGetsItsScenesAndFilesAndOneThatWhisparrLacksIsSkipped()
    {
        await using var host = await StartAsync();
        var lacking = await host.Library.StudioAsync(ExampleLibrary.OtherScene);
        await host.Library.SceneAsync(ExampleLibrary.OtherScene, lacking);

        var progress = await host.RunSelectionAsync("syncScenes", [1, lacking, 2]);

        Assert.Equal(
            "2 scenes added, 2 files linked, 1 studio skipped (not in Whisparr), 2 performers now shown in Whisparr.",
            progress.Summaries[^1]);
        Assert.Equal(
            [
                WhisparrSyncHost.Unit(1, JobUnitOutcome.Succeeded),
                WhisparrSyncHost.Unit(lacking, JobUnitOutcome.Skipped, RefusalKind.InstanceHoldsNoSuchEntity),
                WhisparrSyncHost.Unit(2, JobUnitOutcome.Succeeded),
                new ReportedUnit("linking", JobUnitOutcome.Succeeded, Disposed: true),
            ],
            progress.Units);
        Assert.Equal([4], progress.DeclaredUnitCounts);
        Assert.Equal("Adding scenes, 0 of 3.", progress.Reports[0].SubTask);
        Assert.Equal("Linking files, 2 of 2 scenes.", progress.Reports[^1].SubTask);
    }

    // Two performers can be in the same video, which is then one video with no ID and not two.
    [Fact]
    public async Task AVideoWithNoIdIsCountedOnceHoweverManyOfThePerformersAreInIt()
    {
        await using var host = await WhisparrSyncHost.StartReadyAsync(held: true, monitored: false);
        var second = await host.Library.PerformerAsync(ExampleLibrary.HiddenPerformer);
        var video = await host.Library.SceneAsync(null, performerId: 1);
        await using (var db = host.NewContext())
        {
            db.Add(new VideoPerformer { VideoId = video, PerformerId = second });
            await db.SaveChangesAsync(TestContext.Current.CancellationToken);
        }

        await host.PostAsync<JobEnqueued>(
            "entities/bulk-monitor",
            new { entityType = "performers", verb = "syncScenes", entityIds = new[] { 1, second } });
        var progress = await host.RunJobsAsync();

        Assert.Equal("0 scenes added, 1 file linked, 1 scene skipped (no StashDB ID), 1 performer now shown in Whisparr.",
            progress.Summaries[^1]);
    }

    // Two performers can be in the same scene, which Whisparr is then sent once and the line counts once.
    [Fact]
    public async Task ASceneOfTwoPerformersIsSyncedOnce()
    {
        await using var host = await ExampleLibrary.StartAsync(held: false);
        host.Whisparr.HoldsPerformer(ExampleLibrary.Performer, monitored: false);
        host.Whisparr.HoldsPerformer(ExampleLibrary.HiddenPerformer, monitored: false);
        host.Whisparr.Excludes(ExampleLibrary.OtherScene);
        host.Whisparr.ReadsBeforeAnImportBegins = int.MaxValue;
        var second = await host.Library.PerformerAsync(ExampleLibrary.HiddenPerformer);
        var excluded = await host.Library.SceneAsync(ExampleLibrary.OtherScene, performerId: 1);
        await using (var db = host.NewContext())
        {
            db.AddRange(
                new VideoPerformer { VideoId = 1, PerformerId = second },
                new VideoPerformer { VideoId = excluded, PerformerId = second });
            await db.SaveChangesAsync(TestContext.Current.CancellationToken);
        }

        await host.HoldSetupAsync();

        await host.PostAsync<JobEnqueued>(
            "entities/bulk-monitor",
            new { entityType = "performers", verb = "syncScenes", entityIds = new[] { 1, second } });
        var progress = await host.RunJobsAsync();

        Assert.Equal("1 scene added, 1 file linked, 1 scene skipped (excluded).", progress.Summaries[^1]);
        Assert.Equal("Adding scenes, 0 of 2.", progress.Reports[0].SubTask);
        Assert.Equal("Linking files, 1 of 1 scene.", progress.Reports[^1].SubTask);
        Assert.Single(
            host.Whisparr.Writes,
            sent => sent.Route == "command" && sent.Json!["name"]!.GetValue<string>() == "ManualImport");
        Assert.Equal(JobUnitOutcome.Skipped, progress.Units[^1].Outcome);
    }

    // Cove can have a scene twice, once without a file. The performer whose video has none comes first.
    [Fact]
    public async Task AFileIsLinkedWhereOnlyALaterPerformersVideoOfTheSceneHasOne()
    {
        await using var host = await ExampleLibrary.StartAsync(held: false);
        host.Whisparr.HoldsPerformer(ExampleLibrary.Performer, monitored: false);
        host.Whisparr.HoldsPerformer(ExampleLibrary.HiddenPerformer, monitored: false);
        var second = await host.Library.PerformerAsync(ExampleLibrary.HiddenPerformer);
        await host.Library.SceneAsync(ExampleLibrary.OtherScene, performerId: 1);
        await host.AddFileAsync(
            host.LibraryFolder + "/other/scene.mp4",
            await host.Library.SceneAsync(ExampleLibrary.OtherScene, performerId: second));
        await host.HoldSetupAsync();

        await host.PostAsync<JobEnqueued>(
            "entities/bulk-monitor",
            new { entityType = "performers", verb = "syncScenes", entityIds = new[] { 1, second } });
        var progress = await host.RunJobsAsync();

        Assert.StartsWith("2 scenes added, 2 files linked", progress.Summaries[^1], StringComparison.Ordinal);
        Assert.Equal("Linking files, 2 of 2 scenes.", progress.Reports[^1].SubTask);
    }

    // The scenes of a studio that Cove hides from the user are not in the count either.
    [Fact]
    public async Task TheCountOfARunningJobLeavesOutAStudioTheCallerMayNotSee()
    {
        await using var host = await StartAsync();
        host.Caller = WhisparrSyncHost.CallerHolding(RoutePermissions.UseKey, Permissions.StudiosRead);
        host.Authorization.Denied.Add((EntityKinds.Studio, 2));

        var progress = await host.RunSelectionAsync("syncScenes", [1, 2]);

        Assert.Equal("Adding scenes, 0 of 1.", progress.Reports[0].SubTask);
        Assert.Equal(
            "1 scene added, 1 file linked, 1 studio skipped (no access for your Cove account), 2 performers now shown in "
                + "Whisparr.",
            progress.Summaries[^1]);
    }

    [Theory]
    [InlineData("the second studio", "1 scene added, then cancelled.")]
    [InlineData("the second setup check", "2 scenes added, then cancelled.")]
    [InlineData("the second file", "2 scenes added, 1 file linked, 2 performers now shown in Whisparr, then cancelled.")]
    public async Task ACancelledJobSaysWhatItAddedAndLinked(string during, string line)
    {
        await using var host = await StartAsync();
        using var stopping = new CancellationTokenSource();
        host.Whisparr.Arriving = sent => during switch
        {
            "the second studio" => sent.Is(HttpMethod.Get, "studio/" + Second),
            "the second setup check" => sent.Is(HttpMethod.Get, "notification") && host.Whisparr.Scenes.Count == 2,
            _ => sent.Is(HttpMethod.Get, "movie") && host.Whisparr.SceneFiles.Count == 1,
        }
            ? stopping.CancelAsync()
            : Task.CompletedTask;

        var progress = await host.RunSelectionAsync("syncScenes", [1, 2], stopping: stopping);

        Assert.Equal(line, progress.Summaries[^1]);
        Assert.Equal(JobStatus.Cancelled, host.LastJob.Status);
    }

    [Fact]
    public async Task ASetupThatIsUndoneByTheLinkStepLeavesTheFilesAloneAndSaysSo()
    {
        await using var host = await StartAsync();
        host.Whisparr.AnsweringAfter = sent =>
        {
            if (sent.Is(HttpMethod.Post, "movie"))
            {
                host.Whisparr.Notifications.Clear();
            }

            return null;
        };

        var progress = await host.RunSelectionAsync("syncScenes", [1, 2]);

        Assert.Equal(
            "2 scenes added.\nNo files were linked. Whisparr Sync setup is not finished. The Import webhook check "
                + "failed. Finish the setup in Settings → Extensions → Whisparr Sync.",
            progress.Summaries[^1]);
        Assert.Equal(JobUnitOutcome.Failed, progress.Units[^1].Outcome);
        Assert.Empty(host.Whisparr.SceneFiles);
    }

    // The units of the studios say that they succeeded, so only the unit of the linking carries it.
    [Fact]
    public async Task ASceneThatWhisparrRefusedLeavesTheJobWithWorkUndone()
    {
        await using var host = await StartAsync();
        host.Whisparr.Answering = sent => sent.Is(HttpMethod.Post, "movie")
            && sent.Json!["foreignId"]!.GetValue<string>() == SceneOfSecond
                ? WhisparrDouble.Json(HttpStatusCode.BadRequest, "[]")
                : null;

        var progress = await host.RunSelectionAsync("syncScenes", [1, 2]);

        Assert.Equal(
            "1 scene added, 1 file linked, 1 scene refused by Whisparr, 2 performers now shown in Whisparr. The reason is "
                + "in Whisparr's System → Log Files.",
            progress.Summaries[^1]);
        Assert.Equal(JobUnitOutcome.Failed, progress.Units[^1].Outcome);
    }

    private static async Task<WhisparrSyncHost> StartAsync()
    {
        var host = await ExampleLibrary.StartAsync(held: false);
        host.Whisparr.HoldsStudio(ExampleLibrary.Studio, monitored: false);
        var second = await host.AddStudioAsync(Second, monitored: false);
        host.Whisparr.Knows(SceneOfSecond, Second);
        await host.AddFileAsync(
            host.LibraryFolder + "/second/scene.mp4", await host.Library.SceneAsync(SceneOfSecond, second));
        await host.HoldSetupAsync();
        return host;
    }
}
