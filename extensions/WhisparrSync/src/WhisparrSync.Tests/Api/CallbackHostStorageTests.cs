using Cove.Core.Auth;
using Microsoft.Extensions.Logging.Abstractions;
using WhisparrSync.Connection;
using WhisparrSync.Contracts;
using WhisparrSync.Options;
using WhisparrSync.Tests.TestSupport;
using WhisparrSync.Whisparr;
using static Cove.Extensions.Shared.Testing.HttpResultUnwrap;

namespace WhisparrSync.Tests.Api;

// An entered address is kept only once Whisparr holds it. Kept after Whisparr could not reach it, the
// Options row would name an address Whisparr does not deliver to.
public sealed class CallbackHostStorageTests : IDisposable
{
    private const string ExtensionId = "com.alextomas955.whisparrsync";
    private const string Route = "/api/extensions/" + ExtensionId + "/callback";
    private const string HeldHost = "http://cove:5073";
    private const string EditedHost = "http://no-such-host:5073";

    private static readonly DateTimeOffset Now = new(2026, 6, 1, 12, 0, 0, TimeSpan.Zero);

    private readonly ExtensionTables _tables = new();

    public void Dispose() => _tables.Dispose();

    private static CancellationToken TestCt => TestContext.Current.CancellationToken;

    [Fact]
    public async Task AnAddressWhisparrCouldNotReachKeepsTheHostWhisparrStillHolds()
    {
        var instance = DeclaringTheWebhook()
            .Answering(
                nameof(IWhisparrClient.ListNotificationsAsync),
                RecordingWhisparrClient.Json(200, RegisteringInstance.ListHolding(HeldHost + Route)));
        instance.NotificationTests[EditedHost + Route] = RecordingWhisparrClient.Json(
            500, """{"message":"Name or service not known (no-such-host:5073)"}""");

        var (view, stored) = await RegisterAsync(instance);

        Assert.Equal(
            [new UnreachedAddress(EditedHost, "Name or service not known (no-such-host:5073)")],
            view.Unreached);
        Assert.Equal(HeldHost, stored.CallbackHost);
        Assert.Equal(HeldHost + Route, view.RegisteredAddress);
    }

    [Fact]
    public async Task AnAcceptedRegistrationStoresTheEditedHost()
    {
        var instance = DeclaringTheWebhook()
            .Answering(
                nameof(IWhisparrClient.ListNotificationsAsync),
                RecordingWhisparrClient.Json(200, RegisteringInstance.ListHolding(HeldHost + Route)),
                RecordingWhisparrClient.Json(200, RegisteringInstance.ListHolding(EditedHost + Route)))
            .Answering(
                nameof(IWhisparrClient.UpdateNotificationAsync),
                RecordingWhisparrClient.Json(202, "{}"))
            .Reaching(EditedHost + Route);

        var (view, stored) = await RegisterAsync(instance);

        Assert.Null(view.Refusal);
        Assert.Equal(EditedHost, stored.CallbackHost);
        Assert.Equal(EditedHost + Route, view.RegisteredAddress);
    }

    private static RecordingWhisparrClient DeclaringTheWebhook()
        => new RecordingWhisparrClient().Answering(
            nameof(IWhisparrClient.ReadNotificationSchemaAsync),
            RecordingWhisparrClient.Json(200, RegisteringInstance.Schema));

    private async Task<(CallbackView View, WhisparrSyncOptions Stored)> RegisterAsync(
        RecordingWhisparrClient instance)
    {
        var options = new OptionsStore(new FakeStore(), NullLogger.Instance);
        await options.SaveAsync(
            new WhisparrSyncOptions { CallbackHost = HeldHost, Connection = new WhisparrSyncConnection() },
            TestCt);
        _tables.Holding("http://whisparr:6969", "8d5d8d5d8d5d8d5d8d5d8d5d8d5d8d5d");

        using var gate = new OptionsWriteGate(NullLogger<OptionsWriteGate>.Instance);
        using var registrations = new RegistrationGate();
        var view = ValueOf<CallbackView>(
            await global::WhisparrSync.WhisparrSync.RegisterCallbackAsync(
                new RegisterCallbackRequest(EditedHost + Route),
                TestRequest.From("http://localhost:5073"),
                FakePrincipalAccessor.WithPermissions(Permissions.ExtensionsConfigure),
                ExtensionId,
                new CallbackAddressing(
                    options, _tables.Secrets, new HostLockdownPort(null, null), new FixedClock(Now)),
                new CallbackRegistering(
                    gate,
                    _tables.Credentials,
                    new NotificationPort(
                        TestWhisparrClient.SourceOf(instance), Route, NullLogger<NotificationPort>.Instance),
                    registrations,
                    () => []),
                TestCt));
        return (view, await options.LoadAsync(TestCt));
    }
}
