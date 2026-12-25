using System.Globalization;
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
        var followUp = new RenamerFollowUp(RenamerHost.WithRenamer().Presence, started.Add);

        for (var video = 1; video <= RenamerFollowUp.BatchCeiling + 1; video++)
        {
            followUp.NoteToLink(new DownloadToLink(
                video, video.ToString(CultureInfo.InvariantCulture), video));
        }

        followUp.StartLinking();
        followUp.StartLinking();

        Assert.Equal([RenamerFollowUp.BatchCeiling, 1], started.Select(batch => batch.Count));
    }
}
