using System.Globalization;
using System.Text.Json.Nodes;
using Cove.Core.Interfaces;
using Microsoft.Extensions.DependencyInjection;
using WhisparrSync.Renaming;
using WhisparrSync.Tests.TestSupport;
using WhisparrSync.Whisparr;

namespace WhisparrSync.Tests.Renaming;

// Driven through the job the worker enqueues. The library root is spelled the same in Cove and on the
// instance.
public sealed class DownloadLinkRunTests
{
    private const string CoveRoot = "/config/library";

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
        Assert.Equal(
            2,
            host.Client.Acting
                .Where(call => call.Verb == nameof(RecordingWhisparrClient.AttachOwnedFilesAsync))
                .SelectMany(call => call.Body!.AsArray())
                .OfType<JsonObject>()
                .Count());
        Assert.Equal(FileNames(downloads), await ScannedAsync(host, downloads));
    }

    // Renamer names a file from the details, so an update before them renames nothing.
    [Fact]
    public async Task RenamerIsToldOfALinkedSceneWithDetailsWhereNoOtherUpdateWasRaised()
    {
        await using var host = await DownloadedAsync(HoldingTheDownload);
        var downloads = await SeedDownloadsAsync(host);
        var bare = await host.SeedSceneWithNoDetailsAsync(MonitorHost.StoredEndpoint, BareSceneId);
        await host.SeedSceneFileAsync(bare, CoveRoot + "/vixen");
        await host.ShareTheLibraryMountAsync();

        Enqueue(host, [
            downloads[0],
            downloads[1] with { TellRenamer = false },
            new DownloadToLink(bare, BareSceneId, 100 + bare, TellRenamer: true),
        ]);
        await host.Jobs.RunLastAsync(new RecordingJobProgress(), TestCt);

        Assert.Equal(3, host.TreeLinks.Links.Count);
        Assert.Equal([downloads[0].VideoId], host.UpdatesPublished);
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

    private static void Enqueue(MonitorHost host, IReadOnlyList<DownloadToLink> downloads)
        => host.Extension.EnqueueDownloadLink(
            host.Services.GetRequiredService<IServiceScopeFactory>(), downloads);

    private static async Task<IReadOnlyList<DownloadToLink>> SeedDownloadsAsync(MonitorHost host)
    {
        var downloads = new List<DownloadToLink>();
        foreach (var sceneId in SceneIds)
        {
            var coveId = await host.SeedSceneUnderIdentifiedStudioAsync(
                MonitorHost.StoredEndpoint, sceneId);
            await host.SeedSceneFileAsync(coveId, CoveRoot + "/vixen");
            downloads.Add(new DownloadToLink(coveId, sceneId, 100 + coveId, TellRenamer: true));
        }

        await host.ShareTheLibraryMountAsync();
        return downloads;
    }

    private static IEnumerable<string> FileNames(IEnumerable<DownloadToLink> downloads)
        => downloads.Select(download => NameOf(download.FileId));

    private static async Task<IReadOnlyList<string>> ScannedAsync(
        MonitorHost host, IReadOnlyList<DownloadToLink> downloads)
    {
        var library = new RecordingLibrary(reached: true, [CoveRoot]);
        foreach (var download in downloads)
        {
            library.FilePaths[download.FileId] = NameOf(download.FileId);
        }

        await host.FollowUpScan.FlushAsync(library, TestCt);
        return Assert.Single(library.Scans);
    }

    private static string NameOf(int fileId)
        => "file " + fileId.ToString(CultureInfo.InvariantCulture);

    private static async Task<MonitorHost> DownloadedAsync(string held)
    {
        var host = await MonitorHost.CreateAsync(
            libraryConfig: new CoveConfiguration { CovePaths = [new CovePath { Path = CoveRoot }] });
        host.Client
            .AnsweringThatScenesAreHeldElsewhere()
            .Answering(
                nameof(IWhisparrClient.ReadSceneByRemoteIdAsync), RecordingWhisparrClient.Json(200, held));
        return host;
    }
}
