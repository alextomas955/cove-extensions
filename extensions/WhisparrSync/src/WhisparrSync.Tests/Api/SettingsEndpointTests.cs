using Cove.Core.Auth;
using Cove.Core.Interfaces;
using Microsoft.AspNetCore.Http;
using Microsoft.Extensions.Logging.Abstractions;
using WhisparrSync.Connection;
using WhisparrSync.Contracts;
using WhisparrSync.Options;
using WhisparrSync.Tests.TestSupport;
using WhisparrSync.Whisparr;
using static Cove.Extensions.Shared.Testing.HttpResultUnwrap;

namespace WhisparrSync.Tests.Api;

// Every case starts from a store and a credential port of its own, so a case that writes cannot
// change what another one reads.
public sealed class SettingsEndpointTests
{
    private const string StoredKey = "3f3f3f3f3f3f3f3f3f3f3f3f3f3f3f3f";
    private const string StoredAddress = "http://whisparr:6969";
    private const string ExtensionId = "com.alextomas955.whisparrsync";
    private const string CoveOrigin = "http://cove.example:8080";
    private static readonly DateTimeOffset Verified = new(2026, 5, 1, 12, 0, 0, TimeSpan.Zero);
    private static readonly DateTimeOffset Now = new(2026, 6, 1, 12, 0, 0, TimeSpan.Zero);

    // Never verified and verified-then-failed are different answers, so the page can say which it
    // is holding.
    [Fact]
    public async Task AReadAsAConfigureTierCallerAnswersWithTheStoredConnection()
    {
        var (store, options) = await SeededAsync();
        var credentials = new RecordingCredentialPort().Holding(StoredAddress, StoredKey);
        var writesBefore = store.SetCallCount;

        var view = await ReadAsync(options, credentials, Configure());

        Assert.Equal(StoredAddress, view.Connection.Address);
        Assert.True(view.Connection.KeyIsSet);
        Assert.Equal("5.0.0.320", view.Connection.RecordedVersion);
        Assert.Equal(Verified, view.Connection.VersionVerifiedAtUtc);
        Assert.Equal(Verified, view.Connection.LastReachableAtUtc);
        Assert.Equal(writesBefore, store.SetCallCount);
    }

    [Fact]
    public async Task AReadHoldingOnlyTheLibraryReadTierIsRefusedAndDisclosesNothing()
    {
        var (store, options) = await SeededAsync();
        var credentials = new RecordingCredentialPort().Holding(StoredAddress, StoredKey);

        var result = await global::WhisparrSync.WhisparrSync.ReadSettingsAsync(
            FakePrincipalAccessor.WithPermissions(Permissions.VideosRead), options, credentials, TestCt);

        Assert.Equal(403, StatusOf(result));
        Assert.Equal(0, credentials.Reads);
        Assert.Empty(store.GetKeys);
    }

    [Fact]
    public async Task ASaveThatMovesTheAddressDiscardsTheReadingTakenAgainstTheOldOne()
    {
        var (_, options) = await SeededAsync();

        var view = await SaveAsync(
            options,
            new RecordingCredentialPort().HoldingAddressOnly(StoredAddress),
            Saving("http://whisparr-somewhere-else:6969", KeyWriteSignal.Keep, null));

        Assert.Equal("http://whisparr-somewhere-else:6969", view.Connection.Address);
        Assert.Null(view.Connection.RecordedVersion);
        Assert.Null(view.Connection.VersionVerifiedAtUtc);
        Assert.Null(view.Connection.LastReachableAtUtc);
    }

    [Theory]
    [InlineData(StoredAddress)]
    [InlineData(StoredAddress + "/")]
    [InlineData("HTTP://WHISPARR:6969")]
    [InlineData("  " + StoredAddress + "  ")]
    public async Task ASaveThatDoesNotMoveTheAddressKeepsTheReading(string address)
    {
        var (_, options) = await SeededAsync();

        var view = await SaveAsync(
            options,
            new RecordingCredentialPort().HoldingAddressOnly(StoredAddress),
            Saving(address, KeyWriteSignal.Keep, null));

        Assert.Equal("5.0.0.320", view.Connection.RecordedVersion);
        Assert.Equal(Verified, view.Connection.VersionVerifiedAtUtc);
        // Compared by the product's own rule: a save stores the address as it was typed, and case
        // is not an edit.
        Assert.True(ConnectionTester.IsSameAddress(StoredAddress, view.Connection.Address));
    }

