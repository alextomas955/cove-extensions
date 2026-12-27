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
/// a request runs is always the one this host's own extension mapped. The routes of a group are built
/// together, by the first request to one of them.
/// </remarks>
internal sealed class HostRoutes(IServiceProvider services) : EndpointDataSource, IEndpointRouteBuilder
{
    private static readonly Lock Gate = new();
    private static IReadOnlyList<Described>? _described;

    private readonly List<Lazy<IReadOnlyList<Endpoint>>> _mapped = [];
    private IReadOnlyList<Endpoint>? _endpoints;

    public IServiceProvider ServiceProvider { get; } = services;

    // Reads as empty, so the framework adds a source for each route rather than one for them all.
    public ICollection<EndpointDataSource> DataSources => new EachOnItsOwn(_mapped);

    public override IReadOnlyList<Endpoint> Endpoints => _endpoints ??= [.. Describe().Select(BuiltLate)];

    public override IChangeToken GetChangeToken() => new CancellationChangeToken(CancellationToken.None);

    public IApplicationBuilder CreateApplicationBuilder() => new ApplicationBuilder(ServiceProvider);

    private RouteEndpoint BuiltLate(Described described)
        => new(
            context => _mapped[described.Source].Value[described.At].RequestDelegate!(context),
            described.Route.RoutePattern,
            described.Route.Order,
            described.Route.Metadata,
            described.Route.DisplayName);

    private IReadOnlyList<Described> Describe()
    {
        lock (Gate)
        {
            return _described ??= [.. _mapped.SelectMany((source, index) => source.Value
                .Select((route, at) => new Described(index, at, (RouteEndpoint)route)))];
        }
    }

    // A source holds one route, or every route of a group.
    private sealed record Described(int Source, int At, RouteEndpoint Route);

    private sealed class EachOnItsOwn(List<Lazy<IReadOnlyList<Endpoint>>> mapped) : Collection<EndpointDataSource>
    {
        protected override void InsertItem(int index, EndpointDataSource item)
            => mapped.Add(new(() => item.Endpoints));
    }
}
