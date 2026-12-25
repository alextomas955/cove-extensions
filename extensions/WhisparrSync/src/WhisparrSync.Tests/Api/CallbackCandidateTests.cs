using System.Net;
using Cove.Core.Auth;
using Microsoft.Extensions.Logging.Abstractions;
using WhisparrSync.Connection;
using WhisparrSync.Contracts;
using WhisparrSync.Options;
using WhisparrSync.Tests.TestSupport;
using WhisparrSync.Whisparr;
using static Cove.Extensions.Shared.Testing.HttpResultUnwrap;

namespace WhisparrSync.Tests.Api;

// With no address entered, Whisparr tests each address Cove can find for itself, and the first in
// order that Whisparr reached is the one registered. The answers below are the shapes Whisparr's
// notification test route gave for each failure when measured against a container.
public sealed class CallbackCandidateTests : IDisposable
{
    private const string ExtensionId = "com.alextomas955.whisparrsync";
    private const string Route = "/api/extensions/" + ExtensionId + "/callback";
    private const string Secret = "8d5d8d5d8d5d8d5d8d5d8d5d8d5d8d5d";

    private static readonly DateTimeOffset Now = new(2026, 6, 1, 12, 0, 0, TimeSpan.Zero);

    private static readonly WhisparrResponse Refused = RecordingWhisparrClient.Json(
        500, """{"message":"Connection refused (localhost:5073)","description":"System.Net.Http.HttpRequestException"}""");

    private static readonly WhisparrResponse HostUnreachable = RecordingWhisparrClient.Json(
        500, """{"message":"Host is unreachable (172.18.0.9:5073)","description":"System.Net.Http.HttpRequestException"}""");

    private static readonly WhisparrResponse AnsweredUnauthorized = RecordingWhisparrClient.Json(
        400,
        """
        [{"isWarning":false,"propertyName":"Url","errorMessage":"Unable to send test message: Unable to post to webhook: HTTP request failed: [401:Unauthorized] [POST] at [http://192.168.1.20:5073/api/extensions/com.alextomas955.whisparrsync/callback]","severity":"error"}]
        """);

    private static readonly WhisparrResponse Delivered = RecordingWhisparrClient.Json(200, "");

    // Loopback, public, IPv6 and 172.32.0.0 are not offered. The rest are, in interface order.
    private static readonly IPAddress[] Machine =
    [
        IPAddress.Parse("127.0.0.1"),
        IPAddress.Parse("10.0.0.5"),
        IPAddress.Parse("8.8.8.8"),
        IPAddress.Parse("172.32.0.1"),
        IPAddress.Parse("172.18.0.9"),
        IPAddress.Parse("fe80::1"),
        IPAddress.Parse("192.168.1.20"),
    ];

    private readonly ExtensionTables _tables = new();

    public void Dispose() => _tables.Dispose();

    private static CancellationToken TestCt => TestContext.Current.CancellationToken;

    [Fact]
    public async Task WithNoAddressEnteredTheFirstAddressInOrderThatWhisparrReachedIsRegisteredAndStored()
    {
        var instance = Declaring(listing: "http://172.18.0.9:5073" + Route);
        instance.NotificationTests["http://localhost:5073" + Route] = Refused;
        instance.NotificationTests["http://10.0.0.5:5073" + Route] = null;
        instance.NotificationTests["http://172.18.0.9:5073" + Route] = Delivered;
        instance.NotificationTests["http://192.168.1.20:5073" + Route] = Delivered;

        var (view, stored) = await RegisterAsync(instance, entered: null, "http://localhost:5073", Machine);

        Assert.Equal(
            [
                "http://localhost:5073" + Route,
                "http://10.0.0.5:5073" + Route,
                "http://172.18.0.9:5073" + Route,
                "http://192.168.1.20:5073" + Route,
            ],
            TestedUrls(instance));
        var created = Assert.Single(
            instance.IdAndBodyCalls,
            call => call.Verb == nameof(IWhisparrClient.CreateNotificationAsync));
        Assert.Equal("http://172.18.0.9:5073" + Route, RecordingWhisparrClient.TestedUrlOf(created.Body!));
        Assert.Equal("http://172.18.0.9:5073", stored.CallbackHost);
        Assert.Equal("http://172.18.0.9:5073", view.CoveAddress);
        Assert.Equal(RegistrationStatus.Registered, view.Status);
        Assert.Empty(view.Unreached);
    }

