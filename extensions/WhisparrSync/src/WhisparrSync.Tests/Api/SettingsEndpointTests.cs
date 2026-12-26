using Cove.Core.Auth;
using Cove.Core.Interfaces;
using Cove.Plugins;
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
public sealed class SettingsEndpointTests : IDisposable
{
    private const string StoredKey = "3f3f3f3f3f3f3f3f3f3f3f3f3f3f3f3f";
    private const string StoredAddress = "http://whisparr:6969";
    private const string OtherAddress = "http://whisparr-somewhere-else:6969";
    private const string ExtensionId = "com.alextomas955.whisparrsync";
    private const string CoveOrigin = "http://cove.example:8080";
    private static readonly DateTimeOffset Reached = new(2026, 5, 1, 12, 0, 0, TimeSpan.Zero);
    private static readonly DateTimeOffset Now = new(2026, 6, 1, 12, 0, 0, TimeSpan.Zero);

    private readonly ExtensionTables _tables = new();

    public void Dispose() => _tables.Dispose();

    [Fact]
    public async Task AReadAsAConfigureTierCallerAnswersWithTheStoredConnection()
    {
        var (store, options) = await SeededAsync();
        _tables.Holding(StoredAddress, StoredKey);
        var writesBefore = store.SetCallCount;

        var view = await ReadAsync(options, Configure());

        Assert.Equal(StoredAddress, view.Connection.Address);
        Assert.True(view.Connection.KeyIsSet);
        Assert.Equal("5.0.0.320", view.Connection.RecordedVersion);
        Assert.Equal(Reached, view.Connection.LastReachableAtUtc);
        Assert.Equal(writesBefore, store.SetCallCount);
    }

    [Fact]
    public async Task ASaveThatMovesTheAddressDiscardsTheReadingTakenAgainstTheOldOne()
    {
        var (_, options) = await SeededAsync();

        _tables.Holding(StoredAddress, StoredKey);

        var view = await SaveAsync(
            options, Saving("http://whisparr-somewhere-else:6969", KeyWriteSignal.Keep, null));

        Assert.Equal("http://whisparr-somewhere-else:6969", view.Connection.Address);
        Assert.Null(view.Connection.RecordedVersion);
        Assert.Null(view.Connection.LastReachableAtUtc);
    }

    [Fact]
    public async Task AChosenProfileAndRootFolderAreKeptUntilASaveClearsThem()
    {
        var (_, options) = await SeededAsync();
        _tables.Holding(StoredAddress, StoredKey);
        var films = new QualityProfileChoice(7, "HD Films");

        var before = await ReadAsync(options, Configure());
        Assert.Null(before.QualityProfile);
        Assert.Null(before.RootFolder);

        var chosen = await SaveAsync(options, Choosing(films, "/films/"));
        Assert.Equal(films, chosen.QualityProfile);
        Assert.Equal("/films/", chosen.RootFolder);

        // A save from another part of the page names neither, and the connection form can be saved
        // with the address unchanged.
        await SaveAsync(options, new(null, UpgradeBehavior: UpgradeBehavior.Replace));
        await SaveAsync(options, Saving(StoredAddress, KeyWriteSignal.Keep, null));
        var kept = await ReadAsync(options, Configure());
        Assert.Equal(films, kept.QualityProfile);
        Assert.Equal("/films/", kept.RootFolder);
        Assert.Equal("5.0.0.320", kept.Connection.RecordedVersion);

        var profileCleared = await SaveAsync(options, Choosing(new(0, ""), null));
        Assert.Null(profileCleared.QualityProfile);
        Assert.Equal("/films/", profileCleared.RootFolder);

        Assert.Null((await SaveAsync(options, Choosing(null, ""))).RootFolder);
    }

    // Both name something in the instance the old address reached, the ones in the same save too.
    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task ASaveThatMovesTheAddressClearsTheChosenProfileAndRootFolder(bool namedInTheSameSave)
    {
        var (_, options) = await SeededAsync();
        _tables.Holding(StoredAddress, StoredKey);
        var chosen = Choosing(new(7, "HD Films"), "/films");
        await SaveAsync(options, chosen);
        var moving = Saving(OtherAddress, KeyWriteSignal.Keep, null);

        var result = await SaveReportedAsync(
            options, namedInTheSameSave ? chosen with { Connection = moving.Connection } : moving);

        Assert.Null(result.Settings.QualityProfile);
        Assert.Null(result.Settings.RootFolder);
        Assert.Equal(namedInTheSameSave, result.AddChoicesRefused);
    }

