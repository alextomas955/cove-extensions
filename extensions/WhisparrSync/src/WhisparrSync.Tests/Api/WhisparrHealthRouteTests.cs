using System.Net.Http.Json;
using WhisparrSync.Contracts;
using WhisparrSync.Tests.TestSupport;
using WhisparrSync.Whisparr;

namespace WhisparrSync.Tests.Api;

public sealed class WhisparrHealthRouteTests
{
    private static CancellationToken TestCt => TestContext.Current.CancellationToken;

    private static async Task<WhisparrHealthView> ReadAsync(MonitorHost host)
        => (await host.Http.GetFromJsonAsync<WhisparrHealthView>(
            host.RouteUnder("/whisparr-health"), TestCt))!;

    // The rows carry the members the instance's health resource serialises. An ok row is a check
    // that passed, and a row without a wiki page names none.
    [Fact]
    public async Task EachProblemTheInstanceReportsIsListedWithItsLevelAndWikiPage()
    {
        await using var host = await MonitorHost.CreateAsync();
        host.Client.Answering(
            nameof(IWhisparrClient.ReadHealthAsync),
            RecordingWhisparrClient.Json(200, """
                [{"id":0,"source":"IndexerStatusCheck","type":"warning","message":"Indexers unavailable due to failures: Example","wikiUrl":"https://wiki.servarr.com/whisparr/system#indexers-are-unavailable-due-to-failures"},
                 {"id":0,"source":"DownloadClientCheck","type":"error","message":"Unable to communicate with SABnzbd.","wikiUrl":""},
                 {"id":0,"source":"UpdateCheck","type":"notice","message":"A new version is available","wikiUrl":null},
                 {"id":0,"source":"RootFolderCheck","type":"ok","message":"","wikiUrl":null}]
                """));

        var view = await ReadAsync(host);

        Assert.Equal(HealthReadOutcome.Read, view.Outcome);
        Assert.Equal(
            [
                new WhisparrHealthMessage(
                    WhisparrHealthLevel.Warning,
                    "Indexers unavailable due to failures: Example",
                    "https://wiki.servarr.com/whisparr/system#indexers-are-unavailable-due-to-failures"),
                new WhisparrHealthMessage(
                    WhisparrHealthLevel.Error, "Unable to communicate with SABnzbd.", null),
                new WhisparrHealthMessage(
                    WhisparrHealthLevel.Notice, "A new version is available", null),
            ],
            view.Messages);
    }

    [Fact]
    public async Task NoConnectedInstanceAsksNothing()
    {
        await using var host = await MonitorHost.CreateAsync(apiKey: null);

        var view = await ReadAsync(host);

        Assert.Equal(HealthReadOutcome.NoInstanceConnected, view.Outcome);
        Assert.DoesNotContain(nameof(IWhisparrClient.ReadHealthAsync), host.Client.Verbs);
    }

    // An empty list states that the instance reports no problem, which an answer that did not
    // arrive never said.
    [Theory]
    [InlineData(true, 200, "[]")]
    [InlineData(false, 500, "[]")]
    [InlineData(false, 200, "{}")]
    public async Task AReadThatProducedNoListIsNotReportedAsAHealthyInstance(
        bool unreachable, int status, string body)
    {
        await using var host = await MonitorHost.CreateAsync();
        host.Client.Answering(
            nameof(IWhisparrClient.ReadHealthAsync), RecordingWhisparrClient.Json(status, body));
        if (unreachable)
        {
            host.Client.Unreachable.Add(nameof(IWhisparrClient.ReadHealthAsync));
        }

        var view = await ReadAsync(host);

        Assert.Equal(HealthReadOutcome.DidNotReachWhisparr, view.Outcome);
        Assert.Empty(view.Messages);
    }
}