    [Theory]
    [InlineData(KeyWriteSignal.Keep, null)]
    [InlineData(KeyWriteSignal.Replace, null)]
    [InlineData(KeyWriteSignal.Replace, "")]
    [InlineData(KeyWriteSignal.Replace, "   ")]
    public async Task ASaveCarryingNoKeyKeepsTheStoredOne(KeyWriteSignal signal, string? submitted)
    {
        var (_, options) = await SeededAsync();
        var credentials = new RecordingCredentialPort().Holding(StoredAddress, StoredKey);

        var view = await SaveAsync(
            options,
            credentials,
            Saving(StoredAddress, signal, submitted));

        Assert.True(view.Connection.KeyIsSet);
        Assert.Equal(StoredKey, (await credentials.ReadConnectionAsync(TestCt))?.ApiKey);
        Assert.All(credentials.Writes, write => Assert.Equal(CredentialWriteKind.Keep, write.Kind));
    }

    [Fact]
    public async Task AnExplicitClearRemovesTheStoredKey()
    {
        var (_, options) = await SeededAsync();
        var credentials = new RecordingCredentialPort().Holding(StoredAddress, StoredKey);

        var view = await SaveAsync(
            options,
            credentials,
            Saving(StoredAddress, KeyWriteSignal.Clear, null));

        Assert.False(view.Connection.KeyIsSet);
        Assert.Empty((await credentials.ReadConnectionAsync(TestCt))!.ApiKey);
    }

    [Fact]
    public async Task AReplacementIsWrittenAsTheKeyItCarries()
    {
        var (_, options) = await SeededAsync();
        var credentials = new RecordingCredentialPort();

        var view = await SaveAsync(
            options,
            credentials,
            Saving(StoredAddress, KeyWriteSignal.Replace, "a-new-key"));

        Assert.True(view.Connection.KeyIsSet);
        Assert.Equal((CredentialWriteKind.Replace, "a-new-key"), Assert.Single(credentials.Writes));
    }

    // The competing writer is the production secret-position write, which a delivery arriving
    // during a registration performs. It lands on the connection record this handler read before
    // its outbound call.
    [Fact]
    public async Task ARegistrationKeepsAWriteCommittedWhileItWasInFlight()
    {
        var (_, options) = await SeededAsync();
        using var gate = new OptionsWriteGate();
        var credentials = new RecordingCredentialPort().Holding(StoredAddress, StoredKey);

        var view = await RegisterAsync(
            options,
            gate,
            credentials,
            DeliveringDuringTheCreate(options, gate, CallbackSecretPosition.Address));

        // The blob first, then the answer: a handler that stored both and still answered from its
        // pre-network local would pass an answer-first assertion for the wrong reason.
        var stored = await options.LoadAsync(TestCt);
        Assert.Equal(CallbackSecretPosition.Address, stored.Connection?.LastCallbackSecretPosition);
        Assert.Equal(RegistrationStatus.Registered, stored.Connection?.CallbackRegistration);

        Assert.Equal(RegistrationStatus.Registered, view.Status);
        Assert.Equal(CallbackSecretPosition.Address, view.LastEventSecretPosition);
    }

