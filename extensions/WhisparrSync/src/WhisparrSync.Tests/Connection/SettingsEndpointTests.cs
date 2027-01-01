using WhisparrSync.Contracts;
using WhisparrSync.Options;
using WhisparrSync.Tests.TestSupport;
using WhisparrSync.Whisparr;

namespace WhisparrSync.Tests.Connection;

public sealed class SettingsEndpointTests
{
    private const string OtherAddress = "http://whisparr-somewhere-else:6969";

    private const string Version = WhisparrDouble.SupportedVersion;

    private static readonly DateTimeOffset Reached = new(2026, 5, 1, 12, 0, 0, TimeSpan.Zero);

    private static readonly DateTimeOffset Now = new(2026, 6, 1, 12, 0, 0, TimeSpan.Zero);

    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    // Cove lets any account that may configure an extension read its whole stored settings, so the key
    // is in neither the answer nor there.
    [Fact]
    public async Task TheSettingsSayThatAKeyIsSavedAndNeverWhichOne()
    {
        const string key = "a4b8c1d5e9f20738a4b8c1d5e9f20738";
        await using var host = await StartAsync();
        await SaveAsync(host, Saving(WhisparrDouble.Address, KeyWriteSignal.Replace, key));
        var writes = host.Store.SetCallCount;

        var view = await ReadAsync(host);
        var answered = await host.Http.GetStringAsync(host.Route("settings"), Ct);

        Assert.Equal(
            new WhisparrSyncConnectionSettingsView(WhisparrDouble.Address, true, Version, Reached), view.Connection);
        Assert.DoesNotContain(key, answered, StringComparison.OrdinalIgnoreCase);
        Assert.Equal(writes, host.Store.SetCallCount);
        var stored = string.Join('\n', (await host.Store.GetAllAsync(Ct)).Values);
        Assert.Contains(Version, stored, StringComparison.Ordinal);
        Assert.DoesNotContain(key, stored, StringComparison.OrdinalIgnoreCase);
        Assert.DoesNotContain("whisparr:6969", stored, StringComparison.OrdinalIgnoreCase);
    }

    // The next request to the new address would carry the key, and whoever may save settings cannot
    // read it. The version was read from the Whisparr at the old address.
    [Theory]
    [InlineData(KeyWriteSignal.Keep, null)]
    [InlineData(KeyWriteSignal.Replace, "")]
    public async Task ASaveThatMovesTheAddressDropsTheKeyAndWhatTheOldWhisparrSaid(
        KeyWriteSignal signal, string? submitted)
    {
        await using var host = await StartAsync();

        var view = (await SaveAsync(host, Saving(OtherAddress, signal, submitted))).Settings;

        Assert.Equal(new WhisparrSyncConnectionSettingsView(OtherAddress, false, null, null), view.Connection);
        Assert.Equal((OtherAddress, ""), await host.StoredConnectionAsync());
    }

    [Theory]
    [InlineData(WhisparrDouble.Address)]
    [InlineData(WhisparrDouble.Address + "/")]
    [InlineData("HTTP://WHISPARR:6969")]
    [InlineData("  " + WhisparrDouble.Address + "  ")]
    public async Task AnotherSpellingOfTheAddressIsNotAnotherWhisparr(string address)
    {
        await using var host = await StartAsync();

        var view = (await SaveAsync(host, Saving(address, KeyWriteSignal.Keep, null))).Settings;

        Assert.Equal((true, Version), (view.Connection.KeyIsSet, view.Connection.RecordedVersion));
        Assert.True(WhisparrBinding.IsSameAddress(WhisparrDouble.Address, view.Connection.Address));
    }

    // Cove lets any account that may configure an extension read its stored settings, and no request
    // carries what comes before the host.
    [Fact]
    public async Task AUserNameAndPasswordInAnAddressAreNeitherStoredNorAnswered()
    {
        await using var host = await StartAsync();
        const string typed = "http://ada:s3cret@whisparr:6969/base/";

        var view = (await SaveAsync(
            host, Saving(typed, KeyWriteSignal.Keep, null) with { WebAddress = typed })).Settings;

        const string kept = "http://whisparr:6969/base";
        Assert.Equal((kept, kept), (view.Connection.Address, view.WebAddress));
        Assert.Equal(kept, (await host.StoredConnectionAsync())?.Address);
        Assert.Equal(kept, (await host.StoredOptionsAsync()).WhisparrWebAddress);
    }