    // The other page still shows the lists of the Whisparr that was connected when it was opened. An
    // id from them can be another profile in this one.
    [Theory]
    [InlineData(StoredAddress, true)]
    [InlineData(null, true)]
    [InlineData(OtherAddress + "/", false)]
    public async Task AChoiceIsStoredOnlyWhereItsListsCameFromTheConnectedWhisparr(
        string? listsFrom, bool refused)
    {
        var (_, options) = await SeededAsync();
        _tables.Holding(OtherAddress, StoredKey);
        var kept = new QualityProfileChoice(4, "Ultra-HD");
        await SaveAsync(options, Choosing(kept, "/series", OtherAddress));

        var films = new QualityProfileChoice(7, "HD Films");
        var result = await SaveReportedAsync(
            options, Choosing(films, "/films", listsFrom) with { UpgradeBehavior = UpgradeBehavior.Replace });

        Assert.Equal(refused, result.AddChoicesRefused);
        Assert.Equal(refused ? kept : films, result.Settings.QualityProfile);
        Assert.Equal(refused ? "/series" : "/films", result.Settings.RootFolder);
        Assert.Equal(UpgradeBehavior.Replace, result.Settings.UpgradeBehavior);
    }

    // The address and the key are saved first and in another table, so a save can fail between the
    // two. The next save then moves no address.
    [Fact]
    public async Task ASaveThatFailsAfterTheAddressMovedLeavesNoChoiceOfTheOldWhisparrInForce()
    {
        var (store, options) = await SeededAsync();
        _tables.Holding(StoredAddress, StoredKey);
        await SaveAsync(options, Choosing(new(7, "HD Films"), "/films"));
        var moving = Saving(OtherAddress, KeyWriteSignal.Replace, "a-new-key");

        await Assert.ThrowsAsync<IOException>(
            () => SaveAsync(new OptionsStore(new RefusingWrites(store), NullLogger.Instance), moving));

        Assert.Equal(OtherAddress, _tables.StoredConnection()?.Address);
        foreach (var view in new[] { await ReadAsync(options, Configure()), await SaveAsync(options, moving) })
        {
            Assert.Null(view.QualityProfile);
            Assert.Null(view.RootFolder);
        }
    }

    // The next request to the new address would carry the key, and whoever may save settings cannot
    // read it.
    [Theory]
    [InlineData(KeyWriteSignal.Keep, null)]
    [InlineData(KeyWriteSignal.Replace, "")]
    public async Task ASaveThatMovesTheAddressWithoutAKeyRemovesTheStoredOne(
        KeyWriteSignal signal, string? submitted)
    {
        var (_, options) = await SeededAsync();
        _tables.Holding(StoredAddress, StoredKey);

        var view = await SaveAsync(
            options, Saving("http://whisparr-somewhere-else:6969", signal, submitted));

        Assert.False(view.Connection.KeyIsSet);
        Assert.Equal(
            new WhisparrStoredConnection("http://whisparr-somewhere-else:6969", ""),
            _tables.StoredConnection());
    }

    [Theory]
    [InlineData(StoredAddress)]
    [InlineData(StoredAddress + "/")]
    [InlineData("HTTP://WHISPARR:6969")]
    [InlineData("  " + StoredAddress + "  ")]
    public async Task ASaveThatDoesNotMoveTheAddressKeepsTheReading(string address)
    {
        var (_, options) = await SeededAsync();

        _tables.Holding(StoredAddress, StoredKey);

        var view = await SaveAsync(options, Saving(address, KeyWriteSignal.Keep, null));

        Assert.Equal("5.0.0.320", view.Connection.RecordedVersion);
        Assert.True(view.Connection.KeyIsSet);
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
        _tables.Holding(StoredAddress, StoredKey);

        var view = await SaveAsync(options, Saving(StoredAddress, signal, submitted));

        Assert.True(view.Connection.KeyIsSet);
        Assert.Equal(StoredKey, _tables.StoredConnection()?.ApiKey);
    }

