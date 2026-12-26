using System.Globalization;
using Cove.Core.Interfaces;
using Microsoft.Extensions.DependencyInjection;
using WhisparrSync.Import;
using WhisparrSync.Linking;
using WhisparrSync.Renaming;
using WhisparrSync.Tests.TestSupport;
using WhisparrSync.Whisparr;

namespace WhisparrSync.Tests.Renaming;

// Driven through the job the worker enqueues. The library root is spelled the same in Cove and on the
// instance.
public sealed class DownloadLinkRunTests
{
    private const string CoveRoot = "/config/library";

    // On another volume, and read first of the two where a scene has a file under each.
    private const string OlderRoot = "/archive/library";

    private static readonly string[] SceneIds =
        ["023bacff-8d1d-4f27-bac5-bdaf833f5616", "7c1b0f7e-1f0c-4c55-9a53-0a4f1f5f0a11"];

    private const string BareSceneId = "c0a4d6a1-5b0e-4a5e-8d1b-2d3f0c9b7e42";

    // The file Whisparr has just imported, under the library's own name.
    private const string HoldingTheDownload =
        """
        [{"id":31,"monitored":true,"hasFile":true,"path":"/config/library/vixen",
          "movieFile":{"id":9,"relativePath":"Scene.mp4","path":"/config/library/vixen/Scene.mp4"}}]
        """;

    private static CancellationToken TestCt => TestContext.Current.CancellationToken;

    [Fact]
    public async Task OneJobGivesEachDownloadItsNameInTheTreeAndThenNotesItForTheScan()
    {
        await using var host = await DownloadedAsync(HoldingTheDownload);
        var downloads = await SeedDownloadsAsync(host);

        Enqueue(host, downloads);

        var job = Assert.Single(host.Jobs.Enqueued);
        Assert.Equal("[Whisparr Sync] Link new downloads", job.Description);
        Assert.True(job.Exclusive);

        await host.Jobs.RunLastAsync(new RecordingJobProgress(), TestCt);

        Assert.Empty(host.Client.UnexpectedCalls);
        Assert.Equal(2, host.TreeLinks.Links.Count);
        Assert.Equal(2, AttachedPaths(host).Count());
        Assert.Equal(FileNames(downloads), await ScannedAsync(host, downloads));
    }

    // Renamer names a file from the details, so an update before them renames nothing.
    [Fact]
    public async Task RenamerIsToldOfALinkedSceneWithDetailsWhereNoOtherUpdateWasRaised()
    {
        await using var host = await DownloadedAsync(HoldingTheDownload);
        var downloads = await SeedDownloadsAsync(host);
        var bare = await host.SeedSceneWithNoDetailsAsync(MonitorHost.StoredEndpoint, BareSceneId);
        var withoutDetails = await SeedDownloadAsync(host, bare, BareSceneId);
        await host.ShareTheLibraryMountAsync();

        Enqueue(host, [
            downloads[0],
            downloads[1] with { TellRenamer = false },
            withoutDetails,
        ]);
        await host.Jobs.RunLastAsync(new RecordingJobProgress(), TestCt);

        Assert.Equal(3, host.TreeLinks.Links.Count);
        Assert.Equal([downloads[0].VideoId], host.UpdatesPublished);
    }

    // The scan reads the files' names when it starts. As many downloads as one job takes are as many
    // files as start a scan on their own.
    [Fact]
    public async Task AFullBatchIsScannedOnlyAfterEveryRenameHasFinished()
    {
        await using var host = await DownloadedAsync(HoldingTheDownload);
        var downloads = await SeedDownloadsAsync(host, RenamerFollowUp.BatchCeiling);
        var early = LibraryHolding(downloads);
        host.Renaming = () => host.FollowUpScan.FlushAsync(early, TestCt);

        Enqueue(host, downloads);
        await host.Jobs.RunLastAsync(new RecordingJobProgress(), TestCt);

        Assert.Equal(RenamerFollowUp.BatchCeiling, host.UpdatesPublished.Count);
        Assert.Empty(early.Scans);
        Assert.Equal(FileNames(downloads), await ScannedAsync(host, downloads));
    }

