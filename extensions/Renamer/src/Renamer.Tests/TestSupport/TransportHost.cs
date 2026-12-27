using Cove.Core.Auth;
using Cove.Core.Events;
using Cove.Core.Interfaces;
using Cove.Plugins;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Routing;
using Microsoft.AspNetCore.TestHost;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;

namespace Renamer.Tests.TestSupport;

// The extension's routes over real HTTP. Use it for anything about the wire, because a handler called
// directly skips the binding of the request.
public sealed class TransportHost : IAsyncDisposable
{
    public const string BaseRoute = "/api/extensions/com.alextomas955.renamer";

    private readonly WebApplication _app;
    private readonly DbContext _db;
    private readonly RecordingJobService _jobs;

    // Request paths start at BaseRoute.
    public HttpClient Client { get; }

    // The pattern as written, such as /job-status/{jobId}.
    public IReadOnlyList<(string Method, string Pattern)> MountedRoutes { get; }

    public IReadOnlyList<RouteEndpoint> Endpoints { get; }

    public int EnqueuedJobs => _jobs.Enqueued.Count;

    private TransportHost(
        WebApplication app,
        HttpClient client,
        DbContext db,
        RecordingJobService jobs,
        IReadOnlyList<RouteEndpoint> endpoints)
    {
        _app = app;
        Client = client;
        _db = db;
        _jobs = jobs;
        Endpoints = endpoints;
        MountedRoutes = [.. endpoints.SelectMany(endpoint =>
            (endpoint.Metadata.GetMetadata<HttpMethodMetadata>()?.HttpMethods ?? Array.Empty<string>())
                .Select(method => (Method: method, Pattern: endpoint.RoutePattern.RawText ?? string.Empty)))];
    }

    public static async Task<TransportHost> BootAsync(
        ICurrentPrincipalAccessor principal, IExtensionStore? store = null)
    {
        var db = await CoveContextFactory.CreateSqliteContextAsync();

        var builder = WebApplication.CreateSlimBuilder();
        builder.WebHost.UseTestServer();
        builder.Services.AddSingleton(principal);
        builder.Services.AddSingleton(db);
        var jobs = new RecordingJobService();
        builder.Services.AddSingleton<IJobService>(jobs);
        builder.Services.AddSingleton<IAuthorizationService>(new RecordingAuthorizationService());
        builder.Services.AddSingleton<IEventBus>(new CapturingEventBus());
        builder.Services.AddExtensionScopes();
        builder.Services.AddRouting();

        var ext = RenamerFixture.Create();
        ((IStatefulExtension)ext).SetStore(store ?? new FakeStore());
        builder.Services.AddShipped(ext);

        var app = builder.Build();
        // The undo endpoints open a scope of their own, which exists only after this.
        await ext.InitializeAsync(app.Services);
        ext.MapEndpoints(app);
        await app.StartAsync();

        var endpoints = ((IEndpointRouteBuilder)app).DataSources
            .SelectMany(source => source.Endpoints)
            .OfType<RouteEndpoint>()
            .ToArray();

        return new TransportHost(app, app.GetTestClient(), db, jobs, endpoints);
    }

    public async ValueTask DisposeAsync()
    {
        await _app.StopAsync();
        await _app.DisposeAsync();
        await _db.DisposeAsync();
    }
}