    // Whether the host locks itself down turns on the address Whisparr calls, where the call comes
    // from and the host's trusted-host list, none of which this product can read. The risk is
    // reported and the registration goes ahead: refusing on it blocked setups the host would have
    // allowed, including every containerised one.
    // A Cove with sign-in off and no owner account yet is one nobody can be locked out of: the host
    // lets an outside call through so first-run setup can be finished from elsewhere. Refusing on
    // the sign-in setting alone would block that Cove, which the containerised suite runs against,
    // for no gain.
    //
    // A host that publishes neither fact gives no grounds to report a risk.
    [Theory]
    [InlineData(false, true, false)]
    [InlineData(false, false, true)]
    [InlineData(true, true, true)]
    [InlineData(null, true, true)]
    public async Task ARegistrationGoesAheadAndReportsWhetherCoveMightLockItselfDown(
        bool? signInOn, bool ownerExists, bool registrationIsSafe)
    {
        var (_, options) = await SeededAsync();
        using var gate = new OptionsWriteGate();
        var lockdown = signInOn is { } enabled
            ? new HostLockdownPort(
                new CoveConfiguration { Auth = { Enabled = enabled } }, new OwnerUsers(ownerExists))
            : new HostLockdownPort(null, null);

        var view = await RegisterAsync(
            options,
            gate,
            new RecordingCredentialPort().Holding(StoredAddress, StoredKey),
            DeliveringDuringTheCreate(options, gate, CallbackSecretPosition.OutOfBand),
            lockdown);

        Assert.Equal(registrationIsSafe, view.RegistrationIsSafe);
        Assert.Equal(RegistrationStatus.Registered, view.Status);
    }

    private static CancellationToken TestCt => TestContext.Current.CancellationToken;

    private static FakePrincipalAccessor Configure()
        => FakePrincipalAccessor.WithPermissions(Permissions.ExtensionsConfigure);

    private static int StatusOf(IResult result)
        => Assert.IsAssignableFrom<IStatusCodeHttpResult>(Unwrap(result)).StatusCode ?? 0;

    private static T ValueOf<T>(IResult result)
        => Assert.IsType<T>(Assert.IsAssignableFrom<IValueHttpResult>(Unwrap(result)).Value);

    private static async Task<WhisparrSyncSettingsView> ReadAsync(
        OptionsStore options, RecordingCredentialPort credentials, FakePrincipalAccessor principal)
        => ValueOf<WhisparrSyncSettingsView>(
            await global::WhisparrSync.WhisparrSync.ReadSettingsAsync(principal, options, credentials, TestCt));

    private static WhisparrSyncSettingsSaveRequest Saving(
        string address, KeyWriteSignal signal, string? apiKey)
        => new(new WhisparrSyncConnectionSaveRequest(address, signal, apiKey));

    private static async Task<WhisparrSyncSettingsView> SaveAsync(
        OptionsStore options, RecordingCredentialPort credentials, WhisparrSyncSettingsSaveRequest request)
        => ValueOf<WhisparrSyncSettingsView>(
            await global::WhisparrSync.WhisparrSync.SaveSettingsAsync(
                request,
                Configure(),
                options,
                new OptionsWriteGate(),
                credentials,
                new FixedClock(Now),
                TestCt));

    private static async Task<CallbackView> RegisterAsync(
        OptionsStore options,
        OptionsWriteGate gate,
        RecordingCredentialPort credentials,
        NotificationPort notifications,
        HostLockdownPort? lockdown = null)
        => ValueOf<CallbackView>(
            await global::WhisparrSync.WhisparrSync.RegisterCallbackAsync(
                new RegisterCallbackRequest(null),
                TestRequest.From(CoveOrigin),
                Configure(),
                ExtensionId,
                new CallbackAddressing(
                    options,
                    new MintedSecretPort(),
                    lockdown ?? new HostLockdownPort(null, null),
                    new FixedClock(Now)),
                new CallbackRegistering(
                    gate,
                    credentials,
                    notifications,
                    new RegistrationGate()),
                TestCt));

    // Commits the production secret-position write while the create is in flight, which is what a
    // delivery arriving mid-registration does. The competing write is the real one, so it lands on
    // the same connection record a delivery lands on.
    private static NotificationPort DeliveringDuringTheCreate(
        OptionsStore options, OptionsWriteGate gate, CallbackSecretPosition position)
        => new(
            TestWhisparrClient.SourceOf(
                new CreateInFlightClient(
                    new RecordingWhisparrClient().TakingARegistrationOf(
                        CoveOrigin + "/api/extensions/" + ExtensionId + "/callback"),
                    ct => global::WhisparrSync.WhisparrSync.RecordSecretPositionAsync(
                        options, gate, position, ct))),
            NullLogger<NotificationPort>.Instance);

