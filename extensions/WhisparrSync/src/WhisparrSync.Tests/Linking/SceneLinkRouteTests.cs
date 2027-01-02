using System.Net;
using System.Text.Json.Nodes;
using Cove.Core.Interfaces;
using WhisparrSync.Contracts;
using WhisparrSync.Tests.TestSupport;

namespace WhisparrSync.Tests.Linking;

public sealed class SceneLinkRouteTests
{
    private const string OneLinked = "1 file linked.";

    [Fact]
    public async Task WhisparrTakesTheFileWhereItIs()
    {
        await using var host = await ExampleLibrary.StartAsync(held: true);

        var ran = await PressAndRunAsync(host);

        Assert.Equal(JobStatus.Completed, Assert.Single(host.Jobs.GetAllJobs()).Status);
        Assert.Equal(OneLinked, Assert.Single(ran.Summaries));
        var scene = host.Whisparr.SceneRow(ExampleLibrary.OwnedScene);
        Assert.Equal(WhisparrDouble.RootFolder + "/owned", scene["path"]!.GetValue<string>());
        Assert.Equal(WhisparrDouble.RootFolder + "/owned/scene.mp4", scene["movieFile"]!["path"]!.GetValue<string>());
        Assert.DoesNotContain(host.Whisparr.Scenes, other => other != scene && other["hasFile"]!.GetValue<bool>());
    }

    [Fact]
    public async Task AFileThatMovedToAnotherLibraryFolderIsRecordedThere()
    {
        await using var host = await ExampleLibrary.StartAsync(held: true);
        var other = host.AddLibraryFolder("/data2");
        host.Whisparr.HoldsRootFolder("/data2");
        await host.AddFileAsync(other + "/held/film.mp4");
        await host.HoldSetupAsync();
        await PressAndRunAsync(host);
        Directory.CreateDirectory(other + "/studio");
        File.Move(host.LibraryFolder + "/owned/scene.mp4", other + "/studio/scene.mp4");
        await host.Library.ForgetFileAsync(host.LibraryFolder + "/owned/scene.mp4");
        await host.Library.FileAsync(
            other + "/studio/scene.mp4", videoId: 1, new FileInfo(other + "/studio/scene.mp4").Length);

        await PressAsync(host);

        Assert.Equal(OneLinked, Assert.Single((await host.RunJobsAsync()).Summaries));
        Assert.Equal("/data2/studio/scene.mp4", Assert.Single(host.Whisparr.SceneFiles)["path"]!.GetValue<string>());
        Assert.True(File.Exists(other + "/studio/scene.mp4"));
    }

    // Windows takes a library path in any case. The files keep the case they were found in.
    [Fact]
    public async Task AFileIsLinkedWhereTheLibraryPathIsInAnotherCase()
    {
        await using var host = await ExampleLibrary.StartAsync(held: true);
        host.SpellInCapitals(host.LibraryFolder);

        var ran = await PressAndRunAsync(host);

        Assert.Equal(OneLinked, Assert.Single(ran.Summaries));
        Assert.Single(host.Whisparr.SceneFiles);
    }

    [Fact]
    public async Task AFileInALibraryPathThatDiffersOnlyInCaseIsRecordedInItsOwn()
    {
        await using var host = await ExampleLibrary.StartAsync(held: true);
        host.Whisparr.HoldsRootFolder("/config/other");
        var other = host.AddCapitalsOf(host.LibraryFolder, "/config/other");
        await host.AddFileAsync(other + "/owned/second.mp4", videoId: 1);

        await PressAndRunAsync(host);

        Assert.Equal(
            "/config/other/owned/second.mp4", Assert.Single(host.Whisparr.SceneFiles)["path"]!.GetValue<string>());
    }

    [Fact]
    public async Task TheJobIsNamedForTheSceneAndRunsAlone()
    {
        await using var host = await ExampleLibrary.StartAsync(held: true);

        await PressAsync(host);

        var job = Assert.Single(host.Jobs.Enqueued);
        Assert.Equal(("[Whisparr Sync] Link my file: \"Scene 3\"", true), (job.Description, job.Exclusive));
    }

    // Link never adds a scene, so one that was left out of Whisparr stays out.
    [Fact]
    public async Task ASceneThatIsNotInWhisparrIsNotLinkedAndNotAdded()
    {
        await using var host = await ExampleLibrary.StartAsync(held: false);

        var ran = await PressAndRunAsync(host);

        Assert.Equal(
            "Some files were not linked, because Whisparr does not have their scenes.", Assert.Single(ran.Summaries));
        Assert.Equal(JobUnitOutcome.Failed, Assert.Single(ran.Units).Outcome);
        Assert.Empty(host.Whisparr.Writes);
    }

