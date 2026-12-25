using System.Globalization;
using Cove.Plugins;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using WhisparrSync.Import;
using WhisparrSync.Renaming;
using WhisparrSync.Tests.TestSupport;

namespace WhisparrSync.Tests.Renaming;

public sealed class RenamerFollowUpTests
{
    // One job for a batch, and a batch never larger than one job may link.
    [Fact]
    public void ABurstStartsOneJobForEachFullBatchAndOneForTheRest()
    {
        var started = new List<IReadOnlyList<DownloadToLink>>();
        var followUp = new RenamerFollowUp(RenamerHost.WithRenamer().Presence, started.Add, _ => Task.CompletedTask);

        for (var video = 1; video <= RenamerFollowUp.BatchCeiling + 1; video++)
        {
            followUp.NoteToLink(new DownloadToLink(
                video, video.ToString(CultureInfo.InvariantCulture), video, TellRenamer: true));
        }

        followUp.StartLinking();
        followUp.StartLinking();

        Assert.Equal([RenamerFollowUp.BatchCeiling, 1], started.Select(batch => batch.Count));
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
}
