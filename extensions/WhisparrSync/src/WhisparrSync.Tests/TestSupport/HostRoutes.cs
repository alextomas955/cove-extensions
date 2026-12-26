using System.Collections.ObjectModel;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Routing;
using Microsoft.Extensions.Primitives;

namespace WhisparrSync.Tests.TestSupport;

/// <summary>The routes one extension mounts, each built when a request first reaches it.</summary>
/// <remarks>
/// Building a route compiles its handler, and building all of them is most of what a host costs. The
/// patterns and the declarations do not differ between two hosts, so those are read once. The handler
/// a request runs is always the one this host's own extension mapped.
/// </remarks>
internal sealed class HostRoutes(IServiceProvider services) : EndpointDataSource, IEndpointRouteBuilder
{
    private static readonly Lock Gate = new();
    private static IReadOnlyList<RouteEndpoint>? _described;

    private readonly List<EndpointDataSource> _mapped = [];
    private IReadOnlyList<Endpoint>? _endpoints;

    public IServiceProvider ServiceProvider { get; } = services;

    // Reads as empty, so the framework adds a source for each route rather than one for them all.
    public ICollection<EndpointDataSource> DataSources => new EachOnItsOwn(_mapped);

    public override IReadOnlyList<Endpoint> Endpoints => _endpoints ??= [.. Described().Select(BuiltLate)];

    public override IChangeToken GetChangeToken() => new CancellationChangeToken(CancellationToken.None);

    public IApplicationBuilder CreateApplicationBuilder() => new ApplicationBuilder(ServiceProvider);

    private RouteEndpoint BuiltLate(RouteEndpoint described, int at)
    {
        var own = new Lazy<RequestDelegate>(() => _mapped[at].Endpoints[0].RequestDelegate!);
        return new RouteEndpoint(
            context => own.Value(context),
            described.RoutePattern,
            described.Order,
            described.Metadata,
            described.DisplayName);
    }

    private IReadOnlyList<RouteEndpoint> Described()
    {
        lock (Gate)
        {
            return _described ??= [.. _mapped.Select(route => (RouteEndpoint)route.Endpoints[0])];
        }
    }

    private sealed class EachOnItsOwn(List<EndpointDataSource> mapped) : Collection<EndpointDataSource>
    {
        protected override void InsertItem(int index, EndpointDataSource item) => mapped.Add(item);
    }
}
