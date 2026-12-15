using System.Net.Http.Json;
using WhisparrSync.Contracts;
using WhisparrSync.Options;
using WhisparrSync.Tests.TestSupport;
using WhisparrSync.Whisparr;

namespace WhisparrSync.Tests.Api;

public sealed class WhisparrActivityRouteTests
{
    private static CancellationToken TestCt => TestContext.Current.CancellationToken;

    private static readonly DateTimeOffset LastImport = new(2026, 12, 14, 21, 5, 0, TimeSpan.Zero);

    private static async Task<WhisparrActivityView> ReadAsync(MonitorHost host)
        => (await host.Http.GetFromJsonAsync<WhisparrActivityView>(
            host.RouteUnder("/activity"), TestCt))!;

    private static async Task StoreLastImportAsync(MonitorHost host)
    {
        var stored = await host.Options.LoadAsync(TestCt);
        await host.Options.SaveAsync(
            stored with
            {
                Connection = (stored.Connection ?? new WhisparrSyncConnection()) with
                {
                    LastImportAtUtc = LastImport,
                },
            },
            TestCt);
    }

    // The body is the instance's queue status resource. Its total counts the downloads that name no
    // scene, as the instance's own queue badge does by default.
    [Fact]
    public async Task TheQueueCountIsTheOneTheInstanceBadgeShowsBesideTheLastImport()
    {
        await using var host = await MonitorHost.CreateAsync();
        await StoreLastImportAsync(host);
        host.Client.Answering(
            nameof(IWhisparrClient.ReadQueueStatusAsync),
            RecordingWhisparrClient.Json(200, """
                {"id":0,"totalCount":5,"count":3,"unknownCount":2,"errors":false,"warnings":true,"unknownErrors":false,"unknownWarnings":false}
                """));

        var view = await ReadAsync(host);

        Assert.Equal(new WhisparrActivityView(5, LastImport), view);
    }

    [Fact]
    public async Task NoConnectedInstanceAsksNothingAndStillStatesTheLastImport()
    {
        await using var host = await MonitorHost.CreateAsync(apiKey: null);
        await StoreLastImportAsync(host);

        var view = await ReadAsync(host);

        Assert.Equal(new WhisparrActivityView(null, LastImport), view);
        Assert.DoesNotContain(nameof(IWhisparrClient.ReadQueueStatusAsync), host.Client.Verbs);
    }

    // A count of zero states an empty queue, which an answer that did not arrive never said.
    [Theory]
    [InlineData(true, 200, """{"totalCount":0}""")]
    [InlineData(false, 500, """{"totalCount":0}""")]
    [InlineData(false, 200, "[]")]
    [InlineData(false, 200, """{"count":0}""")]
    public async Task AReadThatProducedNoCountIsNotReportedAsAnEmptyQueue(
        bool unreachable, int status, string body)
    {
        await using var host = await MonitorHost.CreateAsync();
        host.Client.Answering(
            nameof(IWhisparrClient.ReadQueueStatusAsync), RecordingWhisparrClient.Json(status, body));
        if (unreachable)
        {
            host.Client.Unreachable.Add(nameof(IWhisparrClient.ReadQueueStatusAsync));
        }

        var view = await ReadAsync(host);

        Assert.Equal(new WhisparrActivityView(null, null), view);
    }
}
