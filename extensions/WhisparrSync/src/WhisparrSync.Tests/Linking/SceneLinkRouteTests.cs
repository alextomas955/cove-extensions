using System.Net;
using System.Text.Json.Nodes;
using Cove.Core.Interfaces;
using WhisparrSync.Contracts;
using WhisparrSync.Tests.TestSupport;

namespace WhisparrSync.Tests.Linking;

public sealed class SceneLinkRouteTests
{
    [Fact]
    public async Task TheFileIsLinkedInAFolderOfItsOwnAndWhisparrTakesItThere()
    {
        await using var host = await ExampleLibrary.StartAsync(held: true);

        var ran = await PressAndRunAsync(host);

        Assert.Equal(JobStatus.Completed, Assert.Single(host.Jobs.GetAllJobs()).Status);
        Assert.Equal("1 folder created, 1 file linked, 1 imported by Whisparr.", Assert.Single(ran.Summaries));
        var library = host.LibraryFolder;
        var link = Assert.Single(WhisparrSyncHost.LinksIn(library));
        Assert.True(WhisparrSyncHost.IsOneFile(library + "/owned/scene.mp4", link));
        var scene = host.Whisparr.SceneRow(ExampleLibrary.OwnedScene);
        var inWhisparr = WhisparrDouble.RootFolder + link[library.Length..];
        Assert.Equal(inWhisparr[..inWhisparr.LastIndexOf('/')], scene["path"]!.GetValue<string>());
        Assert.Equal(inWhisparr, scene["movieFile"]!["path"]!.GetValue<string>());
        Assert.DoesNotContain(host.Whisparr.Scenes, other => other != scene && other["hasFile"]!.GetValue<bool>());
    }

    // Both library folders are on one drive, so the file is still the one the first link names.
    [Fact]
    public async Task AFileThatMovedToAnotherLibraryFolderIsLinkedThereAlone()
    {
        await using var host = await ExampleLibrary.StartAsync(held: true);
        var other = host.AddLibraryFolder("/data2");
        host.Whisparr.HoldsRootFolder("/data2");
        await host.AddFileAsync(other + "/other/film.mp4");
        await PressAndRunAsync(host);
        var library = host.LibraryFolder;
        var old = Assert.Single(WhisparrSyncHost.LinksIn(library));
        File.Move(library + "/owned/scene.mp4", other + "/scene.mp4");
        await host.Library.ForgetFileAsync(library + "/owned/scene.mp4");
        await host.Library.FileAsync(other + "/scene.mp4", videoId: 1, size: 1);

        using (WhisparrSyncHost.KeptFromRemoval(old))
        {
            await PressAsync(host);
            Assert.EndsWith(
                "1 imported by Whisparr, 1 waiting for a later job.",
                Assert.Single((await host.RunJobsAsync()).Summaries),
                StringComparison.Ordinal);
        }

        await PressAsync(host);
        var ran = await host.RunJobsAsync();

        Assert.EndsWith("1 imported by Whisparr, 1 link removed.", Assert.Single(ran.Summaries), StringComparison.Ordinal);
        Assert.Empty(WhisparrSyncHost.LinksIn(library));
        Assert.True(WhisparrSyncHost.IsOneFile(other + "/scene.mp4", Assert.Single(WhisparrSyncHost.LinksIn(other))));
    }

    [Fact]
    public async Task AnOldLinkCoveCannotReadIsSaidToWait()
    {
        await using var host = await ExampleLibrary.StartAsync(held: true);
        var other = host.AddLibraryFolder("/data2");
        host.Whisparr.HoldsRootFolder("/data2");
        await host.AddFileAsync(other + "/other/film.mp4");
        await PressAndRunAsync(host);
        var library = host.LibraryFolder;
        WhisparrSyncHost.PutALinkCoveCannotRead(
            Path.GetDirectoryName(Assert.Single(WhisparrSyncHost.LinksIn(library)))!);
        File.Move(library + "/owned/scene.mp4", other + "/scene.mp4");
        await host.Library.ForgetFileAsync(library + "/owned/scene.mp4");
        await host.Library.FileAsync(other + "/scene.mp4", videoId: 1, size: 1);

        await PressAsync(host);

        Assert.EndsWith(
            "1 imported by Whisparr, 1 link removed, 1 waiting for a later job.",
            Assert.Single((await host.RunJobsAsync()).Summaries),
            StringComparison.Ordinal);
    }

    // Windows takes a library path in any case. The files keep the case they were found in.
    [Fact]
    public async Task AFileIsLinkedWhereTheLibraryPathIsInAnotherCase()
    {
        await using var host = await ExampleLibrary.StartAsync(held: true);
        var spelled = host.SpellInCapitals(host.LibraryFolder);

        var ran = await PressAndRunAsync(host);

        Assert.Equal("1 folder created, 1 file linked, 1 imported by Whisparr.", Assert.Single(ran.Summaries));
        Assert.Single(WhisparrSyncHost.LinksIn(spelled));
    }

    // The other folder can be on another drive.
    [Fact]
    public async Task AFileInALibraryPathThatDiffersOnlyInCaseIsNotLinkedHere()
    {
        await using var host = await ExampleLibrary.StartAsync(held: true);
        var library = host.LibraryFolder;
        var other = host.AddCapitalsOf(library, "/config/other");
        await host.AddFileAsync(other + "/owned/second.mp4", videoId: 1);

        await PressAndRunAsync(host);

        Assert.Single(WhisparrSyncHost.LinksIn(library).Concat(WhisparrSyncHost.LinksIn(other)));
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
        Assert.Empty(WhisparrSyncHost.LinksIn(host.LibraryFolder));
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
            (
                JobStatus.Failed,
                "No files were linked. Cove could not reach Whisparr. Check that Whisparr is running."),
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
            "1 folder created, 1 file linked, 0 imported by Whisparr, 1 scene refused by Whisparr.",
            Assert.Single(ran.Summaries));
        Assert.Equal(JobUnitOutcome.Failed, Assert.Single(ran.Units).Outcome);
        Assert.Empty(host.Whisparr.SceneFiles);
    }

    // The link stands, so the user is told of it.
    [Fact]
    public async Task AJobThatIsCancelledAfterTheLinkSaysWhatItMade()
    {
        await using var host = await ExampleLibrary.StartAsync(held: true);
        await PressAsync(host);
        using var stopping = new CancellationTokenSource();
        host.Whisparr.Arriving = sent => sent.Method == HttpMethod.Put ? stopping.CancelAsync() : Task.CompletedTask;

        var ran = await host.RunJobsAsync(stopping);

        Assert.Equal(
            "1 folder created, 1 file linked, 0 imported by Whisparr, then cancelled.", Assert.Single(ran.Summaries));
        Assert.Equal(JobStatus.Cancelled, Assert.Single(host.Jobs.GetAllJobs()).Status);
        Assert.Single(WhisparrSyncHost.LinksIn(host.LibraryFolder));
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

    private static void AssertNothingWasDone(WhisparrSyncHost host)
    {
        Assert.Empty(WhisparrSyncHost.LinksIn(host.LibraryFolder));
        Assert.Empty(host.Whisparr.Writes);
    }
}
