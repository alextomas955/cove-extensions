using System.Globalization;
using Cove.Plugins;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging.Abstractions;
using WhisparrSync.Import;
using WhisparrSync.Renaming;
using WhisparrSync.Tests.TestSupport;

namespace WhisparrSync.Tests.Renaming;

public sealed class RenamerFollowUpTests
{
    private readonly FollowUpScanCoalescer _scan =
        new(TimeProvider.System, NullLogger<FollowUpScanCoalescer>.Instance);

    private static CancellationToken TestCt => TestContext.Current.CancellationToken;

    [Fact]
    public void AJobTakesAtMostItsCeilingAndLeavesTheRestForTheNext()
    {
        var followUp = FollowUp();
        for (var video = 1; video <= RenamerFollowUp.BatchCeiling + 1; video++)
        {
            followUp.NoteToLink(Download(video, video));
        }

        Assert.Equal(RenamerFollowUp.BatchCeiling, followUp.Take().Count);
        Assert.True(followUp.AnyToLink);
        Assert.Single(followUp.Take());
        Assert.False(followUp.AnyToLink);
    }

    // Whisparr records the file it was given last. The backstop can read the earlier download's record
    // after the later one arrived.
    [Theory]
    [InlineData(1000, 1001)]
    [InlineData(1001, 1000)]
    public async Task OfTwoDownloadsOfOneVideoTheLaterIsLinkedAndTheOtherScanned(int first, int second)
    {
        var followUp = FollowUp();

        followUp.NoteToLink(Download(1, first));
        followUp.NoteToLink(Download(1, second) with { TellRenamer = false });

        Assert.Equal(Download(1, 1001), Assert.Single(followUp.Take()));
        Assert.Equal(["file 1000"], await ScannedAsync());
    }

    // Nothing says when the setup checks will pass, and the files need their previews before that.
    [Fact]
    public async Task DownloadsThatWaitForTheSetupAreScannedNowAndStayLeftToLink()
    {
        var followUp = FollowUp();
        followUp.NoteToLink(Download(1, 1000));

        followUp.WaitForSetup([Download(2, 1001)]);
        followUp.NoteToLink(Download(3, 1002));

        Assert.True(followUp.WaitsForSetup);
        Assert.Equal(["file 1000", "file 1001", "file 1002"], await ScannedAsync());
        followUp.SetupIsReady();
        Assert.False(followUp.WaitsForSetup);
        Assert.Equal([1, 2, 3], followUp.Take().Select(download => download.VideoId));
    }

    // Resolved from the container the extension composes, over Cove's own extension manager. The event
    // is the one Cove hands to every extension when a video is saved.
    [Fact]
    public async Task AnUpdateReachesRenamerAsCovesOwnEventAndCompletesOnceRenamerIsDone()
    {
        var asked = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        var renamer = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        var renamed = false;
        var cove = RenamerHost.WithRenamer();
        cove.Handling = async () =>
        {
            asked.SetResult();
            await renamer.Task;
            renamed = true;
        };
        var services = new ServiceCollection().AddLogging().AddSingleton(cove.Manager);
        WhisparrSyncFixture.Create().ConfigureServices(
            services,
            new ExtensionContext
            {
                Configuration = new ConfigurationBuilder().Build(),
                DataDirectory = string.Empty,
                CoveVersion = string.Empty,
            });
        using var provider = services.BuildServiceProvider();

        var raising = provider.GetRequiredService<ImportFollowUp>().Renamer.RaiseUpdatedAsync(7);

        await asked.Task;
        renamer.SetResult();
        await raising;

        Assert.True(renamed);
        Assert.Equal(new ExtensionEvent("video.updated", "video", 7), Assert.Single(cove.Events));
    }

    private RenamerFollowUp FollowUp()
        => new(RenamerHost.WithRenamer().Presence, _scan, _ => Task.CompletedTask);

    private static DownloadToLink Download(int videoId, int fileId)
        => new(videoId, videoId.ToString(CultureInfo.InvariantCulture), fileId, TellRenamer: true);

    private async Task<IEnumerable<string>> ScannedAsync()
    {
        var library = new RecordingLibrary(reached: true, ["/data"]);
        for (var file = 1000; file < 1003; file++)
        {
            library.FilePaths[file] = "file " + file.ToString(CultureInfo.InvariantCulture);
        }

        await _scan.FlushAsync(library, TestCt);
        return Assert.Single(library.Scans).Order(StringComparer.Ordinal);
    }
}