    // A connection that has been tested once.
    private static async Task<(FakeStore Store, OptionsStore Options)> SeededAsync()
    {
        var store = new FakeStore();
        var options = new OptionsStore(store);
        await options.SaveAsync(
            new WhisparrSyncOptions
            {
                Connection = new WhisparrSyncConnection
                {
                    RecordedVersion = "5.0.0.320",
                    VersionVerifiedAtUtc = Verified,
                    LastReachableAtUtc = Verified,
                },
            },
            TestCt);

        store.GetKeys.Clear();
        return (store, options);
    }

    // The host's user service as the lockdown check reads it: whether an owner account exists.
    // The check reads nothing else, so every other member refuses.
    private sealed class OwnerUsers(bool ownerExists) : IUserService
    {
        public Task<bool> OwnerExistsAsync(CancellationToken ct = default)
            => Task.FromResult(ownerExists);

        public Task<UserDto?> FindByUsernameAsync(string username, CancellationToken ct = default)
            => throw new NotSupportedException();

        public Task<UserDto?> GetAsync(int id, CancellationToken ct = default)
            => throw new NotSupportedException();

        public Task<IReadOnlyList<UserDto>> ListAsync(CancellationToken ct = default)
            => throw new NotSupportedException();

        public Task<UserDto> CreateAsync(CreateUserRequest req, CovePrincipal? actor, CancellationToken ct = default)
            => throw new NotSupportedException();

        public Task<UserDto> BootstrapOwnerAsync(
            string username, string password, CovePrincipal? actor, CancellationToken ct = default)
            => throw new NotSupportedException();

        public Task<UserDto> UpdateAsync(
            int id, UpdateUserRequest req, CovePrincipal? actor, CancellationToken ct = default)
            => throw new NotSupportedException();

        public Task DeleteAsync(int id, CovePrincipal? actor, CancellationToken ct = default)
            => throw new NotSupportedException();

        public Task ChangePasswordAsync(
            int userId, string newPassword, CovePrincipal? actor, CancellationToken ct = default)
            => throw new NotSupportedException();

        public Task<bool> VerifyPasswordAsync(int userId, string password, CancellationToken ct = default)
            => throw new NotSupportedException();

        public Task SetRolesAsync(
            int userId, IEnumerable<string> roleNames, CovePrincipal? actor, CancellationToken ct = default)
            => throw new NotSupportedException();

        public Task<InviteTokenDto> CreateInviteAsync(
            int userId, string baseUrl, CovePrincipal? actor, CancellationToken ct = default)
            => throw new NotSupportedException();

        public Task<InviteTokenDto> CreatePendingInviteAsync(
            CreateInviteRequest req, string baseUrl, CovePrincipal? actor, CancellationToken ct = default)
            => throw new NotSupportedException();

        public Task<InviteTokenInfoDto?> GetInviteInfoAsync(string token, CancellationToken ct = default)
            => throw new NotSupportedException();

        public Task<UserDto> RedeemInviteAsync(
            string token,
            string password,
            string? username,
            CovePrincipal? actor,
            CancellationToken ct = default)
            => throw new NotSupportedException();

        public Task<SetupTokenDto> CreateSetupTokenAsync(CovePrincipal? actor, CancellationToken ct = default)
            => throw new NotSupportedException();

        public Task<bool> HasSetupTokenAsync(CancellationToken ct = default)
            => throw new NotSupportedException();

        public Task<UserDto> RedeemSetupTokenAsync(
            string token,
            string password,
            string? username,
            CovePrincipal? actor,
            CancellationToken ct = default)
            => throw new NotSupportedException();

        public Task<UserUiPreferencesDto?> UpdateUiPreferencesAsync(
            int userId,
            UserUiPreferencesDto preferences,
            CovePrincipal? actor,
            CancellationToken ct = default)
            => throw new NotSupportedException();

        public Task RecordLoginSuccessAsync(int userId, string? ip, CancellationToken ct = default)
            => throw new NotSupportedException();

        public Task RecordLoginFailureAsync(int userId, CancellationToken ct = default)
            => throw new NotSupportedException();

        public Task UnlockAsync(int userId, CovePrincipal? actor, CancellationToken ct = default)
            => throw new NotSupportedException();
    }
}
