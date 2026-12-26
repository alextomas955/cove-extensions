using System.Net;
using Cove.Core.Interfaces;
using WhisparrSync.Contracts;
using WhisparrSync.Tests.TestSupport;

namespace WhisparrSync.Tests.Monitoring;

// Which of several reasons a refused press names. The reader fixes the one that is named, so the first
// one that stands in the way has to be it.
public sealed class RefusalPrecedenceTests
{
    // In the order they stand in the way of a studio Whisparr does not hold yet.
    private static readonly MonitorRefusalKind[] InOrder =
    [
        MonitorRefusalKind.MetadataSourceNotRead,
        MonitorRefusalKind.NoIdentityInThisNamespace,
        MonitorRefusalKind.AnswerTooLargeToRead,
        MonitorRefusalKind.NoQualityProfile,
        MonitorRefusalKind.NoRootFolder,
        MonitorRefusalKind.NoAgreedRootForThisEntity,
        MonitorRefusalKind.InstanceRefused,
        MonitorRefusalKind.InstanceDidNotReportTheChange,
    ];

    public static TheoryData<MonitorRefusalKind> Reasons => new(InOrder);

    // Each case holds its own reason and every one behind it.
    [Theory]
    [MemberData(nameof(Reasons))]
    public async Task ThePressNamesTheFirstReasonThatStandsInTheWay(MonitorRefusalKind first)
    {
        await using var host = await ExampleLibrary.StartAsync(held: false);
        host.Whisparr.MetadataSource["locked"] = false;
        await host.HoldSetupAsync();
        var studio = await StudioHoldingAsync(host, InOrder[Array.IndexOf(InOrder, first)..]);

        Assert.Equal(first, (await host.PressEntityAsync("monitor", coveId: studio)).Refusal);
        Assert.Equal(
            first is MonitorRefusalKind.InstanceRefused or MonitorRefusalKind.InstanceDidNotReportTheChange,
            host.Whisparr.Writes.Count > 0);
    }

    [Fact]
    public async Task WithNoSavedConnectionThatIsWhatTheReadOfAStudioWithNoLinkSays()
    {
        await using var host = await WhisparrSyncHost.StartAsync(connected: false);
        var studio = await host.Library.StudioAsync();

        Assert.Equal(MonitorRefusalKind.NotConfigured, (await host.ReadEntityAsync(coveId: studio)).Refusal);
        Assert.Empty(host.Whisparr.Requests);
    }

    private static async Task<int> StudioHoldingAsync(WhisparrSyncHost host, MonitorRefusalKind[] reasons)
    {
        var studio = await host.Library.StudioAsync(
            reasons.Contains(MonitorRefusalKind.NoIdentityInThisNamespace) ? null : ExampleLibrary.OtherScene);
        if (reasons.Contains(MonitorRefusalKind.NoQualityProfile))
        {
            host.Whisparr.QualityProfiles.Clear();
        }

        if (reasons.Contains(MonitorRefusalKind.NoRootFolder))
        {
            host.Whisparr.RootFolders.Clear();
        }

        // A library folder that Whisparr does not see.
        if (reasons.Contains(MonitorRefusalKind.NoAgreedRootForThisEntity))
        {
            host.Configuration.CovePaths.Add(new CovePath { Path = "/unseen" });
            await host.Library.FileAsync("/unseen/scene.mp4", await host.Library.SceneAsync(studioId: studio), 41);
        }

        host.Whisparr.Answering = sent => sent.ToString() switch
        {
            "GET config/metadatasource" when reasons.Contains(MonitorRefusalKind.MetadataSourceNotRead)
                => WhisparrDouble.Json(HttpStatusCode.OK, """{"sceneMetadataSource":"somewhereElse"}"""),
            "GET studio/" + ExampleLibrary.OtherScene when reasons.Contains(MonitorRefusalKind.AnswerTooLargeToRead)
                => WhisparrDouble.TooLong(),
            "GET studio/" + ExampleLibrary.OtherScene when host.Whisparr.Writes.Count > 0
                => new HttpResponseMessage(HttpStatusCode.NotFound),
            "POST studio" when reasons.Contains(MonitorRefusalKind.InstanceRefused)
                => new HttpResponseMessage(HttpStatusCode.InternalServerError),
            _ => null,
        };
        return studio;
    }
}
