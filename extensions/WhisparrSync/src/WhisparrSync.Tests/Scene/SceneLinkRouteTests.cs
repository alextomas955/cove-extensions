using System.Net;
using System.Net.Http.Json;
using System.Text.Json.Nodes;
using Cove.Core.Auth;
using Cove.Core.Interfaces;
using WhisparrSync.Contracts;
using WhisparrSync.Linking;
using WhisparrSync.Tests.TestSupport;
using WhisparrSync.Whisparr;

namespace WhisparrSync.Tests.Scene;

// Driven through the shipped registration. The library root is spelled the same in Cove and on
// the instance, so where the scene is placed is the tree's own doing.
public sealed class SceneLinkRouteTests
{
    private const string CoveRoot = "/config/library";

    private const string SceneId = "023bacff-8d1d-4f27-bac5-bdaf833f5616";

    private const string HeldWithNoFile =
        """[{"id":31,"monitored":true,"hasFile":false,"path":"/config/library/elsewhere"}]""";

    private static CancellationToken TestCt => TestContext.Current.CancellationToken;

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public async Task TheReadReportsAFileCoveHoldsThatWhisparrDoesNot(bool coveHoldsAFile)
    {
        await using var host = await LinkingHost();
        var coveId = await host.SeedSceneUnderIdentifiedStudioAsync(MonitorHost.StoredEndpoint, SceneId);
        if (coveHoldsAFile)
        {
            await host.SeedSceneFileAsync(coveId, CoveRoot + "/vixen");
        }

        var view = await host.SceneDetailAsync(coveId);

        Assert.Equal(SceneRefusalKind.None, view.Refusal);
        Assert.Equal(coveHoldsAFile, view.CoveFileNotInWhisparr);
    }

    [Fact]
    public async Task TheSceneEntryIsMovedIntoItsOwnFolderAndItsFileAttachedToThatEntry()
    {
        await using var host = await LinkingHost();
        var coveId = await host.SeedSceneUnderIdentifiedStudioAsync(MonitorHost.StoredEndpoint, SceneId);
        var file = await host.SeedSceneFileAsync(coveId, CoveRoot + "/vixen");

        var line = await RunAsync(host, coveId);

        Assert.Equal("1 folder created, 1 file linked, 1 imported by Whisparr.", line);
        var moved = Assert.Single(Calls(host, nameof(IWhisparrClient.MoveEntityFolderAsync)));
        Assert.Equal(31, moved.EntityId);
        Assert.Equal(FolderOf(SceneId), moved.EntityFolder);
        Assert.Equal([file], host.TreeLinks.Links.Values);
        var attached = Assert.Single(
            Calls(host, nameof(RecordingWhisparrClient.AttachOwnedFilesAsync))
                .SelectMany(call => call.Body!.AsArray())
                .OfType<JsonObject>());
        Assert.Equal(31, attached["movieId"]!.GetValue<int>());
    }

    [Fact]
    public async Task TheRunIsNamedForItsSceneInCovesJobList()
    {
        await using var host = await LinkingHost();
        var coveId = await host.SeedSceneUnderIdentifiedStudioAsync(
            MonitorHost.StoredEndpoint, SceneId, title: "Poolside Afternoon");

        await LinkAsync(host, coveId);

        Assert.Equal(
            "[Whisparr Sync] Link my file, Poolside Afternoon",
            Assert.Single(host.Jobs.Enqueued).Description);
    }

