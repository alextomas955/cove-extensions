using WhisparrSync.Contracts;
using WhisparrSync.Options;
using WhisparrSync.Tests.TestSupport;
using WhisparrSync.Whisparr;

namespace WhisparrSync.Tests.Waiting;

// Which downloads count is in StuckDownloadRouteTests, beside the list.
public sealed class WaitingCountTests
{
    private const string Root = WhisparrDouble.RootFolder;

    // The stored numbers are of refusals and not of files, so they only say that there are more.
    [Theory]
    [InlineData(0, 3, 0, false)]
    [InlineData(1, 3, 0, true)]
    [InlineData(0, 3, 2, true)]
    [InlineData(4, 0, 0, true)]
    public async Task TheListedFilesAreCountedAndTheOthersOnlySaidToBeThere(
        int refusedAndNotListed, int listed, int recordsContained, bool hasUnlistedFiles)
    {
        await using var host = await WhisparrSyncHost.StartAsync();
        await StoreAsync(host, refusedAndNotListed, listed, recordsContained);

        Assert.Equal(new WaitingCount(0, listed, hasUnlistedFiles), await CountAsync(host));
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public async Task TheFilesAreCountedWhereWhisparrDoesNotAnswerOrIsNotConnected(bool connected)
    {
        await using var host = await WhisparrSyncHost.StartAsync(connected: connected);
        host.Whisparr.Unreachable = true;
        await StoreAsync(host, refusedAndNotListed: 0, listed: 2, recordsContained: 0);

        Assert.Equal(new WaitingCount(null, 2, false), await CountAsync(host));
    }

    [Fact]
    public async Task AQueueThatDoesNotAnswerInTimeLeavesTheCountOfTheFiles()
    {
        var clock = new WaitingClock();
        await using var host = await WhisparrSyncHost.StartAsync(clock: clock);
        await StoreAsync(host, refusedAndNotListed: 0, listed: 2, recordsContained: 0);
        var held = host.Whisparr.HoldBack(HttpMethod.Get, "queue");
        clock.OnWait = () => held.Asked;

        // The request for the queue ends by its own limit too, and that is too late.
        var count = await CountAsync(host).WaitAsync(
            WhisparrTransport.RequestTimeout / 2, TestContext.Current.CancellationToken);

        Assert.Equal(new WaitingCount(null, 2, false), count);
    }

    // With no file there is no number to hold back, and no count would read as nothing that waits.
    [Fact]
    public async Task ASlowQueueIsWaitedForWhereNoFileWaits()
    {
        var clock = new WaitingClock();
        await using var host = await WhisparrSyncHost.StartAsync(clock: clock);
        var held = host.Whisparr.HoldBack(HttpMethod.Get, "queue");

        var counting = CountAsync(host);
        await held.Asked;
        held.Release();

        Assert.Equal(new WaitingCount(0, 0, false), await counting);
    }

    [Fact]
    public async Task TheFilesDoNotWaitForAWhisparrThatTheSetupCheckCouldNotReach()
    {
        await using var host = await WhisparrSyncHost.StartAsync();
        await StoreAsync(host, refusedAndNotListed: 0, listed: 2, recordsContained: 0);
        host.Whisparr.Unreachable = true;
        await host.GetAsync<SetupCheckView>("setup");
        host.Whisparr.Forget();

        Assert.Equal(new WaitingCount(null, 2, false), await CountAsync(host));
        Assert.Empty(host.Whisparr.Requests);
    }

    private static Task<WaitingCount> CountAsync(WhisparrSyncHost host)
        => host.GetAsync<WaitingCount>("waiting/count");

    private static async Task StoreAsync(
        WhisparrSyncHost host, int refusedAndNotListed, int listed, int recordsContained)
    {
        var stored = await host.StoredOptionsAsync();
        await host.StoreOptionsAsync(stored with
        {
            RecordsContained = recordsContained,
            InstanceSettings = stored.InstanceSettings with
            {
                ImportRefusals =
                [
                    new()
                    {
                        Root = Root,
                        CountSinceLastSuccess = refusedAndNotListed + listed,
                        NewestPaths = [.. Enumerable.Range(0, listed).Select(one => new ImportRefusalEntry
                        {
                            Path = $"{Root}/{one}.mp4",
                            Cause = ImportRefusalCause.NotFoundUnderAnyRoot,
                        })],
                    },
                ],
            },
        });
    }
}
