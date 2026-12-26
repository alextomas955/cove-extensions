using System.Net;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;
using WhisparrSync.Connection;
using WhisparrSync.Contracts;
using WhisparrSync.Tests.TestSupport;

namespace WhisparrSync.Tests.Connection;

// A container can come back from a restart with another address, and Whisparr goes on calling the old
// one. The worker has Whisparr try both.
public sealed class CallbackRepairTests
{
    private const string Before = "http://172.18.0.7:5073";

    private const string After = "http://172.18.0.4:5073";

    // Each pass reads Whisparr's history, and the webhook is seen to before it.
    private const int Passes = 3;

    private const string WebhookTest = "POST notification/test";

    [Fact]
    public async Task AWorkerThatStartsWithAnotherAddressMovesTheWebhookToIt()
    {
        await using var host = await StartAsync(Before, reached: [After]);

        await RunPassesAsync(host);

        Assert.Equal(After, await StoredHostAsync(host));
        Assert.Equal(After + host.Route("callback"), UrlHeldBy(host));
        Assert.Equal([WebhookTest, WebhookTest, "PUT notification/1"], host.Whisparr.Writes.Select(sent => sent.ToString()));
    }

    // A published container port answers on an address of the Docker host, which Cove does not have.
    // Once Whisparr has reached it, no later pass asks again.
    [Fact]
    public async Task AnAddressThatIsNotThisMachinesStaysWhereWhisparrReachesIt()
    {
        await using var host = await StartAsync(Before, reached: [Before, After]);

        await RunPassesAsync(host);

        Assert.Equal(Before, await StoredHostAsync(host));
        Assert.Equal(Before + host.Route("callback"), UrlHeldBy(host));
        Assert.Equal(2, TestsAskedOf(host));
    }

    [Fact]
    public async Task WhereWhisparrReachesNoAddressTheWebhookIsLeftAndAskedAboutAtEachPass()
    {
        await using var host = await StartAsync(Before, reached: []);

        await RunPassesAsync(host);

        Assert.Equal(Before, await StoredHostAsync(host));
        Assert.All(host.Whisparr.Writes, sent => Assert.Equal(WebhookTest, sent.ToString()));
        Assert.True(TestsAskedOf(host) >= 2 * Passes, $"{TestsAskedOf(host)} addresses were tried");
    }

    [Theory]
    [InlineData(After)]
    [InlineData("http://cove:5073")]
    [InlineData("https://203.0.113.9")]
    public async Task AnAddressThatCannotHaveGoneStaleIsNotAskedAbout(string stored)
    {
        await using var host = await StartAsync(stored, reached: []);

        await RunPassesAsync(host);

        Assert.Empty(host.Whisparr.Writes);
    }

    [Theory]
    [InlineData(null)]
    [InlineData("http://cove:5073")]
    public async Task AWebhookRemovedOrReaddressedInWhisparrIsLeftAsItIs(string? readdressed)
    {
        await using var host = await StartAsync(Before, reached: [Before, After]);
        if (readdressed is null)
        {
            host.Whisparr.Notifications.Clear();
        }
        else
        {
            host.Whisparr.Notifications[0]["fields"]![0]!["value"] = readdressed + host.Route("callback");
        }

        await RunPassesAsync(host);

        Assert.Empty(host.Whisparr.Writes);
    }

    // A webhook registered at an address, then a restart onto the machine that has the later one.
    private static async Task<WhisparrSyncHost> StartAsync(string registeredAt, string[] reached)
    {
        var host = await WhisparrSyncHost.StartAsync(
            clock: new AnHourAtEachWake(),
            alsoReplacing: services => services.Replace(
                ServiceDescriptor.Singleton<MachineAddressSource>(() => [IPAddress.Parse("172.18.0.4")])));
        await host.PostAsync<CallbackView>(
            "callback/register", new { callbackAddress = registeredAt + host.Route("callback") });
        host.Whisparr.Forget();
        host.Whisparr.Answering = sent => sent.ToString() == WebhookTest
            && !reached.Any(address => sent.Body!.Contains(address, StringComparison.Ordinal))
                ? WhisparrDouble.Json(HttpStatusCode.InternalServerError, """{"message":"Host is unreachable"}""")
                : null;
        return host;
    }

    private static async Task RunPassesAsync(WhisparrSyncHost host)
    {
        var asked = 0;
        await host.RunWorkerUntilAsync(sent => sent.Is(HttpMethod.Get, "history") && ++asked == Passes);
    }

    private static async Task<string> StoredHostAsync(WhisparrSyncHost host)
        => (await host.StoredOptionsAsync()).CallbackHost;

    private static string UrlHeldBy(WhisparrSyncHost host)
        => Assert.Single(host.Whisparr.Notifications)["fields"]![0]!["value"]!.GetValue<string>();

    private static int TestsAskedOf(WhisparrSyncHost host)
        => host.Whisparr.Requests.Count(sent => sent.ToString() == WebhookTest);

    // The worker waits between its wakes, and between its passes for longer than that.
    private sealed class AnHourAtEachWake : TimeProvider
    {
        private long _hours;

        public override DateTimeOffset GetUtcNow()
            => DateTimeOffset.UnixEpoch.AddHours(Interlocked.Read(ref _hours));

        public override ITimer CreateTimer(TimerCallback callback, object? state, TimeSpan dueTime, TimeSpan period)
            => System.CreateTimer(
                woken =>
                {
                    Interlocked.Increment(ref _hours);
                    callback(woken);
                },
                state, TimeSpan.Zero, TimeSpan.FromMilliseconds(1));
    }
}