    // Whisparr is reached for nothing while a setup check fails. The files need their previews before
    // the check passes, and their links after it.
    [Fact]
    public async Task WhereASetupCheckFailsAtTheStartOfTheJobTheDownloadsAreScannedAndLinkedByALaterJob()
    {
        await using var host = await DownloadedAsync(HoldingTheDownload);
        var downloads = await SeedDownloadsAsync(host);
        host.Setup = MonitorHost.NotReady;
        var progress = new RecordingJobProgress();

        Enqueue(host, downloads);
        await host.Jobs.RunLastAsync(progress, TestCt);

        Assert.Equal(JobUnitOutcome.Failed, Assert.Single(progress.Units).Outcome);
        Assert.Empty(host.Client.Acting);
        Assert.Empty(host.TreeLinks.Links);
        Assert.Equal(FileNames(downloads), await ScannedAsync(host, downloads));
        Assert.True(RenamerIn(host).WaitsForSetup);

        host.Setup = MonitorHost.Ready;
        Enqueue(host);
        await host.Jobs.RunLastAsync(new RecordingJobProgress(), TestCt);

        Assert.Equal(2, host.TreeLinks.Links.Count);
        Assert.Equal(downloads.Select(download => download.VideoId), host.UpdatesPublished);
        Assert.False(RenamerIn(host).AnyToLink);
    }

    // Several requests in a row with no answer end the run before it reaches the last downloads.
    [Theory]
    [InlineData(2, null)]
    [InlineData(5, typeof(WhisparrStoppedAnsweringException))]
    public async Task DownloadsWhisparrGaveNoAnswerAboutAreLinkedByALaterJob(int count, Type? failure)
    {
        await using var host = await DownloadedAsync(HoldingTheDownload);
        var downloads = await SeedDownloadsAsync(host, count);
        host.Client.Unreachable.Add(nameof(IWhisparrClient.ReadSceneByRemoteIdAsync));

        Enqueue(host, downloads);
        var thrown = await Record.ExceptionAsync(
            () => host.Jobs.RunLastAsync(new RecordingJobProgress(), TestCt));

        Assert.Equal(failure, thrown?.GetType());
        Assert.Empty(host.UpdatesPublished);
        Assert.True(RenamerIn(host).WaitsForSetup);

        host.Client.Unreachable.Clear();
        Enqueue(host);
        await host.Jobs.RunLastAsync(new RecordingJobProgress(), TestCt);

        Assert.Equal(count, host.TreeLinks.Links.Count);
        Assert.Equal(downloads.Select(download => download.VideoId), host.UpdatesPublished);
        Assert.False(RenamerIn(host).AnyToLink);
    }

    [Fact]
    public async Task ADownloadWhisparrNeverAnswersAboutIsGivenUp()
    {
        await using var host = await DownloadedAsync(HoldingTheDownload);
        var downloads = await SeedDownloadsAsync(host, 1);
        host.Client.Unreachable.Add(nameof(IWhisparrClient.ReadSceneByRemoteIdAsync));
        Enqueue(host, downloads);

        for (var job = 1; job <= RenamerFollowUp.UnansweredCeiling; job++)
        {
            Assert.True(RenamerIn(host).AnyToLink);
            await host.Jobs.RunLastAsync(new RecordingJobProgress(), TestCt);
            Enqueue(host);
        }

        Assert.False(RenamerIn(host).AnyToLink);
        Assert.False(RenamerIn(host).WaitsForSetup);
    }

    // Whisparr holds no entry for the scenes, so nothing is linked. Whisparr would lose a file Renamer
    // renames now. The files still need previews.
    [Fact]
    public async Task ADownloadThatCouldNotBeLinkedIsNotedForTheScanAndNotToldToRenamer()
    {
        await using var host = await DownloadedAsync("[]");
        var downloads = await SeedDownloadsAsync(host);

        Enqueue(host, downloads);
        await host.Jobs.RunLastAsync(new RecordingJobProgress(), TestCt);

        Assert.Empty(host.TreeLinks.Links);
        Assert.Empty(host.UpdatesPublished);
        Assert.Equal(FileNames(downloads), await ScannedAsync(host, downloads));
    }

