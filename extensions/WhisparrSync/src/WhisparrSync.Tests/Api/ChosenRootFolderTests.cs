using Cove.Core.Auth;
using Cove.Plugins;
using Microsoft.Extensions.Logging.Abstractions;
using WhisparrSync.Contracts;
using WhisparrSync.Options;
using WhisparrSync.Tests.TestSupport;
using static Cove.Extensions.Shared.Testing.HttpResultUnwrap;

namespace WhisparrSync.Tests.Api;

// Every case starts from a store and a credential port of its own, so a case that writes cannot
// change what another one reads.
public sealed class ChosenRootFolderTests : IDisposable
{
    private const string StoredKey = "3f3f3f3f3f3f3f3f3f3f3f3f3f3f3f3f";
    private const string StoredAddress = "http://whisparr:6969";
    private const string OtherAddress = "http://whisparr-somewhere-else:6969";
    private static readonly DateTimeOffset Reached = new(2026, 5, 1, 12, 0, 0, TimeSpan.Zero);
    private static readonly DateTimeOffset Now = new(2026, 6, 1, 12, 0, 0, TimeSpan.Zero);

    private readonly ExtensionTables _tables = new();

    public void Dispose() => _tables.Dispose();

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
