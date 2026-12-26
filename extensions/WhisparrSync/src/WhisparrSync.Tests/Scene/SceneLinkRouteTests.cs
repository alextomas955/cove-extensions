using System.Net;
using System.Text.Json.Nodes;
using Cove.Core.Interfaces;
using WhisparrSync.Contracts;
using WhisparrSync.Tests.TestSupport;

namespace WhisparrSync.Tests.Scene;

// Link my file on the scene's own tab: a link to the file in a folder of the scene's own, which
// Whisparr's entry then points at.
public sealed class SceneLinkRouteTests
{
    [Fact]
    public async Task TheFileIsLinkedInAFolderOfItsOwnAndWhisparrTakesItThere()
    {
        await using var host = await ExampleLibrary.StartAsync(held: true);

        var ran = await PressAndRunAsync(host);

        Assert.Equal(JobStatus.Completed, Assert.Single(host.Jobs.GetAllJobs()).Status);
        Assert.Equal("1 folder created, 1 file linked, 1 imported by Whisparr.", Assert.Single(ran.Summaries));
        var library = LibraryOf(host);
        var link = Assert.Single(WhisparrSyncHost.LinksIn(library));
        Assert.True(WhisparrSyncHost.IsOneFile(library + "/owned/scene.mp4", link));
        var scene = OwnedIn(host);
        var inWhisparr = WhisparrDouble.RootFolder + link[library.Length..];
        Assert.Equal(inWhisparr[..inWhisparr.LastIndexOf('/')], scene["path"]!.GetValue<string>());
        Assert.Equal(inWhisparr, scene["movieFile"]!["path"]!.GetValue<string>());
        Assert.DoesNotContain(host.Whisparr.Scenes, other => other != scene && other["hasFile"]!.GetValue<bool>());
    }

    [Fact]
    public async Task TheJobIsNamedForTheSceneAndRunsAlone()
    {
        await using var host = await ExampleLibrary.StartAsync(held: true);

        await PressAsync(host);

        var job = Assert.Single(host.Jobs.Enqueued);
        Assert.Equal(("[Whisparr Sync] Link my file, Scene 3", true), (job.Description, job.Exclusive));
    }

    // Link never adds a scene, so one that was left out of Whisparr stays out.
    [Fact]
    public async Task ASceneThatIsNotInWhisparrIsNotLinkedAndNotAdded()
    {
        await using var host = await ExampleLibrary.StartAsync(held: false);

        var ran = await PressAndRunAsync(host);

        Assert.Equal(
            "Some files were not linked. Whisparr does not have their scenes.", Assert.Single(ran.Summaries));
        Assert.Equal(JobUnitOutcome.Failed, Assert.Single(ran.Units).Outcome);
        Assert.Empty(WhisparrSyncHost.LinksIn(LibraryOf(host)));
        Assert.Empty(host.Whisparr.Writes);
    }

    // The scene tab reads the status of the job, and nothing was linked.
    [Fact]
    public async Task AJobThatFindsTheSetupNoLongerReadyLinksNothingAndFails()
    {
        await using var host = await ExampleLibrary.StartAsync(held: true);
        await PressAsync(host);
        host.Whisparr.Notifications.Clear();

        var ran = await host.RunJobsAsync();

        var job = Assert.Single(host.Jobs.GetAllJobs());
        Assert.Equal(JobStatus.Failed, job.Status);
        Assert.StartsWith(
            "Nothing was changed. Whisparr Sync setup is not finished.", job.Error, StringComparison.Ordinal);
        Assert.Equal(job.Error, Assert.Single(ran.Summaries));
        Assert.Equal(JobUnitOutcome.Failed, Assert.Single(ran.Units).Outcome);
        AssertNothingWasDone(host);
    }

    // The source is read once for the setup and once for the job itself. An unlocked source is not
    // kept, so the job asks.
    [Fact]
    public async Task AJobThatCannotReadTheMetadataSourceLinksNothingAndSaysSo()
    {
        await using var host = await ExampleLibrary.StartAsync(held: true);
        host.Whisparr.MetadataSource["locked"] = false;
        await PressAsync(host);
        var asked = 0;
        host.Whisparr.Answering = sent => sent.Is(HttpMethod.Get, "config/metadatasource") && ++asked > 1
            ? throw new HttpRequestException("The connection was lost.")
            : null;

        await host.RunJobsAsync();

        var job = Assert.Single(host.Jobs.GetAllJobs());
        Assert.Equal(
            (JobStatus.Failed, "No files were linked. Cove could not read which metadata source Whisparr uses."),
            (job.Status, job.Error));
        AssertNothingWasDone(host);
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
            "1 folder created, 1 file linked, 0 imported by Whisparr, 1 folder refused.",
            Assert.Single(ran.Summaries));
        Assert.Equal(JobUnitOutcome.Failed, Assert.Single(ran.Units).Outcome);
        Assert.Empty(host.Whisparr.SceneFiles);
    }

    // Cove knows the path in Whisparr, so the setup is ready. The file gets its link and Whisparr
    // cannot take it.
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
            "1 folder created, 1 file linked, 0 imported by Whisparr. Whisparr has no root folder for /data2. "
                + "Add one in Whisparr's Settings → Media Management.",
            Assert.Single(ran.Summaries));
        Assert.Equal(JobUnitOutcome.Failed, Assert.Single(ran.Units).Outcome);
        Assert.Single(WhisparrSyncHost.LinksIn(other));
    }

    [Fact]
    public async Task ASceneWithNoLinkToTheSourceIsRefusedAndStartsNoJob()
    {
        await using var host = await ExampleLibrary.StartAsync(held: true);
        var scene = await host.Library.SceneAsync();

        Assert.Equal(
            new SceneLinkEnqueued(null, SceneRefusalKind.NoIdentityInThisNamespace), await PressAsync(host, scene));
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
        Assert.Equal(new SceneLinkEnqueued("job-1", SceneRefusalKind.None), await PressAsync(host, scene));
        return await host.RunJobsAsync();
    }

    private static string LibraryOf(WhisparrSyncHost host) => host.Configuration.CovePaths[0].Path;

    private static JsonObject OwnedIn(WhisparrSyncHost host)
        => host.Whisparr.Scenes.Single(row => row["foreignId"]!.GetValue<string>() == ExampleLibrary.OwnedScene);

    private static void AssertNothingWasDone(WhisparrSyncHost host)
    {
        Assert.Empty(WhisparrSyncHost.LinksIn(LibraryOf(host)));
        Assert.Empty(host.Whisparr.Writes);
    }
}
