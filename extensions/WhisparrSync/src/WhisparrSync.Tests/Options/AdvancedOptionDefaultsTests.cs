using WhisparrSync.Contracts;
using WhisparrSync.Options;
using WhisparrSync.Tests.TestSupport;

namespace WhisparrSync.Tests.Options;

// The options the settings page has no control for. Each expected default is written out by hand,
// because a value read back off the record under test would agree with it after someone changes it.
public sealed class AdvancedOptionDefaultsTests
{
    [Fact]
    public void TheDefaultMonitorScopeIsFutureScenes()
        => Assert.Equal(MonitorScope.FutureScenes, new WhisparrSyncOptions().DefaultMonitorScope);

    // A blank endpoint means the provider's standard address.
    [Fact]
    public void BothMetadataProviderEndpointsAreBlankByDefault()
    {
        var endpoints = new WhisparrSyncOptions().MetadataProviderEndpoints;

        Assert.Equal("", endpoints.StashDb);
        Assert.Equal("", endpoints.ThePornDb);
    }

    [Fact]
    public void TheCallbackHostIsBlankByDefault()
        => Assert.Equal("", new WhisparrSyncOptions().CallbackHost);

    // Add means a redelivery naming a different file attaches it and touches nothing else.
    [Fact]
    public void TheUpgradeBehaviorDefaultsToAdd()
        => Assert.Equal(UpgradeBehavior.Add, new WhisparrSyncOptions().UpgradeBehavior);

    [Fact]
    public void ThePerformersInWhisparrDefaultToThoseInScenesYouOwn()
        => Assert.Equal(PerformersInWhisparr.InScenesYouOwn, new WhisparrSyncOptions().PerformersInWhisparr);

    [Fact]
    public void TheBackstopIntervalDefaultsToFifteenMinutes()
    {
        Assert.Equal(900, new WhisparrSyncOptions().BackstopIntervalSeconds);
        Assert.Equal(TimeSpan.FromMinutes(15), new WhisparrSyncOptions().BackstopInterval);
    }

    [Fact]
    public void ThereAreNoRefusalsByDefault()
        => Assert.Empty(new WhisparrSyncOptions().InstanceSettings.ImportRefusals);

    // The default is blank, so the address Whisparr is given is the one the request came in on.
    [Fact]
    public async Task AnUnsetCallbackHostFallsBackToTheRequestHost()
    {
        await using var host = await WhisparrSyncHost.StartAsync();

        var callback = await host.GetAsync<CallbackView>("callback/status");

        Assert.Equal("http://localhost" + host.Route("callback"), callback.RegisteredAddress);
    }

    // The page submits no value for any of them. A save that rebuilt the record from the request
    // would return an operator's settings to their defaults and discard the import state with them.
    [Theory]
    [MemberData(nameof(SavesThePageCanSubmit))]
    public async Task ASettingsSaveLeavesEveryOptionThePageHasNoControlForAlone(
        WhisparrSyncSettingsSaveRequest save)
    {
        await using var host = await WhisparrSyncHost.StartAsync();
        var configured = (await host.StoredOptionsAsync()) with
        {
            DefaultMonitorScope = MonitorScope.AllScenes,
            MetadataProviderEndpoints = new MetadataProviderEndpoints { StashDb = "http://provider.invalid/graphql" },
            CallbackHost = "http://cove.example:8080",
            UpgradeBehavior = UpgradeBehavior.Replace,
            PerformersInWhisparr = PerformersInWhisparr.InEveryScene,
            BackstopIntervalSeconds = 60,
            ImportHealth = new ImportHealthAggregate { RecordsContained = 2 },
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

        // The connection is what the page does submit.
        var after = await host.StoredOptionsAsync();
        Assert.Equal(
            WhisparrSyncOptions.Persisted(configured with { Connection = null }),
            WhisparrSyncOptions.Persisted(after with { Connection = null }));
    }

    public static TheoryData<WhisparrSyncSettingsSaveRequest> SavesThePageCanSubmit()
        => new(
            new WhisparrSyncSettingsSaveRequest(null),
            new WhisparrSyncSettingsSaveRequest(
                new WhisparrSyncConnectionSaveRequest(WhisparrDouble.Address, KeyWriteSignal.Replace, "k")),
            new WhisparrSyncSettingsSaveRequest(
                new WhisparrSyncConnectionSaveRequest("http://whisparr-elsewhere:6969", KeyWriteSignal.Clear, null)));
}