    // The run never adds an entry, so a scene left out of Whisparr stays out.
    [Fact]
    public async Task ASceneWhisparrHoldsNoEntryForIsLinkedNowhereAndTheRunSaysWhy()
    {
        await using var host = await LinkingHost();
        host.Client.Answering(
            nameof(IWhisparrClient.ReadSceneByRemoteIdAsync), RecordingWhisparrClient.Json(200, "[]"));
        var coveId = await host.SeedSceneUnderIdentifiedStudioAsync(MonitorHost.StoredEndpoint, SceneId);
        await host.SeedSceneFileAsync(coveId, CoveRoot + "/vixen");

        await LinkAsync(host, coveId);
        var progress = new RecordingJobProgress();
        await host.Jobs.RunLastAsync(progress, TestCt);

        Assert.Equal(
            "Some files were not linked. Whisparr does not have their scenes.",
            Assert.Single(progress.Summaries));
        Assert.Equal(JobUnitOutcome.Failed, Assert.Single(progress.Units).Outcome);
        Assert.Empty(host.TreeLinks.Links);
        Assert.DoesNotContain(
            host.Client.Verbs,
            verb => verb is nameof(IWhisparrClient.AddSceneAsync)
                or nameof(IWhisparrClient.MoveEntityFolderAsync)
                or nameof(RecordingWhisparrClient.AttachOwnedFilesAsync));
    }

    // The scene tab reads the status of the job, and nothing was linked.
    [Fact]
    public async Task ARunWhoseSetupIsIncompleteWhenItStartsIsRecordedAsFailedAndSaysWhy()
    {
        await using var host = await LinkingHost();
        var coveId = await host.SeedSceneUnderIdentifiedStudioAsync(MonitorHost.StoredEndpoint, SceneId);
        await host.SeedSceneFileAsync(coveId, CoveRoot + "/vixen");
        await LinkAsync(host, coveId);
        host.Client.Verbs.Clear();
        host.Setup = MonitorHost.NotReady;
        var progress = new RecordingJobProgress();

        var failure = await Assert.ThrowsAsync<InvalidOperationException>(
            () => host.Jobs.RunLastAsync(progress, TestCt));

        Assert.StartsWith(
            "Nothing was changed. Whisparr Sync setup is not finished.",
            failure.Message,
            StringComparison.Ordinal);
        Assert.Equal(failure.Message, Assert.Single(progress.Summaries));
        Assert.Equal(JobUnitOutcome.Failed, Assert.Single(progress.Units).Outcome);
        Assert.Empty(host.Client.Verbs);
    }

    [Fact]
    public async Task ARunThatCannotReadTheMetadataSourceSaysNoFilesWereLinked()
    {
        await using var host = await LinkingHost();
        host.Client.Answering(
            nameof(IWhisparrClient.ReadMetadataSourceAsync),
            RecordingWhisparrClient.Json(200, """{"sceneMetadataSource":"stashDb","locked":false}"""));
        var coveId = await host.SeedSceneUnderIdentifiedStudioAsync(MonitorHost.StoredEndpoint, SceneId);
        await LinkAsync(host, coveId);
        host.Client.Unreachable.Add(nameof(IWhisparrClient.ReadMetadataSourceAsync));

        var failure = await Assert.ThrowsAsync<InvalidOperationException>(
            () => host.Jobs.RunLastAsync(new RecordingJobProgress(), TestCt));

        Assert.Equal(
            "No files were linked. Cove could not read which metadata source Whisparr uses.",
            failure.Message);
    }

    [Fact]
    public async Task ARunWhoseFolderWhisparrRefusedReportsAFailure()
    {
        await using var host = await LinkingHost();
        host.Client.Answering(
            nameof(IWhisparrClient.MoveEntityFolderAsync), RecordingWhisparrClient.Json(400, "[]"));
        var coveId = await host.SeedSceneUnderIdentifiedStudioAsync(MonitorHost.StoredEndpoint, SceneId);
        await host.SeedSceneFileAsync(coveId, CoveRoot + "/vixen");
        await host.ShareTheLibraryMountAsync();
        await LinkAsync(host, coveId);
        var progress = new RecordingJobProgress();

        await host.Jobs.RunLastAsync(progress, TestCt);

        Assert.Equal(JobUnitOutcome.Failed, Assert.Single(progress.Units).Outcome);
        Assert.Equal(
            "1 folder created, 1 file linked, 0 imported by Whisparr, 1 folder refused.",
            Assert.Single(progress.Summaries));
    }