    // Whisparr records one file for a scene, the one it was given last. An older file of the scene given
    // to it in place of the download leaves the download under the library's own name.
    [Theory]
    [InlineData(CoveRoot)]
    [InlineData(OlderRoot)]
    public async Task OnlyTheDownloadIsGivenToWhisparrWhereTheSceneAlsoHasAnOlderFile(string olderRoot)
    {
        await using var host = await DownloadedAsync(HoldingTheDownload);
        var coveId = await host.SeedSceneUnderIdentifiedStudioAsync(
            MonitorHost.StoredEndpoint, SceneIds[0]);
        await host.SeedSceneFileAsync(coveId, olderRoot + "/older");
        var path = await host.SeedSceneFileAsync(coveId, CoveRoot + "/vixen");
        await host.ShareTheLibraryMountAsync();

        Enqueue(host, [
            new DownloadToLink(coveId, SceneIds[0], await host.FileIdAtAsync(path), TellRenamer: true)]);
        await host.Jobs.RunLastAsync(new RecordingJobProgress(), TestCt);

        Assert.Empty(host.Client.UnexpectedCalls);
        var (link, file) = Assert.Single(host.TreeLinks.Links);
        Assert.Equal(path, file);
        Assert.StartsWith(TreeOf(SceneIds[0]), link, StringComparison.Ordinal);
        Assert.Equal(link, Assert.Single(AttachedPaths(host)));
        Assert.Equal([coveId], host.UpdatesPublished);
    }

    // An earlier run linked the older file too.
    [Fact]
    public async Task AnOlderFileLinkedBeforeIsNotGivenToWhisparrAgain()
    {
        await using var host = await DownloadedAsync(HoldingTheDownload);
        var (download, link) = await SeedLinkedAsync(host);
        var older = await host.SeedSceneFileAsync(download.VideoId, CoveRoot + "/vixen");
        LinkInTheTree(host, older);

        Enqueue(host, [download]);
        await host.Jobs.RunLastAsync(new RecordingJobProgress(), TestCt);

        Assert.Equal(2, host.TreeLinks.Links.Count);
        Assert.Equal(link, Assert.Single(AttachedPaths(host)));
    }

