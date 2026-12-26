using System.Reflection;
using Cove.Plugins;
using Microsoft.AspNetCore.Http.Metadata;
using Microsoft.Extensions.DependencyInjection;
using WhisparrSync.Contracts;
using WhisparrSync.Tests.TestSupport;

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
