using System.Text.Json.Nodes;
using Cove.Core.Auth;
using Microsoft.Extensions.Logging.Abstractions;
using WhisparrSync.Connection;
using WhisparrSync.Contracts;
using WhisparrSync.Options;
using WhisparrSync.Tests.TestSupport;
using WhisparrSync.Whisparr;
using static Cove.Extensions.Shared.Testing.HttpResultUnwrap;

namespace WhisparrSync.Tests.Api;

// A registration writes this product's callback secret into the instance it reaches. The address
// and the key are two writes in two stores, so a registration reading one from either side of a
// save that moved both would plant the secret at the instance the user is moving away from.
public sealed class CallbackOutboundPairTests : IDisposable
{
    private const string StoredAddress = "http://whisparr:6969";
    private const string MovedAddress = "http://whisparr-elsewhere:6969";
    private const string MovedKey = "8d5d8d5d8d5d8d5d8d5d8d5d8d5d8d5d";
    private const string ExtensionId = "com.alextomas955.whisparrsync";
    private const string CoveOrigin = "http://cove.example:8080";
    private const string CallbackAddress =
        "http://cove.example:8080/api/extensions/com.alextomas955.whisparrsync/callback";

    private static readonly DateTimeOffset Now = new(2026, 6, 1, 12, 0, 0, TimeSpan.Zero);

    private readonly ExtensionTables _tables = new();

    public void Dispose() => _tables.Dispose();

    private static CancellationToken TestCt => TestContext.Current.CancellationToken;

    [Fact]
    public async Task TheRegistrationBindsToTheAddressHeldBesideTheKeyItSends()
    {
        var instance = new Instance();
        _tables.Holding(MovedAddress, MovedKey);

        await RegisterCallbackAsync(instance);

        Assert.Contains(nameof(IWhisparrClient.CreateNotificationAsync), instance.Client.Verbs);
        Assert.All(instance.Factory.Bindings, sent =>
        {
            Assert.Equal(new Uri("http://whisparr-elsewhere:6969/"), sent.BaseAddress);
            Assert.Equal(MovedKey, sent.ApiKey);
        });
    }

    // The row is the only source of the address. The stored blob names one here, so a registration
    // that still consulted it would present this row's secret to that instance.
    [Theory]
    [InlineData("", MovedKey)]
    [InlineData(MovedAddress, "")]
    public async Task ARowMissingASettingRegistersNothing(string address, string apiKey)
    {
        var instance = new Instance();
        _tables.Holding(address, apiKey);

        await RegisterCallbackAsync(instance);

        Assert.Empty(instance.Client.Verbs);
    }

    [Fact]
    public async Task TheRegisteredAddressCarriesNoneOfTheCredentialsTheEditedOneDid()
    {
        var instance = new Instance();
        _tables.Holding(MovedAddress, MovedKey);

        await RegisterCallbackAsync(instance, "http://someone:hunter2@cove.example:8080");

        var created = Assert.Single(
            instance.Client.IdAndBodyCalls,
            call => call.Verb == nameof(IWhisparrClient.CreateNotificationAsync));
        Assert.Equal(CallbackAddress, UrlFieldOf(created.Body!));
    }

    // A webhook added by hand in Whisparr carries the secret the way a registration does: under the
    // header the view names, with the value the view offers.
    [Fact]
    public async Task TheViewOffersTheSecretAsTheHeaderARegistrationSends()
    {
        var instance = new Instance();
        _tables.Holding(MovedAddress, MovedKey);

        var view = await RegisterCallbackAsync(instance);

        var created = Assert.Single(
            instance.Client.IdAndBodyCalls,
            call => call.Verb == nameof(IWhisparrClient.CreateNotificationAsync));
        var header = Assert.Single(
            ((JsonArray)created.Body!["fields"]!)
                .Single(field => field!["name"]!.GetValue<string>() == "headers")!["value"]!.AsArray());
        Assert.Equal(CallbackAddress, view.RegisteredAddress);
        Assert.Equal("X-Cove-Whisparr-Sync-Secret", view.SecretHeader);
        Assert.Equal(header!["key"]!.GetValue<string>(), view.SecretHeader);
        Assert.Equal(header["value"]!.GetValue<string>(), view.Secret);
    }

    // The registration round trip is the longest window another writer of this record has. A save
    // committed in it moves the address, so the status the call came back with describes an
    // instance the row no longer names.
    [Fact]
    public async Task ARegistrationWhoseAddressMovedUnderTheCallRecordsNoStatus()
    {
        var options = new OptionsStore(new FakeStore(), NullLogger.Instance);
        _tables.Holding(StoredAddress, MovedKey);
        var instance = new Instance(
            ct => _tables.Credentials.ApplyAsync(CredentialWrite.Keep, MovedAddress, Now, ct));

        await RegisterCallbackAsync(instance, options: options);

        Assert.Contains(nameof(IWhisparrClient.CreateNotificationAsync), instance.Client.Verbs);
        var stored = (await options.LoadAsync(TestCt)).Connection;
        Assert.Equal(RegistrationStatus.NotCheckedYet, stored!.CallbackRegistration);
    }

    // The control: with the row still naming the instance the call reached, the status is recorded.
    [Fact]
    public async Task ARegistrationTheRowStillNamesRecordsItsStatus()
    {
        var options = new OptionsStore(new FakeStore(), NullLogger.Instance);
        _tables.Holding(StoredAddress, MovedKey);

        await RegisterCallbackAsync(new Instance(), options: options);

        var stored = (await options.LoadAsync(TestCt)).Connection;
        Assert.Equal(RegistrationStatus.Registered, stored!.CallbackRegistration);
    }

    private async Task<CallbackView> RegisterCallbackAsync(
        Instance instance,
        string? editedAddress = null,
        OptionsStore? options = null)
    {
        options ??= new OptionsStore(new FakeStore(), NullLogger.Instance);
        await options.SaveAsync(
            new WhisparrSyncOptions { Connection = new WhisparrSyncConnection() },
            TestCt);

        using var gate = new OptionsWriteGate(NullLogger<OptionsWriteGate>.Instance);
        using var registrations = new RegistrationGate();
        return ValueOf<CallbackView>(
            await global::WhisparrSync.WhisparrSync.RegisterCallbackAsync(
                new RegisterCallbackRequest(editedAddress),
                TestRequest.From(CoveOrigin),
                FakePrincipalAccessor.WithPermissions(Permissions.ExtensionsConfigure),
                ExtensionId,
                new CallbackAddressing(
                    options,
                    _tables.Secrets,
                    new HostLockdownPort(null, null),
                    new FixedClock(Now)),
                new CallbackRegistering(
                    gate,
                    _tables.Credentials,
                    new NotificationPort(instance.Factory.Bound, "/api/extensions/" + ExtensionId + "/callback", NullLogger<NotificationPort>.Instance),
                    registrations,
                    () => []),
                TestCt));
    }

    private static string? UrlFieldOf(JsonNode body)
        => body["fields"]!.AsArray()
            .Single(field => field!["name"]!.GetValue<string>() == "url")!["value"]!
            .GetValue<string>();

    // The source records the pair each registration was bound to, so a case can say which instance
    // the secret was written into.
    private sealed class Instance
    {
        public Instance(Func<CancellationToken, Task>? duringCreate = null)
        {
            Client = new RecordingWhisparrClient().TakingARegistrationOf(CallbackAddress);
            Factory = new RecordingClientSource(
                duringCreate is null ? Client : new CreateInFlightClient(Client, duringCreate));
        }

        public RecordingWhisparrClient Client { get; }

        public RecordingClientSource Factory { get; }
    }
}
