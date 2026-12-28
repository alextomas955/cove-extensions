using System.Net;
using System.Text.Json.Nodes;
using WhisparrSync.Contracts;
using WhisparrSync.Options;
using WhisparrSync.Tests.TestSupport;

namespace WhisparrSync.Tests.Connection;

public sealed class WhisparrActivityRouteTests
{
    private static readonly DateTimeOffset LastImport = new(2026, 12, 14, 21, 5, 0, TimeSpan.Zero);

    private static readonly WhisparrPageLinks Pages = new(
        WhisparrDouble.Address + "/activity/queue",
        WhisparrDouble.Address + "/wanted/missing",
        WhisparrDouble.Address + "/calendar");

    // Whisparr's own queue badge counts the downloads that name no scene too.
    [Fact]
    public async Task TheQueueCountIsTheOneOfWhisparrsBadgeBesideTheLastImport()
    {
        await using var host = await WhisparrSyncHost.StartAsync();
        await StoreLastImportAsync(host);
        host.Whisparr.Queue.Add(new JsonObject { ["id"] = 1, ["movieId"] = 7 });
        host.Whisparr.Queue.Add(new JsonObject { ["id"] = 2 });
        host.Whisparr.Queue.Add(new JsonObject { ["id"] = 3 });

        Assert.Equal(new WhisparrActivityView(3, LastImport, Pages), await ReadAsync(host));
    }

    [Fact]
    public async Task WithNoConnectionNothingIsAskedAndTheLastImportIsStillStated()
    {
        await using var host = await WhisparrSyncHost.StartAsync(connected: false);
        await StoreLastImportAsync(host);

        Assert.Equal(new WhisparrActivityView(null, LastImport, null), await ReadAsync(host));
        Assert.Empty(host.Whisparr.Requests);
    }

    // The path of the address is Whisparr's URL base.
    [Fact]
    public async Task ThePagesAreLinkedOnTheWebAddressTheUserEntered()
    {
        await using var host = await WhisparrSyncHost.StartAsync();
        await host.StoreOptionsAsync(new WhisparrSyncOptions { WhisparrWebAddress = "https://media.example/whisparr/" });

        Assert.Equal(
            new WhisparrPageLinks(
                "https://media.example/whisparr/activity/queue",
                "https://media.example/whisparr/wanted/missing",
                "https://media.example/whisparr/calendar"),
            (await ReadAsync(host)).Pages);
    }

    // A count of zero states an empty queue.
    [Theory]
    [InlineData(0, "")]
    [InlineData(500, """{"totalCount":0}""")]
    [InlineData(200, "[]")]
    [InlineData(200, """{"count":0}""")]
    public async Task AReadThatGaveNoCountIsNotShownAsAnEmptyQueue(int status, string body)
    {
        await using var host = await WhisparrSyncHost.StartAsync();
        host.Whisparr.Answering = _ => status == 0
            ? WhisparrDouble.Lost()
            : WhisparrDouble.Json((HttpStatusCode)status, body);

        Assert.Equal(new WhisparrActivityView(null, null, Pages), await ReadAsync(host));
    }

    private static Task<WhisparrActivityView> ReadAsync(WhisparrSyncHost host)
        => host.GetAsync<WhisparrActivityView>("activity");

    private static Task StoreLastImportAsync(WhisparrSyncHost host)
        => host.StoreOptionsAsync(new WhisparrSyncOptions
        {
            Connection = new WhisparrSyncConnection { BackstopWatermarkUtc = LastImport, LastImportAtUtc = LastImport },
        });
}
