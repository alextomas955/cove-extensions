using Cove.Core.Interfaces;
using Microsoft.Extensions.DependencyInjection;
using WhisparrSync.Contracts;
using WhisparrSync.Tests.TestSupport;

namespace WhisparrSync.Tests.Api;

public sealed class HostConfigurationProbeTests
{
    [Fact]
    public async Task BothServicesOfCoveAreReportedWhereCoveOffersThem()
    {
        await using var host = await WhisparrSyncHost.StartAsync();

        var view = await host.GetAsync<HostConfigurationView>("host-configuration");

        Assert.Equal((true, true), (view.ScanServiceResolved, view.MetadataServerServiceResolved));
    }

    // Cove copies its services into this extension's container without everything they need, so one can
    // be there and throw. An extension that throws while it loads is turned off by Cove.
    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task AServiceOfCoveThatCannotBeHadIsReportedAndTheExtensionStillLoads(bool throws)
    {
        await using var host = await WhisparrSyncHost.StartAsync(alsoReplacing: services =>
        {
            services.AddScoped<IScanService>(_ => Missing<IScanService>());
            services.AddScoped<IMetadataServerService>(_ => Missing<IMetadataServerService>());
        });

        var view = await host.GetAsync<HostConfigurationView>("host-configuration");

        Assert.Equal((false, false), (view.ScanServiceResolved, view.MetadataServerServiceResolved));

        T Missing<T>() => throws ? throw new InvalidOperationException("cannot be made") : default!;
    }
}
