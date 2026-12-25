using System.Globalization;
using Cove.Core.Events;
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
        var followUp = new RenamerFollowUp(RenamerHost.WithRenamer().Presence, started.Add, _ => { });

        for (var video = 1; video <= RenamerFollowUp.BatchCeiling + 1; video++)
        {
            followUp.NoteToLink(new DownloadToLink(
                video, video.ToString(CultureInfo.InvariantCulture), video, TellRenamer: true));
        }

        followUp.StartLinking();
        followUp.StartLinking();

        Assert.Equal([RenamerFollowUp.BatchCeiling, 1], started.Select(batch => batch.Count));
    }

    // Resolved from the container the extension composes, over Cove's own event bus.
    [Fact]
    public void AnUpdateIsRaisedAsCovesOwnEventForTheVideo()
    {
        var bus = new EventBus();
        var raised = new List<EntityEvent>();
        using var subscribed = bus.Subscribe<EntityEvent>(raised.Add);
        var services = new ServiceCollection().AddLogging().AddSingleton<IEventBus>(bus);
        WhisparrSyncFixture.Create().ConfigureServices(
            services,
            new ExtensionContext
            {
                Configuration = new ConfigurationBuilder().Build(),
                DataDirectory = string.Empty,
                CoveVersion = string.Empty,
            });
        using var provider = services.BuildServiceProvider();

        provider.GetRequiredService<ImportFollowUp>().Renamer.PublishUpdated(7);

        Assert.Equal(new EntityEvent(EventType.VideoUpdated, "Video", 7), Assert.Single(raised));
    }
}