    [Fact]
    public async Task WhenWhisparrReachedNoAddressNothingIsRegisteredAndEachAddressIsNamedWithWhatStoppedIt()
    {
        var instance = Declaring(listing: null);
        instance.NotificationTests["http://localhost:5073" + Route] = Refused;
        instance.NotificationTests["http://10.0.0.5:5073" + Route] = null;
        instance.NotificationTests["http://172.18.0.9:5073" + Route] = HostUnreachable;
        instance.NotificationTests["http://192.168.1.20:5073" + Route] = AnsweredUnauthorized;

        var (view, stored) = await RegisterAsync(instance, entered: null, "http://localhost:5073", Machine);

        Assert.Equal(
            [
                new UnreachedAddress("http://localhost:5073", "the connection was refused"),
                new UnreachedAddress("http://10.0.0.5:5073", "no answer"),
                new UnreachedAddress("http://172.18.0.9:5073", "no answer"),
                new UnreachedAddress(
                    "http://192.168.1.20:5073",
                    "HTTP request failed: [401:Unauthorized] [POST] at [http://192.168.1.20:5073" + Route + "]"),
            ],
            view.Unreached);
        Assert.Equal(
            [
                nameof(IWhisparrClient.ReadNotificationSchemaAsync),
                nameof(IWhisparrClient.ListNotificationsAsync),
                nameof(IWhisparrClient.TestNotificationAsync),
                nameof(IWhisparrClient.TestNotificationAsync),
                nameof(IWhisparrClient.TestNotificationAsync),
                nameof(IWhisparrClient.TestNotificationAsync),
            ],
            instance.Verbs);
        Assert.Equal("", stored.CallbackHost);
    }

    [Fact]
    public async Task AnEnteredAddressIsTheOnlyOneWhisparrTests()
    {
        var instance = Declaring(listing: "http://192.168.1.20:5073" + Route);
        instance.NotificationTests["http://192.168.1.20:5073" + Route] = Delivered;

        var (view, stored) = await RegisterAsync(
            instance, entered: "http://192.168.1.20:5073", "http://localhost:5073", Machine);

        Assert.Equal(["http://192.168.1.20:5073" + Route], TestedUrls(instance));
        Assert.Equal("http://192.168.1.20:5073", stored.CallbackHost);
        Assert.Equal(RegistrationStatus.Registered, view.Status);
    }

    // Testing the addresses Cove finds instead would answer about addresses the person did not type.
    [Fact]
    public async Task AnEnteredAddressThatIsNotAUrlIsNamedAndNothingIsTested()
    {
        var instance = Declaring(listing: null);

        var (view, stored) = await RegisterAsync(
            instance, entered: " 192.168.1.20:5073 ", "http://localhost:5073", Machine);

        Assert.Equal(
            [new UnreachedAddress(
                "192.168.1.20:5073", "not a full address with http:// or https:// at the start")],
            view.Unreached);
        Assert.Empty(instance.Verbs);
        Assert.Equal("", stored.CallbackHost);
    }

    [Fact]
    public async Task AnAddressFoundTwiceIsTestedOnce()
    {
        var instance = Declaring(listing: "http://192.168.1.20:5073" + Route);
        instance.NotificationTests["http://192.168.1.20:5073" + Route] = Delivered;

        await RegisterAsync(
            instance, entered: null, "http://192.168.1.20:5073", [IPAddress.Parse("192.168.1.20")]);

        Assert.Equal(["http://192.168.1.20:5073" + Route], TestedUrls(instance));
    }

    private static List<string?> TestedUrls(RecordingWhisparrClient instance)
        =>
        [
            .. instance.IdAndBodyCalls
                .Where(call => call.Verb == nameof(IWhisparrClient.TestNotificationAsync))
                .Select(call => RecordingWhisparrClient.TestedUrlOf(call.Body!)),
        ];

    // The instance declares the Webhook connection, holds none of this product's, and lists
    // `listing` once a create has been sent.
    private static RecordingWhisparrClient Declaring(string? listing)
        => new RecordingWhisparrClient()
            .Answering(
                nameof(IWhisparrClient.ReadNotificationSchemaAsync),
                RecordingWhisparrClient.Json(200, RegisteringInstance.Schema))
            .Answering(
                nameof(IWhisparrClient.ListNotificationsAsync),
                RecordingWhisparrClient.Json(200, "[]"),
                RecordingWhisparrClient.Json(
                    200, listing is null ? "[]" : RegisteringInstance.ListHolding(listing)))
            .Answering(
                nameof(IWhisparrClient.CreateNotificationAsync),
                RecordingWhisparrClient.Json(201, "{}"));

    private async Task<(CallbackView View, WhisparrSyncOptions Stored)> RegisterAsync(
        RecordingWhisparrClient instance,
        string? entered,
        string browserOrigin,
        IReadOnlyList<IPAddress> machine)
    {
        var options = new OptionsStore(new FakeStore(), NullLogger.Instance);
        await options.SaveAsync(
            new WhisparrSyncOptions { Connection = new WhisparrSyncConnection() }, TestCt);
        _tables.Holding("http://whisparr:6969", Secret);

        using var gate = new OptionsWriteGate(NullLogger<OptionsWriteGate>.Instance);
        using var registrations = new RegistrationGate();
        var view = ValueOf<CallbackView>(
            await global::WhisparrSync.WhisparrSync.RegisterCallbackAsync(
                new RegisterCallbackRequest(entered),
                TestRequest.From(browserOrigin, localPort: 5073),
                FakePrincipalAccessor.WithPermissions(Permissions.ExtensionsConfigure),
                ExtensionId,
                new CallbackAddressing(
                    options, _tables.Secrets, new HostLockdownPort(null), new FixedClock(Now)),
                new CallbackRegistering(
                    gate,
                    _tables.Credentials,
                    new NotificationPort(
                        TestWhisparrClient.SourceOf(instance), Route, NullLogger<NotificationPort>.Instance),
                    registrations,
                    () => machine),
                TestCt));
        return (view, await options.LoadAsync(TestCt));
    }
}