    [Fact]
    public async Task AnExplicitClearRemovesTheStoredKey()
    {
        var (_, options) = await SeededAsync();
        _tables.Holding(StoredAddress, StoredKey);

        var view = await SaveAsync(options, Saving(StoredAddress, KeyWriteSignal.Clear, null));

        Assert.False(view.Connection.KeyIsSet);
        Assert.Equal(StoredAddress, view.Connection.Address);
        Assert.Equal(new WhisparrStoredConnection(StoredAddress, ""), _tables.StoredConnection());
    }

    // The log tells the person to save the settings again, so that save has to be written whether or
    // not it changes a default.
    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public async Task ASaveReplacesStoredSettingsThatCannotBeRead(bool linkAfterScan)
    {
        var store = new FakeStore();
        await store.SetAsync(OptionsStore.Key, """{"backstopIntervalSeconds":"every so often"}""", TestCt);
        var options = new OptionsStore(store, NullLogger.Instance);

        var view = await SaveAsync(
            options, new WhisparrSyncSettingsSaveRequest(null, LinkAfterScan: linkAfterScan));

        Assert.Equal(linkAfterScan, view.LinkAfterScan);
        var load = await options.LoadReportedAsync(TestCt);
        Assert.True(load.Bound);
        Assert.Equal(linkAfterScan, load.Options.LinkAfterScan is not null);
    }

    [Fact]
    public async Task AReplacementIsWrittenAsTheKeyItCarries()
    {
        var (_, options) = await SeededAsync();
        var view = await SaveAsync(
            options, Saving(StoredAddress, KeyWriteSignal.Replace, "a-new-key"));

        Assert.True(view.Connection.KeyIsSet);
        Assert.Equal(
            new WhisparrStoredConnection(StoredAddress, "a-new-key"), _tables.StoredConnection());
    }

    [Fact]
    public async Task TurningLinkingAfterAScanOnStampsTheSaveAndTurningItOffForgetsIt()
    {
        var (_, options) = await SeededAsync();

        var on = await SaveAsync(options, new WhisparrSyncSettingsSaveRequest(null, LinkAfterScan: true));
        Assert.True(on.LinkAfterScan);
        Assert.Equal(
            new LinkAfterScanMark { AddedAtUtc = Now, FileId = int.MaxValue },
            (await options.LoadAsync(TestCt)).LinkAfterScan);

        var reached = new LinkAfterScanMark { AddedAtUtc = Reached, FileId = 7 };
        await options.SaveAsync(
            await options.LoadAsync(TestCt) with { LinkAfterScan = reached }, TestCt);
        await SaveAsync(options, new WhisparrSyncSettingsSaveRequest(null, LinkAfterScan: true));
        Assert.Equal(reached, (await options.LoadAsync(TestCt)).LinkAfterScan);

        var off = await SaveAsync(options, new WhisparrSyncSettingsSaveRequest(null, LinkAfterScan: false));
        Assert.False(off.LinkAfterScan);
        Assert.Null((await options.LoadAsync(TestCt)).LinkAfterScan);
    }

