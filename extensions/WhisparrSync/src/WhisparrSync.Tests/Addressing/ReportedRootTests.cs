using System.Net;
using System.Text.Json.Nodes;
using WhisparrSync.Addressing;
using WhisparrSync.Contracts;
using WhisparrSync.Tests.TestSupport;

namespace WhisparrSync.Tests.Addressing;

// Whisparr's root folders, which an import looks its file up under. Whisparr sends one delivery for each
// file, so they are asked for once and kept for a while.
public sealed class ReportedRootTests
{
    private const string Root = WhisparrDouble.RootFolder;

    private const string OtherAddress = "http://whisparr-second:6969";

    private const string OtherKey = "2a4a2a4a2a4a2a4a2a4a2a4a2a4a2a4a";

    private static readonly DateTimeOffset Now = new(2026, 12, 12, 9, 30, 0, TimeSpan.Zero);

    // A Whisparr that has none is asked no more often than one that has some.
    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public async Task TheRootFoldersAreAskedForOnceUntilTheyAreFiveMinutesOld(bool any)
    {
        await using var host = await StartAsync();
        if (!any)
        {
            host.Whisparr.RootFolders.Clear();
        }

        await DeliverAsync(host, 3);
        Assert.Single(Asked(host));

        host.Clock.Advance(ReportedRootCache.Lifetime);
        await DeliverAsync(host, 1);
        Assert.Equal(2, Asked(host).Count);
    }

    // Each request that finds nobody waits out its time limit while Whisparr waits for an answer. A
    // Whisparr that answers with an error is not asked for each file either.
    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public async Task ARootFolderReadThatFailsIsNotRepeatedForHalfAMinute(bool answers)
    {
        await using var host = await StartAsync();
        host.Whisparr.LosesTheConnectionOn(HttpMethod.Get, "rootfolder");
        if (answers)
        {
            host.Whisparr.Answering = sent => sent.Is(HttpMethod.Get, "rootfolder")
                ? WhisparrDouble.Json(HttpStatusCode.InternalServerError, "{}")
                : null;
        }


        await DeliverAsync(host, 1);
        var once = Asked(host).Count;
        await DeliverAsync(host, 3);
        Assert.Equal(once, Asked(host).Count);

        host.Clock.Advance(ReportedRootCache.NothingToReadLifetime);
        host.Whisparr.Answering = null;
        await DeliverAsync(host, 1);
        Assert.Equal(once + 1, Asked(host).Count);
        Assert.Single(host.Scans.Imported);
    }

    // The folders of one Whisparr say nothing about another's, and its key is not the other's either.
    [Fact]
    public async Task AnotherWhisparrIsAskedForItsOwnRootFoldersWithItsOwnKey()
    {
        await using var host = await StartAsync();
        await DeliverAsync(host, 1);
        host.Whisparr.Answering = sent => sent.Address.Host == "whisparr-second" && sent.Is(HttpMethod.Get, "rootfolder")
            ? WhisparrDouble.Json(HttpStatusCode.OK, """[{"path":"/second"}]""")
            : null;
        await SaveAsync(host, OtherAddress, "replace", OtherKey);

        await DeliverAsync(host, 1);

        var asked = Asked(host);
        Assert.Equal(
            [(new Uri(WhisparrDouble.Address).Host, WhisparrDouble.ApiKey), ("whisparr-second", OtherKey)],
            asked.Select(sent => (sent.Address.Host, sent.ApiKey)));
        Assert.Equal([ImportRefusalCause.OutsideWhisparrRootFolders], (await host.RefusedAsync()).Select(refused => refused.Cause));
    }

    [Fact]
    public async Task WithoutAKeyNothingIsAskedAndTheFirstDeliveryAfterItIsSetIsImported()
    {
        await using var host = await StartAsync();
        await SaveAsync(host, WhisparrDouble.Address, "clear");
        host.Whisparr.Forget();
        await DeliverAsync(host, 3);
        Assert.Empty(host.Whisparr.Requests);

        await SaveAsync(host, WhisparrDouble.Address, "replace", WhisparrDouble.ApiKey);
        await DeliverAsync(host, 1);

        Assert.Single(host.Scans.Imported);
    }

    private static async Task<WhisparrSyncHost> StartAsync()
    {
        var host = await WhisparrSyncHost.StartSetUpAsync(new MovableClock(Now));

        // The setup asked for them too.
        host.Clock.Advance(ReportedRootCache.Lifetime);
        host.Whisparr.Forget();
        return host;
    }

    // Each one for a file of its own.
    private static async Task DeliverAsync(WhisparrSyncHost host, int files)
    {
        for (var file = 0; file < files; file++)
        {
            var id = Guid.NewGuid().ToString();
            JsonObject delivery = host.Whisparr.Downloads(id, $"{Root}/arrived/{id}.mp4", Now);
            await host.DeliverTakenAsync(delivery);
        }
    }

    private static List<SentRequest> Asked(WhisparrSyncHost host)
        => [.. host.Whisparr.Requests.Where(sent => sent.Is(HttpMethod.Get, "rootfolder"))];

    private static Task<WhisparrSyncSettingsSaveResult> SaveAsync(
        WhisparrSyncHost host, string address, string keyWrite, string? apiKey = null)
        => host.PutAsync<WhisparrSyncSettingsSaveResult>(
            "settings", new { connection = new { address, keyWrite, apiKey } });
}
