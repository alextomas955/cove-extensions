using System.Reflection;
using Cove.Plugins;
using Microsoft.AspNetCore.Http.Metadata;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using WhisparrSync.Addressing;
using WhisparrSync.Callback;
using WhisparrSync.Connection;
using WhisparrSync.Contracts;
using WhisparrSync.Import;
using WhisparrSync.Linking;
using WhisparrSync.Missing;
using WhisparrSync.Providers;
using WhisparrSync.Setup;
using WhisparrSync.Tests.TestSupport;
using WhisparrSync.Whisparr;

namespace WhisparrSync.Tests.Invariants;

// Cove checks no registration when it builds the container, so a service that cannot be made is found
// by the first request or job that asks for it.
public sealed class CompositionTests
{
    private static readonly Assembly Product = typeof(global::WhisparrSync.WhisparrSync).Assembly;

    [Fact]
    public async Task EveryServiceTheExtensionRegistersCanBeMade()
    {
        var registered = new List<Type>();
        await using var host = await WhisparrSyncHost.StartAsync(alsoReplacing: services => registered.AddRange(
            services.Select(service => service.ServiceType).Where(type => type.Assembly == Product)));
        using var scope = host.CreateScope();

        Assert.NotEmpty(registered);
        Assert.All(registered, type => Assert.NotNull(scope.ServiceProvider.GetRequiredService(type)));
    }

    // Each holds what a later request, or the worker, reads. One for each scope would hold nothing.
    [Theory]
    [InlineData(typeof(SerialGate<ImportWebhook>))]
    [InlineData(typeof(RunningWebhookTests))]
    [InlineData(typeof(SerialGate<ImportCore>))]
    [InlineData(typeof(SerialGate<SettingChange>))]
    [InlineData(typeof(SerialGate<OptionsWriter>))]
    [InlineData(typeof(SerialGate<WhisparrInstance>))]
    [InlineData(typeof(MetadataSourcePort))]
    [InlineData(typeof(ReportedRootCache))]
    [InlineData(typeof(BackstopRefusalTrail))]
    [InlineData(typeof(InstanceCatalogueCache))]
    [InlineData(typeof(ProviderPacer))]
    [InlineData(typeof(ArrivedScenes))]
    [InlineData(typeof(AddedFilesLinkState))]
    public async Task WhatIsHeldBetweenRequestsIsOneObjectForAllOfThem(Type held)
    {
        await using var host = await WhisparrSyncHost.StartAsync();
        using var one = host.CreateScope();
        using var other = host.CreateScope();

        Assert.Same(one.ServiceProvider.GetRequiredService(held), other.ServiceProvider.GetRequiredService(held));
    }

    [Fact]
    public async Task TheCountAJobTookIsAnsweredToTheRequestThatFollows()
    {
        await using var host = await ExampleLibrary.StartAsync(held: true);

        await host.PostAsync<SyncEnqueued>("sync/preview");
        await host.RunJobsAsync();

        Assert.Equal(1, (await host.GetAsync<SyncPreviewRead>("sync/preview")).View?.AlreadyThere);
    }

    // Read from the shipped registrations alone, because the test host puts its own network below
    // them. A client without this handler sends the key wherever a redirect points.
    [Theory]
    [InlineData(WhisparrTransport.BoundedClient)]
    [InlineData(WhisparrTransport.StreamingClient)]
    public void EachClientOfWhisparrFollowsRedirectsThroughTheShippedHandlerAlone(string client)
    {
        var services = new ServiceCollection();
        services.AddLogging();
        WhisparrSyncFixture.Create().ConfigureServices(services, new ExtensionContext
        {
            Configuration = new ConfigurationBuilder().Build(),
            DataDirectory = string.Empty,
            CoveVersion = string.Empty,
        });
        using var shipped = services.BuildServiceProvider();

        var last = Assert.IsAssignableFrom<DelegatingHandler>(
            shipped.GetRequiredService<IHttpMessageHandlerFactory>().CreateHandler(client));
        while (last.InnerHandler is DelegatingHandler inner)
        {
            last = inner;
        }

        Assert.IsType<SameInstanceRedirectHandler>(last);
        Assert.False(Assert.IsType<SocketsHttpHandler>(last.InnerHandler).AllowAutoRedirect);
    }

    // The framework reads a handler's parameter from the request body where the container does not
    // hold its type, so a missing service leaves a route that builds and refuses every request.
    [Fact]
    public async Task NoRouteReadsAServiceFromTheRequestBody()
    {
        await using var host = await WhisparrSyncHost.StartAsync();
        var mounted = new ExtensionEndpointDataSource(new HostRoutes(host.Services), host.Extension.Id, host.Services);
        host.Extension.MapEndpoints(mounted);

        var bodies = mounted.MaterializeEndpoints()
            .Select(route => route.Metadata.GetMetadata<IAcceptsMetadata>()?.RequestType)
            .OfType<Type>()
            .ToList();

        Assert.NotEmpty(bodies);
        Assert.All(bodies, body => Assert.Equal(typeof(ConnectionTestRequest).Namespace, body.Namespace));
    }
}
