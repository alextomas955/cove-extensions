using System.Net;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging.Abstractions;
using WhisparrSync.Connection;
using WhisparrSync.Import;
using WhisparrSync.Options;
using WhisparrSync.Tests.TestSupport;
using WhisparrSync.Whisparr;

namespace WhisparrSync.Tests.Connection;

public sealed class CallbackRepairTests : IDisposable
{
    private const string ExtensionId = "com.alextomas955.whisparrsync";
    private const string Route = "/api/extensions/" + ExtensionId + "/callback";
    private const string Before = "http://172.18.0.7:5073";
    private const string After = "http://172.18.0.4:5073";

    private static readonly DateTimeOffset Now = new(2026, 6, 1, 12, 0, 0, TimeSpan.Zero);

    private static readonly IPAddress[] Machine = [IPAddress.Parse("172.18.0.4")];

    private readonly ExtensionTables _tables = new ExtensionTables()
        .Holding("http://whisparr:6969", TestWhisparrClient.ApiKey)
        .HoldingSecret("8d5d8d5d8d5d8d5d8d5d8d5d8d5d8d5d");

    private readonly OptionsStore _options = new(new FakeStore(), NullLogger.Instance);

    private readonly OptionsWriteGate _gate = new(NullLogger<OptionsWriteGate>.Instance);

    private readonly RegistrationGate _registrations = new();

    private static CancellationToken TestCt => TestContext.Current.CancellationToken;

    public void Dispose()
    {
        _registrations.Dispose();
        _gate.Dispose();
        _tables.Dispose();
    }

    [Fact]
    public async Task AWorkerThatStartsWithAnotherAddressMovesTheWebhookToIt()
    {
        var instance = Holding(Before, thenHolding: After);
        instance.NotificationTests[Before + Route] = null;
        instance.NotificationTests[After + Route] = RecordingWhisparrClient.Json(200, "");
        var repair = await StoringAsync(Before, instance);
        var clock = new ClockThatWakesAtOnce();
        await using var services = new ServiceCollection()
            .AddSingleton<TimeProvider>(clock)
            .AddSingleton(ImportCores.FollowingUp(
                new FollowUpScanCoalescer(clock, NullLogger<FollowUpScanCoalescer>.Instance)))
            .AddSingleton(RenamerHost.WithoutRenamer().Presence)
            .AddScoped(_ => repair)
            .BuildServiceProvider();
        using var stop = new CancellationTokenSource();

        var worker = WhisparrSyncFixture.Create().RunAsync(services, stop.Token);
        for (var waited = 0; waited < 200 && (await StoredHostAsync()) != After; waited++)
        {
            await Task.Delay(50, TestCt);
        }

        await stop.CancelAsync();
        await Assert.ThrowsAnyAsync<OperationCanceledException>(() => worker);
        var updated = Assert.Single(
            instance.IdAndBodyCalls, call => call.Verb == nameof(IWhisparrClient.UpdateNotificationAsync));
        Assert.Equal(7, updated.Id);
        Assert.Equal(After + Route, RecordingWhisparrClient.TestedUrlOf(updated.Body!));
        Assert.Equal(After, await StoredHostAsync());
    }

    // A published container port answers on an address of the Docker host, which Cove does not have.
    [Fact]
    public async Task AnAddressThatIsNotThisMachinesStaysWhereWhisparrReachesIt()
    {
        var instance = Holding(Before, thenHolding: Before);
        instance.NotificationTests[Before + Route] = RecordingWhisparrClient.Json(200, "");
        instance.NotificationTests[After + Route] = RecordingWhisparrClient.Json(200, "");

        Assert.True(await (await StoringAsync(Before, instance)).RunAsync(TestCt));

        Assert.Equal(Before, await StoredHostAsync());
    }

    [Fact]
    public async Task WhereWhisparrReachesNoAddressTheWebhookIsLeftAndAskedAboutAgain()
    {
        var instance = Holding(Before, thenHolding: Before);
        instance.NotificationTests[Before + Route] = null;
        instance.NotificationTests[After + Route] = null;

        Assert.False(await (await StoringAsync(Before, instance)).RunAsync(TestCt));

        Assert.DoesNotContain(nameof(IWhisparrClient.UpdateNotificationAsync), instance.Verbs);
        Assert.Equal(Before, await StoredHostAsync());
    }

    [Theory]
    [InlineData(After)]
    [InlineData("http://cove:5073")]
    [InlineData("https://203.0.113.9")]
    [InlineData("")]
    public async Task AnAddressThatCannotHaveGoneStaleIsNotAskedAbout(string stored)
    {
        var instance = Holding(Before, thenHolding: Before);

        Assert.False(await (await StoringAsync(stored, instance)).RunAsync(TestCt));

        Assert.Empty(instance.Verbs);
    }

    [Theory]
    [InlineData("[]")]
    [InlineData("""[{"id":7,"name":"Cove Whisparr Sync","fields":[{"name":"url","value":"http://cove:5073/api/extensions/com.alextomas955.whisparrsync/callback"}]}]""")]
    public async Task AWebhookRemovedOrReaddressedInWhisparrIsLeftAsItIs(string listed)
    {
        var instance = new RecordingWhisparrClient().Answering(
            nameof(IWhisparrClient.ListNotificationsAsync), RecordingWhisparrClient.Json(200, listed));

        Assert.False(await (await StoringAsync(Before, instance)).RunAsync(TestCt));

        Assert.Equal([nameof(IWhisparrClient.ListNotificationsAsync)], instance.Verbs);
    }

    // The list is read by the repair, by the registration, and after the write.
    private static RecordingWhisparrClient Holding(string host, string thenHolding)
        => new RecordingWhisparrClient()
            .Answering(
                nameof(IWhisparrClient.ReadNotificationSchemaAsync),
                RecordingWhisparrClient.Json(200, RegisteringInstance.Schema))
            .Answering(
                nameof(IWhisparrClient.ListNotificationsAsync),
                RecordingWhisparrClient.Json(200, RegisteringInstance.ListHolding(host + Route)),
                RecordingWhisparrClient.Json(200, RegisteringInstance.ListHolding(host + Route)),
                RecordingWhisparrClient.Json(200, RegisteringInstance.ListHolding(thenHolding + Route)))
            .Answering(
                nameof(IWhisparrClient.UpdateNotificationAsync), RecordingWhisparrClient.Json(202, "{}"));

    // The worker waits one period before its first wake, which is longer than a test may take.
    private sealed class ClockThatWakesAtOnce : TimeProvider
    {
        public override ITimer CreateTimer(
            TimerCallback callback, object? state, TimeSpan dueTime, TimeSpan period)
            => base.CreateTimer(callback, state, TimeSpan.FromMilliseconds(1), period);
    }

    private async Task<string> StoredHostAsync() => (await _options.LoadAsync(TestCt)).CallbackHost;

    private async Task<CallbackRepair> StoringAsync(string host, RecordingWhisparrClient instance)
    {
        await _options.SaveAsync(
            new WhisparrSyncOptions { CallbackHost = host, Connection = new WhisparrSyncConnection() }, TestCt);
        return new CallbackRepair(
            new CallbackAddressing(
                _options, _tables.Secrets, new HostLockdownPort(null), new FixedClock(Now)),
            new CallbackRegistering(
                _gate,
                _tables.Credentials,
                new NotificationPort(
                    TestWhisparrClient.SourceOf(instance), Route, NullLogger<NotificationPort>.Instance),
                _registrations,
                () => Machine),
            ExtensionId);
    }
}