    // Cove knows the library path in Whisparr, so the setup is ready. The file gets its link and
    // Whisparr cannot take it.
    [Fact]
    public async Task ASceneInALibraryPathWithNoRootFolderReportsAFailureAndNamesThePath()
    {
        await using var host = await LinkingHost();
        host.Client.Answering(
            nameof(IWhisparrClient.ReadRootFoldersAsync),
            RecordingWhisparrClient.Json(200, """[{"id":1,"path":"/media","accessible":true}]"""));
        var coveId = await host.SeedSceneUnderIdentifiedStudioAsync(MonitorHost.StoredEndpoint, SceneId);
        await host.SeedSceneFileAsync(coveId, CoveRoot + "/vixen");
        await host.ShareTheLibraryMountAsync();
        Assert.Null((await host.SaveFolderMappingAsync(CoveRoot, CoveRoot)).Refusal);
        await LinkAsync(host, coveId);
        var progress = new RecordingJobProgress();

        await host.Jobs.RunLastAsync(progress, TestCt);

        Assert.Equal(
            "1 folder created, 1 file linked, 0 imported by Whisparr. Whisparr has no root folder for "
                + "/config/library. Add one in Whisparr's Settings → Media Management.",
            Assert.Single(progress.Summaries));
        Assert.Equal(JobUnitOutcome.Failed, Assert.Single(progress.Units).Outcome);
    }

    [Fact]
    public async Task ASceneCarryingNoIdentityIsRefusedAndStartsNoRun()
    {
        await using var host = await LinkingHost();
        var coveId = await host.SeedSceneUnderIdentifiedStudioAsync(null, null);

        var enqueued = await LinkAsync(host, coveId);

        Assert.Equal(SceneRefusalKind.NoIdentityInThisNamespace, enqueued.Refusal);
        Assert.Null(enqueued.JobId);
        Assert.Empty(host.Jobs.Enqueued);
    }

    [Fact]
    public async Task ACallerHoldingOnlyReadIsRefused()
    {
        await using var host = await MonitorHost.CreateAsync(
            FakePrincipalAccessor.WithPermissions(Permissions.VideosRead));

        var answered = await host.PostSceneAsync(1, "link-file");

        Assert.Equal(HttpStatusCode.Forbidden, answered.StatusCode);
        Assert.Empty(host.Client.Verbs);
        Assert.Empty(host.Jobs.Enqueued);
    }

    private static async Task<SceneLinkEnqueued> LinkAsync(MonitorHost host, int coveId)
    {
        var answered = await host.PostSceneAsync(coveId, "link-file");
        answered.EnsureSuccessStatusCode();
        return (await answered.Content.ReadFromJsonAsync<SceneLinkEnqueued>(TestCt))!;
    }

    private static async Task<string> RunAsync(MonitorHost host, int coveId)
    {
        await host.ShareTheLibraryMountAsync();

        var enqueued = await LinkAsync(host, coveId);
        Assert.NotNull(enqueued.JobId);

        var progress = new RecordingJobProgress();
        await host.Jobs.RunLastAsync(progress, TestCt);
        Assert.Empty(host.Client.UnexpectedCalls);

        return progress.Summaries[^1];
    }

    private static IEnumerable<ActingCall> Calls(MonitorHost host, string verb)
        => host.Client.Acting.Where(call => call.Verb == verb);

    private static string FolderOf(string remoteId)
        => TreePathGuard.EntityFolderIn(TreePathGuard.TreeRootUnder(CoveRoot)!, remoteId)!;

    private static async Task<MonitorHost> LinkingHost()
    {
        var host = await MonitorHost.CreateAsync(
            libraryConfig: new CoveConfiguration { CovePaths = [new CovePath { Path = CoveRoot }] });
        host.Client
            .AnsweringThatScenesAreHeldElsewhere()
            .Answering(
                nameof(IWhisparrClient.ReadSceneByRemoteIdAsync),
                RecordingWhisparrClient.Json(200, HeldWithNoFile));
        return host;
    }
}