    [Theory]
    [InlineData(KeyWriteSignal.Keep, null, WhisparrDouble.ApiKey)]
    [InlineData(KeyWriteSignal.Replace, null, WhisparrDouble.ApiKey)]
    [InlineData(KeyWriteSignal.Replace, "", WhisparrDouble.ApiKey)]
    [InlineData(KeyWriteSignal.Replace, "   ", WhisparrDouble.ApiKey)]
    [InlineData(KeyWriteSignal.Replace, "a-new-key", "a-new-key")]
    [InlineData(KeyWriteSignal.Clear, null, "")]
    public async Task ASaveKeepsTheKeyUnlessItCarriesAnotherOrClearsIt(
        KeyWriteSignal signal, string? submitted, string kept)
    {
        await using var host = await StartAsync();

        var view = (await SaveAsync(host, Saving(WhisparrDouble.Address, signal, submitted))).Settings;

        Assert.Equal(kept.Length > 0, view.Connection.KeyIsSet);
        Assert.Equal((WhisparrDouble.Address, kept), await host.StoredConnectionAsync());
    }

    [Fact]
    public async Task AChosenProfileIsKeptUntilASaveClearsIt()
    {
        await using var host = await StartAsync();
        var films = new QualityProfileChoice(7, "HD Films");
        Assert.Null((await ReadAsync(host)).QualityProfile);

        Assert.Equal(films, (await SaveAsync(host, Choosing(films))).Settings.QualityProfile);

        // A save from another part of the page names no profile, and the connection form can be saved
        // with the address unchanged.
        await SaveAsync(host, new(null, UpgradeBehavior: UpgradeBehavior.Replace));
        await SaveAsync(host, Saving(WhisparrDouble.Address, KeyWriteSignal.Keep, null));
        Assert.Equal(films, (await ReadAsync(host)).QualityProfile);

        Assert.Null((await SaveAsync(host, Choosing(new(0, "")))).Settings.QualityProfile);
    }

    // A profile is known by its id in the Whisparr at the old address, the one in the same save too.
    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task ASaveThatMovesTheAddressClearsTheChosenProfile(bool namedInTheSameSave)
    {
        await using var host = await StartAsync();
        var chosen = Choosing(new(7, "HD Films"));
        await SaveAsync(host, chosen);
        var moving = Saving(OtherAddress, KeyWriteSignal.Keep, null);

        var result = await SaveAsync(
            host, namedInTheSameSave ? chosen with { Connection = moving.Connection } : moving);

        Assert.Null(result.Settings.QualityProfile);
        Assert.Equal(namedInTheSameSave, result.QualityProfileRefused);
    }

    // The other page still shows the profiles of the Whisparr that was connected when it was opened.
    // An id from them can be another profile in this one.
    [Theory]
    [InlineData(OtherAddress, true)]
    [InlineData(null, true)]
    [InlineData(WhisparrDouble.Address + "/", false)]
    public async Task AProfileIsStoredOnlyWhereItsListCameFromTheConnectedWhisparr(
        string? listFrom, bool refused)
    {
        await using var host = await StartAsync();
        var kept = new QualityProfileChoice(4, "Ultra-HD");
        await SaveAsync(host, Choosing(kept));

        var films = new QualityProfileChoice(7, "HD Films");
        var result = await SaveAsync(
            host, Choosing(films, listFrom) with { UpgradeBehavior = UpgradeBehavior.Replace });

        Assert.Equal(refused, result.QualityProfileRefused);
        Assert.Equal(refused ? kept : films, result.Settings.QualityProfile);
        Assert.Equal(UpgradeBehavior.Replace, result.Settings.UpgradeBehavior);
    }

    // The address and the key are saved first and in another table, so a save can fail between the
    // two. The next save then moves no address.
    [Fact]
    public async Task ASaveThatFailsAfterTheAddressMovedLeavesNoProfileOfTheOldWhisparrInForce()
    {
        await using var host = await StartAsync();
        await SaveAsync(host, Choosing(new(7, "HD Films")));
        var moving = Saving(OtherAddress, KeyWriteSignal.Replace, "a-new-key");

        host.Store.Writing = _ => throw new IOException("Cove's store is down.");
        await Assert.ThrowsAsync<IOException>(() => SaveAsync(host, moving));
        host.Store.Writing = _ => Task.CompletedTask;

        Assert.Equal(OtherAddress, (await host.StoredConnectionAsync())?.Address);
        Assert.Null((await ReadAsync(host)).QualityProfile);
        Assert.Null((await SaveAsync(host, moving)).Settings.QualityProfile);
    }

