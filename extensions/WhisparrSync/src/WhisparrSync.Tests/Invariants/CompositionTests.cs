using System.Reflection;
using Cove.Plugins;
using Microsoft.AspNetCore.Http.Metadata;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Whisparr5.Net.Api;
using WhisparrSync.Contracts;
using WhisparrSync.Diagnostics;
using WhisparrSync.Import;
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
    [InlineData(typeof(GeneratedClientRegistry))]
    [InlineData(typeof(SerialGate<NotificationPort>))]
    [InlineData(typeof(SerialGate<ImportCore>))]
    [InlineData(typeof(SerialGate<SettingChange>))]
    [InlineData(typeof(MetadataSourcePort))]
    [InlineData(typeof(ReportedRootCache))]
    [InlineData(typeof(BackstopRefusalTrail))]
    [InlineData(typeof(InstanceCatalogueCache))]
    [InlineData(typeof(ProviderPacer))]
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

    // Read from the shipped registrations alone, because the host puts its own network below them. A
    // client without this handler sends the key wherever a redirect points, and one with the
    // framework's own time limit gives up on a read of a large library.
    [Fact]
    public void EachClientOfWhisparrFollowsRedirectsThroughTheShippedHandlerAlone()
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
        using var generated = shipped.GetRequiredService<GeneratedClientRegistry>()
            .Reach(new WhisparrTarget(new Uri(WhisparrDouble.Address), WhisparrDouble.ApiKey));

        AssertRedirectsAreTheShippedHandlers(
            generated.Api<IHttpMessageHandlerFactory>().CreateHandler(typeof(ISystemApi).FullName!));
        AssertRedirectsAreTheShippedHandlers(
            shipped.GetRequiredService<IHttpMessageHandlerFactory>().CreateHandler(nameof(WhisparrTransport)));
        Assert.Equal(
            WhisparrTransport.LibraryReadTimeout,
            shipped.GetRequiredService<IHttpClientFactory>().CreateClient(nameof(WhisparrTransport)).Timeout);
    }

    private static void AssertRedirectsAreTheShippedHandlers(HttpMessageHandler client)
    {
        var last = Assert.IsAssignableFrom<DelegatingHandler>(client);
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
