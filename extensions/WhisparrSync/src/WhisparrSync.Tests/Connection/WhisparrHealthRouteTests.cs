using System.Net;
using System.Text.Json.Nodes;
using Cove.Core.Auth;
using WhisparrSync.Contracts;
using WhisparrSync.Tests.TestSupport;

namespace WhisparrSync.Tests.Connection;

public sealed class WhisparrHealthRouteTests
{
    // An ok row is a check that passed.
    [Fact]
    public async Task EachProblemWhisparrReportsIsListedWithItsLevelAndWikiPage()
    {
        const string wiki = "https://wiki.servarr.com/whisparr/system#indexers-are-unavailable-due-to-failures";
        await using var host = await WhisparrSyncHost.StartAsync();
        Report(host, "IndexerStatusCheck", "warning", "Indexers unavailable due to failures: Example", wiki);
        Report(host, "DownloadClientCheck", "error", "Unable to communicate with SABnzbd.", "");
        Report(host, "UpdateCheck", "notice", "A new version is available", null);
        Report(host, "RootFolderCheck", "ok", "Every root folder was found.", null);

        var view = await ReadAsync(host);

        Assert.Equal(HealthReadOutcome.Read, view.Outcome);
        Assert.Equal(
            [
                new(WhisparrHealthLevel.Warning, "Indexers unavailable due to failures: Example", wiki),
                new(WhisparrHealthLevel.Error, "Unable to communicate with SABnzbd.", null),
                new(WhisparrHealthLevel.Notice, "A new version is available", null),
            ],
            view.Messages);
    }

    // Whisparr can make the part of the address after # out of its own text.
    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public async Task WhisparrsWordsAreOnlyForAnAccountThatMayReadFiles(bool mayReadFiles)
    {
        const string wiki = "https://wiki.servarr.com/whisparr/system#missing-root-folder-media-x";
        await using var host = await WhisparrSyncHost.StartAsync();
        host.Caller = WhisparrSyncHost.CallerHolding(
            mayReadFiles ? [Permissions.VideosRead, Permissions.FilesRead] : [Permissions.VideosRead]);
        Report(host, "RootFolderCheck", "error", "Missing root folder: /media/x", wiki);

        var message = Assert.Single((await ReadAsync(host)).Messages);

        Assert.Equal(WhisparrHealthLevel.Error, message.Level);
        Assert.Equal(
            mayReadFiles ? ("Missing root folder: /media/x", wiki) : (null, null),
            (message.Message, message.WikiUrl));
    }

    [Fact]
    public async Task WithNoConnectionNothingIsAsked()
    {
        await using var host = await WhisparrSyncHost.StartAsync(connected: false);

        Assert.Equal(HealthReadOutcome.NoInstanceConnected, (await ReadAsync(host)).Outcome);
        Assert.Empty(host.Whisparr.Requests);
    }

    // An empty list states that Whisparr found no problem.
    [Theory]
    [InlineData(0, "")]
    [InlineData(500, "[]")]
    [InlineData(200, "{}")]
    public async Task AReadThatGaveNoListIsNotShownAsAHealthyWhisparr(int status, string body)
    {
        await using var host = await WhisparrSyncHost.StartAsync();
        Assert.Equal(HealthReadOutcome.Read, (await ReadAsync(host)).Outcome);
        host.Whisparr.Answering = _ => status == 0
            ? WhisparrDouble.Lost()
            : WhisparrDouble.Json((HttpStatusCode)status, body);

        var view = await ReadAsync(host);

        Assert.Equal(HealthReadOutcome.DidNotReachWhisparr, view.Outcome);
        Assert.Empty(view.Messages);
    }

    private static Task<WhisparrHealthView> ReadAsync(WhisparrSyncHost host)
        => host.GetAsync<WhisparrHealthView>("whisparr-health");

    private static void Report(WhisparrSyncHost host, string source, string type, string message, string? wikiUrl)
        => host.Whisparr.Health.Add(new JsonObject
        {
            ["id"] = host.Whisparr.Health.Count + 1,
            ["source"] = source,
            ["type"] = type,
            ["message"] = message,
            ["wikiUrl"] = wikiUrl,
        });
}