    // The link is made before Whisparr is asked to use its folder, so it is on disk where Whisparr
    // refused, and Whisparr still records the library's own name.
    [Fact]
    public async Task ALinkOnDiskThatWhisparrDidNotTakeDoesNotLetRenamerRenameTheFile()
    {
        await using var host = await DownloadedAsync(HoldingTheDownload);
        var (download, _) = await SeedLinkedAsync(host);
        host.Client.Answering(
            nameof(IWhisparrClient.MoveEntityFolderAsync), RecordingWhisparrClient.Json(400, "{}"));

        Enqueue(host, [download]);
        await host.Jobs.RunLastAsync(new RecordingJobProgress(), TestCt);

        Assert.Empty(AttachedPaths(host));
        Assert.Empty(host.UpdatesPublished);
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public async Task RenamerIsToldWithNothingSentOnlyWhereWhisparrAlreadyRecordsTheDownloadsLink(
        bool recordsTheDownload)
    {
        await using var host = await DownloadedAsync(HoldingTheDownload);
        var (download, link) = await SeedLinkedAsync(host);
        var other = LinkInTheTree(
            host, await host.SeedSceneFileAsync(download.VideoId, CoveRoot + "/vixen"));
        host.Client.Answering(
            nameof(IWhisparrClient.ReadSceneByRemoteIdAsync),
            RecordingWhisparrClient.Json(200, HoldingInTheTree(recordsTheDownload ? link : other)));

        Enqueue(host, [download]);
        await host.Jobs.RunLastAsync(new RecordingJobProgress(), TestCt);

        Assert.Empty(AttachedPaths(host));
        Assert.Equal(recordsTheDownload ? [download.VideoId] : [], host.UpdatesPublished);
    }

    private static string TreeOf(string sceneId) => CoveRoot + "/.wsync/" + sceneId + "/";

    private static string HoldingInTheTree(string link)
    {
        var name = link[(link.LastIndexOf('/') + 1)..];
        return $$"""
            [{"id":31,"monitored":true,"hasFile":true,"path":"{{TreeOf(SceneIds[0]).TrimEnd('/')}}",
              "movieFile":{"id":9,"relativePath":"{{name}}","path":"{{link}}"} }]
            """;
    }

    private static IEnumerable<string> AttachedPaths(MonitorHost host)
        => host.Client.Acting
            .Where(call => call.Verb == nameof(RecordingWhisparrClient.AttachOwnedFilesAsync))
            .SelectMany(call => call.Body!.AsArray())
            .Select(entry => entry!["path"]!.GetValue<string>());

    private static async Task<(DownloadToLink Download, string Link)> SeedLinkedAsync(MonitorHost host)
    {
        var coveId = await host.SeedSceneUnderIdentifiedStudioAsync(
            MonitorHost.StoredEndpoint, SceneIds[0]);
        var path = await host.SeedSceneFileAsync(coveId, CoveRoot + "/vixen");
        await host.ShareTheLibraryMountAsync();
        return (
            new DownloadToLink(coveId, SceneIds[0], await host.FileIdAtAsync(path), TellRenamer: true),
            LinkInTheTree(host, path));
    }

    private static string LinkInTheTree(MonitorHost host, string path)
    {
        var link = TreePathGuard.LinkPathIn(
            TreeOf(SceneIds[0]).TrimEnd('/'), host.TreeLinks.Identify(path)!.Identity, path)!;
        Assert.Equal(LinkOutcome.Linked, host.TreeLinks.Link(path, link));
        return link;
    }

    private static async Task<DownloadToLink> SeedDownloadAsync(
        MonitorHost host, int coveId, string sceneId)
    {
        var path = await host.SeedSceneFileAsync(coveId, CoveRoot + "/vixen");
        return new DownloadToLink(
            coveId, sceneId, await host.FileIdAtAsync(path), TellRenamer: true);
    }

    private static void Enqueue(MonitorHost host, IReadOnlyList<DownloadToLink> downloads)
    {
        foreach (var download in downloads)
        {
            RenamerIn(host).NoteToLink(download);
        }

        Enqueue(host);
    }

    private static void Enqueue(MonitorHost host)
        => host.Extension.EnqueueDownloadLink(host.Services.GetRequiredService<IServiceScopeFactory>());

    private static RenamerFollowUp RenamerIn(MonitorHost host)
        => host.Services.GetRequiredService<ImportFollowUp>().Renamer;

    private static async Task<IReadOnlyList<DownloadToLink>> SeedDownloadsAsync(MonitorHost host)
    {
        var downloads = new List<DownloadToLink>();
        foreach (var sceneId in SceneIds)
        {
            var coveId = await host.SeedSceneUnderIdentifiedStudioAsync(
                MonitorHost.StoredEndpoint, sceneId);
            downloads.Add(await SeedDownloadAsync(host, coveId, sceneId));
        }

        await host.ShareTheLibraryMountAsync();
        return downloads;
    }

    private static async Task<IReadOnlyList<DownloadToLink>> SeedDownloadsAsync(
        MonitorHost host, int count)
    {
        string[] sceneIds = [.. Enumerable.Range(1, count).Select(_ => Guid.NewGuid().ToString())];
        var files = await host.SeedScenesWithAFileAsync(CoveRoot + "/vixen", sceneIds);
        await host.ShareTheLibraryMountAsync();
        return
        [
            .. files.Zip(sceneIds, (file, sceneId) =>
                new DownloadToLink(file.VideoId!.Value, sceneId, file.Id, TellRenamer: true)),
        ];
    }

    private static IEnumerable<string> FileNames(IEnumerable<DownloadToLink> downloads)
        => downloads.Select(download => NameOf(download.FileId));

    private static async Task<IReadOnlyList<string>> ScannedAsync(
        MonitorHost host, IReadOnlyList<DownloadToLink> downloads)
    {
        var library = LibraryHolding(downloads);
        await host.FollowUpScan.FlushAsync(library, TestCt);
        return Assert.Single(library.Scans);
    }

    private static RecordingLibrary LibraryHolding(IReadOnlyList<DownloadToLink> downloads)
    {
        var library = new RecordingLibrary(reached: true, [CoveRoot]);
        foreach (var download in downloads)
        {
            library.FilePaths[download.FileId] = NameOf(download.FileId);
        }

        return library;
    }

    private static string NameOf(int fileId)
        => "file " + fileId.ToString(CultureInfo.InvariantCulture);

    private static async Task<MonitorHost> DownloadedAsync(string held)
    {
        var host = await MonitorHost.CreateAsync(
            libraryConfig: new CoveConfiguration { CovePaths = [new CovePath { Path = CoveRoot }, new CovePath { Path = OlderRoot }] });
        host.Client
            .AnsweringThatScenesAreHeldElsewhere()
            .Answering(
                nameof(IWhisparrClient.ReadSceneByRemoteIdAsync), RecordingWhisparrClient.Json(200, held));
        return host;
    }
}