    // The log tells the user to save the settings again, so that save has to be written whether or
    // not it changes a default.
    [Theory]
    [InlineData(NewVideoBehavior.Link)]
    [InlineData(NewVideoBehavior.DoNothing)]
    public async Task ASaveReplacesStoredSettingsThatCannotBeRead(NewVideoBehavior chosen)
    {
        const string unreadable = """{"upgradeBehavior":"every so often"}""";
        await using var host = await WhisparrSyncHost.StartAsync();
        await host.StoreBlobAsync(unreadable);

        var view = (await SaveAsync(host, new(null, NewVideoBehavior: chosen))).Settings;

        Assert.Equal(chosen, view.NewVideoBehavior);
        Assert.NotEqual(unreadable, await host.StoredBlobAsync());
        Assert.Equal(chosen, (await ReadAsync(host)).NewVideoBehavior);
    }

    // Files added before the setting was turned on are not its to link. A later save of either choice keeps
    // how far the job has come.
    [Theory]
    [InlineData(NewVideoBehavior.Link, NewVideoBehavior.AddAndLink)]
    [InlineData(NewVideoBehavior.AddAndLink, NewVideoBehavior.Link)]
    public async Task TurningTheWorkForNewVideosOnMarksWhereItStartsAndTurningItOffForgetsIt(
        NewVideoBehavior first, NewVideoBehavior other)
    {
        await using var host = await StartAsync();

        Assert.Equal(first, (await ChooseAsync(first)).NewVideoBehavior);
        Assert.Equal(
            new LinkAfterScanMark
            {
                SinceUtc = Now,
                AddsMissing = first is NewVideoBehavior.AddAndLink,
                Files = new AddedFileCursor { AddedAtUtc = Now, FileId = int.MaxValue },
            },
            (await host.StoredOptionsAsync()).LinkAfterScan);

        var reached = LinkAfterScanMark.TurnedOnAt(Reached);
        await host.StoreOptionsAsync(await host.StoredOptionsAsync() with { LinkAfterScan = reached });
        Assert.Equal(other, (await ChooseAsync(other)).NewVideoBehavior);
        Assert.Equal(
            reached with { AddsMissing = other is NewVideoBehavior.AddAndLink },
            (await host.StoredOptionsAsync()).LinkAfterScan);

        Assert.Equal(
            NewVideoBehavior.DoNothing, (await ChooseAsync(NewVideoBehavior.DoNothing)).NewVideoBehavior);
        Assert.Null((await host.StoredOptionsAsync()).LinkAfterScan);

        async Task<WhisparrSyncSettingsView> ChooseAsync(NewVideoBehavior chosen)
            => (await SaveAsync(host, new(null, NewVideoBehavior: chosen))).Settings;
    }

    // A saved connection that was tested once.
    private static async Task<WhisparrSyncHost> StartAsync()
    {
        var host = await WhisparrSyncHost.StartAsync(clock: new MovableClock(Now));
        await host.StoreOptionsAsync(new WhisparrSyncOptions
        {
            Connection = new WhisparrSyncConnection
            {
                BackstopWatermarkUtc = Now,
                RecordedVersion = Version,
                LastReachableAtUtc = Reached,
            },
        });
        return host;
    }

    private static Task<WhisparrSyncSettingsView> ReadAsync(WhisparrSyncHost host)
        => host.GetAsync<WhisparrSyncSettingsView>("settings");

    private static Task<WhisparrSyncSettingsSaveResult> SaveAsync(
        WhisparrSyncHost host, WhisparrSyncSettingsSaveRequest request)
        => host.PutAsync<WhisparrSyncSettingsSaveResult>("settings", request);

    private static WhisparrSyncSettingsSaveRequest Saving(string address, KeyWriteSignal signal, string? apiKey)
        => new(new WhisparrSyncConnectionSaveRequest(address, signal, apiKey));

    private static WhisparrSyncSettingsSaveRequest Choosing(
        QualityProfileChoice profile, string? listFrom = WhisparrDouble.Address)
        => new(null, QualityProfile: profile, QualityProfileAddress: listFrom);
}