    // The competing writer is the production secret-position write, which a delivery arriving
    // during a registration performs. It lands on the connection record this handler read before
    // its outbound call.
    [Fact]
    public async Task ARegistrationKeepsAWriteCommittedWhileItWasInFlight()
    {
        var (_, options) = await SeededAsync();
        using var gate = new OptionsWriteGate(NullLogger<OptionsWriteGate>.Instance);
        _tables.Holding(StoredAddress, StoredKey);

        var view = await RegisterAsync(
            options,
            gate,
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
    //
    // A host that publishes no configuration gives no grounds to report a risk.
    [Theory]
    [InlineData(false, false)]
    [InlineData(true, true)]
    [InlineData(null, true)]
    public async Task ARegistrationGoesAheadAndReportsWhetherCoveMightLockItselfDown(
        bool? signInOn, bool registrationIsSafe)
    {
        var (_, options) = await SeededAsync();
        using var gate = new OptionsWriteGate(NullLogger<OptionsWriteGate>.Instance);
        var lockdown = new HostLockdownPort(
            signInOn is { } enabled ? new CoveConfiguration { Auth = { Enabled = enabled } } : null);

        _tables.Holding(StoredAddress, StoredKey);

        var view = await RegisterAsync(
            options,
            gate,
            DeliveringDuringTheCreate(options, gate, CallbackSecretPosition.OutOfBand),
            lockdown);

        Assert.Equal(registrationIsSafe, view.RegistrationIsSafe);
        Assert.Equal(RegistrationStatus.Registered, view.Status);
    }

    private static CancellationToken TestCt => TestContext.Current.CancellationToken;

    private static FakePrincipalAccessor Configure()
        => FakePrincipalAccessor.WithPermissions(Permissions.ExtensionsConfigure);

    private async Task<WhisparrSyncSettingsView> ReadAsync(
        OptionsStore options, FakePrincipalAccessor principal)
        => ValueOf<WhisparrSyncSettingsView>(
            await global::WhisparrSync.WhisparrSync.ReadSettingsAsync(
                principal, options, _tables.Credentials, TestCt));

    private static WhisparrSyncSettingsSaveRequest Saving(
        string address, KeyWriteSignal signal, string? apiKey)
        => new(new WhisparrSyncConnectionSaveRequest(address, signal, apiKey));

    private static WhisparrSyncSettingsSaveRequest Choosing(
        QualityProfileChoice? profile, string? rootFolder, string? listsFrom = StoredAddress)
        => new(null, QualityProfile: profile, RootFolder: rootFolder, AddChoicesAddress: listsFrom);

    private async Task<WhisparrSyncSettingsView> SaveAsync(
        OptionsStore options, WhisparrSyncSettingsSaveRequest request)
        => (await SaveReportedAsync(options, request)).Settings;

    private async Task<WhisparrSyncSettingsSaveResult> SaveReportedAsync(
        OptionsStore options, WhisparrSyncSettingsSaveRequest request)
    {
        using var gate = new OptionsWriteGate(NullLogger<OptionsWriteGate>.Instance);
        var whisparr = new NamingInstance().Access(options, _tables.Credentials);
        return ValueOf<WhisparrSyncSettingsSaveResult>(
            await global::WhisparrSync.WhisparrSync.SaveSettingsAsync(
                request,
                Configure(),
                whisparr,
                gate,
                new FixedClock(Now),
                RenamerHost.WithoutRenamer().Renaming(whisparr, gate),
                TestCt));
    }

    private async Task<CallbackView> RegisterAsync(
        OptionsStore options,
        OptionsWriteGate gate,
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
                    _tables.Secrets,
                    lockdown ?? new HostLockdownPort(null),
                    new FixedClock(Now)),
                new CallbackRegistering(
                    gate,
                    _tables.Credentials,
                    notifications,
                    new RegistrationGate(),
                    () => []),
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
                    ct => global::WhisparrSync.WhisparrSync.RecordDeliveryAsync(
                        options, gate, position, null, ct))),
            "/api/extensions/" + ExtensionId + "/callback",
            NullLogger<NotificationPort>.Instance);

    // Reads what the store holds and fails every write.
    private sealed class RefusingWrites(IExtensionStore held) : IExtensionStore
    {
        public Task<string?> GetAsync(string key, CancellationToken ct = default) => held.GetAsync(key, ct);

        public Task SetAsync(string key, string value, CancellationToken ct = default)
            => throw new IOException("the store is down");

        public Task DeleteAsync(string key, CancellationToken ct = default)
            => throw new IOException("the store is down");

        public Task<Dictionary<string, string>> GetAllAsync(CancellationToken ct = default)
            => held.GetAllAsync(ct);
    }

    // A connection that has been tested once.
    private static async Task<(FakeStore Store, OptionsStore Options)> SeededAsync()
    {
        var store = new FakeStore();
        var options = new OptionsStore(store, NullLogger.Instance);
        await options.SaveAsync(
            new WhisparrSyncOptions
            {
                Connection = new WhisparrSyncConnection
                {
                    RecordedVersion = "5.0.0.320",
                    LastReachableAtUtc = Reached,
                },
            },
            TestCt);

        store.GetKeys.Clear();
        return (store, options);
    }
}
