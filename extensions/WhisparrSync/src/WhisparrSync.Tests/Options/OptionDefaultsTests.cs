using WhisparrSync.Contracts;
using WhisparrSync.Options;
using WhisparrSync.Tests.TestSupport;

namespace WhisparrSync.Tests.Options;

// Each expected default is written out by hand, because a value read off the record under test
// would agree with it after a change.
public sealed class OptionDefaultsTests
{
    [Fact]
    public void TheCallbackHostIsBlankByDefault()
        => Assert.Equal("", new WhisparrSyncOptions().CallbackHost);

    [Fact]
    public void TheUpgradeBehaviorDefaultsToAdd()
        => Assert.Equal(UpgradeBehavior.Add, new WhisparrSyncOptions().UpgradeBehavior);

    [Fact]
    public void TheDeletedFileBehaviorDefaultsToUnmonitor()
        => Assert.Equal(DeletedFileBehavior.Unmonitor, new WhisparrSyncOptions().DeletedFileBehavior);

    [Fact]
    public void ThePerformersInWhisparrDefaultToThoseInScenesYouOwn()
        => Assert.Equal(PerformersInWhisparr.InScenesYouOwn, new WhisparrSyncOptions().PerformersInWhisparr);

    [Fact]
    public void ThereAreNoRefusalsByDefault()
        => Assert.Empty(new WhisparrSyncOptions().InstanceSettings.ImportRefusals);

    [Fact]
    public async Task AnUnsetCallbackHostFallsBackToTheRequestHost()
    {
        await using var host = await WhisparrSyncHost.StartAsync();

        var callback = await host.GetAsync<CallbackView>("callback/status");

        Assert.Equal("http://localhost" + host.Route("callback"), callback.RegisteredAddress);
    }

    // A save that rebuilt the record from the request would reset the user's other settings and
    // discard the import state.
    [Theory]
    [MemberData(nameof(ConnectionSaves))]
    public async Task ASaveChangesOnlyTheSettingsItNames(
        WhisparrSyncSettingsSaveRequest save)
    {
        await using var host = await WhisparrSyncHost.StartAsync();
        var configured = (await host.StoredOptionsAsync()) with
        {
            CallbackHost = "http://cove.example:8080",
            UpgradeBehavior = UpgradeBehavior.Replace,
            DeletedFileBehavior = DeletedFileBehavior.Exclude,
            PerformersInWhisparr = PerformersInWhisparr.InEveryScene,
            RecordsContained = 2,
            InstanceSettings = new()
            {
                ImportRefusals =
                [
                    new ImportRootRefusals
                    {
                        Root = "/whisparr/media",
                        CountSinceLastSuccess = 4,
                        NewestPaths =
                        [
                            new ImportRefusalEntry
                            {
                                Path = "/whisparr/media/scene/file.mp4",
                                Cause = ImportRefusalCause.NotFoundUnderAnyRoot,
                            },
                        ],
                    },
                ],
            },
        };
        await host.StoreOptionsAsync(configured);

        await host.PutAsync<WhisparrSyncSettingsSaveResult>("settings", save);

        var after = await host.StoredOptionsAsync();
        Assert.Equal(
            WhisparrSyncOptions.Persisted(configured with { Connection = null }),
            WhisparrSyncOptions.Persisted(after with { Connection = null }));
    }

    public static TheoryData<WhisparrSyncSettingsSaveRequest> ConnectionSaves()
        => new(
            new WhisparrSyncSettingsSaveRequest(null),
            new WhisparrSyncSettingsSaveRequest(
                new WhisparrSyncConnectionSaveRequest(WhisparrDouble.Address, KeyWriteSignal.Replace, "k")),
            new WhisparrSyncSettingsSaveRequest(
                new WhisparrSyncConnectionSaveRequest("http://whisparr-elsewhere:6969", KeyWriteSignal.Clear, null)));
}