    // An unlocked source is not kept, so the job asks again after the setup check.
    [Fact]
    public async Task AJobThatCannotReadTheMetadataSourceLinksNothingAndSaysSo()
    {
        await using var host = await ExampleLibrary.StartAsync(held: true);
        host.Whisparr.MetadataSource["locked"] = false;
        await PressAsync(host);
        host.Whisparr.AnswersAfterTheChecks(
            sent => sent.Is(HttpMethod.Get, "config/metadatasource") ? WhisparrDouble.Lost() : null);

        await host.RunJobsAsync();

        var job = Assert.Single(host.Jobs.GetAllJobs());
        Assert.Equal(
            (JobStatus.Failed, "No files were linked. Cove could not read which metadata source Whisparr uses."),
            (job.Status, job.Error));
        Assert.Empty(host.Whisparr.Writes);
    }

    [Fact]
    public async Task AFolderWhisparrRefusesIsAFailureAndItsFileIsNotOffered()
    {
        await using var host = await ExampleLibrary.StartAsync(held: true);
        host.Whisparr.Answering = sent => sent.Method == HttpMethod.Put
            && sent.Route.StartsWith("movie/", StringComparison.Ordinal)
                ? WhisparrDouble.Json(HttpStatusCode.BadRequest, "[]")
                : null;

        var ran = await PressAndRunAsync(host);

        Assert.Equal(
            "0 files linked, 1 scene refused by Whisparr.",
            Assert.Single(ran.Summaries));
        Assert.Equal(JobUnitOutcome.Failed, Assert.Single(ran.Units).Outcome);
        Assert.Empty(host.Whisparr.SceneFiles);
    }

    [Fact]
    public async Task AJobThatIsCancelledSaysSo()
    {
        await using var host = await ExampleLibrary.StartAsync(held: true);
        await PressAsync(host);
        using var stopping = new CancellationTokenSource();
        host.Whisparr.Arriving = sent => sent.Method == HttpMethod.Put ? stopping.CancelAsync() : Task.CompletedTask;

        var ran = await host.RunJobsAsync(stopping);

        Assert.Equal("0 files linked, then cancelled.", Assert.Single(ran.Summaries));
        Assert.Equal(JobStatus.Cancelled, Assert.Single(host.Jobs.GetAllJobs()).Status);
    }

    // Cove knows the path in Whisparr, so the setup is ready.
    [Fact]
    public async Task ASceneInALibraryPathWithNoRootFolderIsAFailureThatNamesThePath()
    {
        await using var host = await ExampleLibrary.StartAsync(held: true);
        var other = host.AddLibraryFolder("/data2");
        var scene = await host.Library.SceneAsync(ExampleLibrary.OtherScene);
        await host.AddFileAsync(other + "/other/scene.mp4", scene);
        await host.PutAsync<JsonNode>("addressing/folder-mappings", new { coveRoot = other, instancePath = "/data2" });

        var ran = await PressAndRunAsync(host, scene);

        Assert.Equal(
            "Whisparr has no root folder for /data2. Add one in Whisparr's Settings → Media Management.",
            Assert.Single(ran.Summaries));
        Assert.Equal(JobUnitOutcome.Failed, Assert.Single(ran.Units).Outcome);
    }

    // The settings page asks for a path of a library path only once a job needed it.
    [Fact]
    public async Task ALibraryPathWhisparrDoesNotSeeIsRememberedForTheSettingsPage()
    {
        await using var host = await ExampleLibrary.StartAsync(held: true);
        var unseen = host.AddLibraryFolder("/not/a/root/folder");
        var scene = await host.Library.SceneAsync(ExampleLibrary.OtherScene);
        host.Whisparr.Holds(host.Whisparr.Knows(ExampleLibrary.OtherScene));
        await host.AddFileAsync(unseen + "/unseen/scene.mp4", scene);

        await PressAndRunAsync(host, scene);

        Assert.Equal(
            unseen, Assert.Single((await host.StoredOptionsAsync()).InstanceSettings.OutboundRefusals).Root);
        Assert.Empty(host.Whisparr.Writes);
    }

    [Fact]
    public async Task ASceneWithNoLinkToTheSourceIsRefusedAndStartsNoJob()
    {
        await using var host = await ExampleLibrary.StartAsync(held: true);
        var scene = await host.Library.SceneAsync();

        Assert.Equal(
            new SceneLinkEnqueued(null, RefusalKind.NoIdentityInThisNamespace), await PressAsync(host, scene));
        Assert.Empty(host.Jobs.Enqueued);
    }

    private static async Task<SceneLinkEnqueued> PressAsync(WhisparrSyncHost host, int scene = 1)
    {
        var said = await host.PostAsync<SceneLinkEnqueued>($"scene/{scene}/link-file");
        host.Whisparr.Forget();
        return said;
    }

    private static async Task<RecordingJobProgress> PressAndRunAsync(WhisparrSyncHost host, int scene = 1)
    {
        Assert.Equal(new SceneLinkEnqueued("job-1", RefusalKind.None), await PressAsync(host, scene));
        return await host.RunJobsAsync();
    }
}
