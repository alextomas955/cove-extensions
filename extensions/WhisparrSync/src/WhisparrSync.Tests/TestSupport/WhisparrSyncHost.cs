using System.Net.Http.Json;
using System.Runtime.CompilerServices;
using System.Text.Json;
using Cove.Core.Auth;
using Cove.Core.Interfaces;
using Cove.Data;
using Cove.Plugins;
using Cove.Sdk;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Http.Features;
using Microsoft.AspNetCore.Routing;
using Microsoft.AspNetCore.TestHost;
using Microsoft.Data.Sqlite;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;
using Microsoft.Extensions.Http;
using Microsoft.Extensions.Logging;
using WhisparrSync.Connection;
using WhisparrSync.Identity;
using WhisparrSync.Options;
using WhisparrSync.Whisparr;

namespace WhisparrSync.Tests.TestSupport;

/// <summary>The extension as Cove runs it: its own registrations, in Cove's own
/// container.</summary>
/// <remarks>
/// <para>
/// Cove's <see cref="ExtensionServiceOverlay"/> builds the container from the shipped
/// ConfigureServices, and every request and job runs in a scope of it. What lies outside the
/// extension is replaced: the database, the network, Cove's job list and importer, the clock, and
/// who is asking.
/// </para>
/// <para>
/// Cove also refuses a caller before a handler runs. That step is left out, so a refusal here is
/// the handler's own.
/// </para>
/// </remarks>
internal sealed partial class WhisparrSyncHost : IAsyncDisposable
{
    /// <summary>How long a case waits for what a working run does at once.</summary>
    /// <remarks>Long, because a machine that runs several suites takes far longer than a free one.</remarks>
    public static readonly TimeSpan Budget = TimeSpan.FromMinutes(2);

    // One object for the whole run. Cove builds its database model again for each new one.
    [ModuleInitializer]
    internal static void AddTheTablesToCovesModel()
        => CoveContext.SetDataExtensions([WhisparrSyncFixture.Create()]);

    private readonly SqliteConnection _keptOpen;
    private readonly DbContextOptions<CoveContext> _ownDatabase;
    private readonly WebApplication _app;
    private readonly ExtensionServiceOverlay _overlay;
    private readonly Action<IServiceCollection> _replacing;

    private WhisparrSyncHost(
        WebApplication app, SqliteConnection keptOpen, TimeProvider clock, Action<IServiceCollection>? alsoReplacing)
    {
        _app = app;
        _keptOpen = keptOpen;
        _ownDatabase = new DbContextOptionsBuilder<CoveContext>().UseHostDatabase(keptOpen.ConnectionString).Options;
        Library = new LibrarySeed(NewContext);
        Scans = new RecordingScanService(Library);
        ((IStatefulExtension)Extension).SetStore(Store);

        var services = new ServiceCollection();
        services.AddLogging(logging => logging.SetMinimumLevel(LogLevel.Debug).AddProvider(Log));
        services.AddDbContext<CoveContext>(options => options.UseHostDatabase(keptOpen.ConnectionString));
        services.AddScoped<DbContext>(scope => scope.GetRequiredService<CoveContext>());
        services.AddScoped<IAuthorizationService>(_ => Authorization);
        services.AddSingleton<ICurrentPrincipalAccessor, CurrentPrincipalAccessor>();
        services.AddSingleton(Configuration);
        services.AddSingleton(app.Lifetime);
        services.AddSingleton(Renamer.Manager);
        services.AddSingleton<IJobService>(Jobs);
        services.AddScoped<IScanService>(_ => Scans);
        services.AddScoped<IMetadataServerService>(_ => Metadata);
        services.AddSingleton<IIdentifyService>(Research);
        Cove = services.BuildServiceProvider();
        Research.Asking = Cove.GetRequiredService<ICurrentPrincipalAccessor>();

        _overlay = new ExtensionServiceOverlay(Cove, [.. services], null);
        _replacing = contributed =>
        {
            ReplaceTheNetwork(contributed);
            contributed.Replace(ServiceDescriptor.Singleton(clock));
            contributed.AddSingleton(root => new ContainerRoot(root));
            alsoReplacing?.Invoke(contributed);
        };
        Services = BuildTheContainer();
    }

    public global::WhisparrSync.WhisparrSync Extension { get; } = WhisparrSyncFixture.Create();

    public WhisparrDouble Whisparr { get; } = new();

    public LibrarySeed Library { get; }

    public FakeStore Store { get; } = new();

    public CoveConfiguration Configuration { get; }
        = TestProviderCatalogues.Configured("https://stashdb.org/graphql");

    public RenamerHost Renamer { get; } = new();

    public RecordingJobService Jobs { get; } = new();

    public RecordingScanService Scans { get; }

    public RecordingMetadataServerService Metadata { get; } = new();

    public RecordingIdentifyService Research { get; } = new();

    /// <summary>What Cove hides from the caller. Cove asks its own database, in Postgres's language.</summary>
    public RecordingAuthorizationService Authorization { get; } = new();

    public CapturedLog Log { get; } = new();

    /// <summary>Who sends the next request. Null is a request that carries no principal at all.</summary>
    public CovePrincipal? Caller { get; set; } = CallerHolding("*");

    /// <summary>The port Cove takes the next request on. Zero is a server with no port of its own.</summary>
    public int LocalPort { get; set; }

    public HttpClient Http { get; private set; } = null!;

    /// <summary>What Cove hands InitializeAsync and RunAsync: no scoped service resolves from it.</summary>
    public IServiceProvider Services { get; private set; }

    public IReadOnlyList<RouteEndpoint> Routes { get; private set; } = [];

    private ServiceProvider Cove { get; }

    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    /// <summary>
    /// Starts the extension against an empty library, with the address and key of
    /// <see cref="Whisparr"/> saved where <paramref name="connected"/> is true.
    /// </summary>
    public static async Task<WhisparrSyncHost> StartAsync(
        bool connected = true, TimeProvider? clock = null, Action<IServiceCollection>? alsoReplacing = null)
    {
        var builder = WebApplication.CreateEmptyBuilder(new WebApplicationOptions());
        builder.WebHost.UseTestServer();
        builder.Services.AddRouting();
        var host = new WhisparrSyncHost(
            builder.Build(), HostDatabase.Create(), clock ?? TimeProvider.System, alsoReplacing);
        if (connected)
        {
            await host.ConnectAsync();
        }

        await host.Extension.InitializeAsync(host.Services, Ct);
        await host.MountAsync();
        return host;
    }

    /// <summary>Starts it as <see cref="StartAsync"/> does, and finishes the setup.</summary>
    public static async Task<WhisparrSyncHost> StartSetUpAsync(
        TimeProvider? clock = null, Action<IServiceCollection>? alsoReplacing = null)
    {
        var host = await StartAsync(clock: clock, alsoReplacing: alsoReplacing);
        await host.FinishSetupAsync();
        return host;
    }

    public static CovePrincipal CallerHolding(params string[] permissions)
        => FakePrincipalAccessor.WithPermissions(permissions).Current!;

    public IServiceScope CreateScope() => _overlay.CreateScope(Extension.Id);

    /// <summary>Does to the container what Cove does when a user turns the extension off.</summary>
    public void TakeTheExtensionDown() => _overlay.Remove(Extension.Id);

    /// <summary>
    /// Restarts Cove: what the extension and Cove's job list held in memory is gone, and the library
    /// stays. End the worker first.
    /// </summary>
    public async Task RestartAsync()
    {
        TakeTheExtensionDown();
        Jobs.ForgetAll();
        Services = BuildTheContainer();
        await Extension.InitializeAsync(Services, Ct);
    }

    /// <summary>What Cove does first when it stops. It cancels its jobs next.</summary>
    public void BeginStoppingCove() => _app.Lifetime.StopApplication();

    /// <summary>A context no principal reads through, so a case sees every stored row.</summary>
    public CoveContext NewContext() => new(_ownDatabase);

    public string Route(string below) => "/api/extensions/" + Extension.Id + "/" + below;

    public async Task<T> GetAsync<T>(string below)
        => await ReadAsync<T>(await Http.GetAsync(Route(below), Ct));

    public async Task<T> PostAsync<T>(string below, object? body = null)
        => await ReadAsync<T>(await Http.PostAsJsonAsync(Route(below), body ?? new { }, Ct));

    public async Task<T> PutAsync<T>(string below, object body)
        => await ReadAsync<T>(await Http.PutAsJsonAsync(Route(below), body, Ct));

    /// <summary>
    /// Runs one route that takes a body as Cove does, and ends when the route does. Cancelling
    /// <paramref name="left"/> is a browser that leaves.
    /// </summary>
    /// <remarks>A test client that gives up does not say when the server is done.</remarks>
    public async Task RunRouteAsync(string route, object values, object body, CancellationToken left)
    {
        using var scope = CreateScope();
        scope.ServiceProvider.GetRequiredService<ICurrentPrincipalAccessor>().Set(Caller);
        var context = new DefaultHttpContext { RequestServices = scope.ServiceProvider, RequestAborted = left };
        context.Request.RouteValues = new RouteValueDictionary(values);
        context.Request.ContentType = "application/json";
        context.Request.Body = new MemoryStream(JsonSerializer.SerializeToUtf8Bytes(body));
        context.Features.Set<IHttpRequestBodyDetectionFeature>(new HasBody());
        await Routes
            .Single(one => one.RoutePattern.RawText!.EndsWith(route, StringComparison.Ordinal)
                && !one.Metadata.GetRequiredMetadata<IHttpMethodMetadata>().HttpMethods.Contains("GET"))
            .RequestDelegate!(context);
    }

    /// <summary>
    /// Runs every queued job, and each job those jobs queue. Cancelling <paramref name="stopping"/>
    /// while one runs is a user who cancels it in Cove.
    /// </summary>
    public async Task<RecordingJobProgress> RunJobsAsync(CancellationTokenSource? stopping = null)
    {
        var progress = new RecordingJobProgress();
        await Jobs.RunQueuedAsync(progress, stopping?.Token ?? Ct);
        Assert.False(progress.SummaryWasOverwritten, "A unit started after the summary of the job.");
        return progress;
    }

    public JobInfo LastJob => Jobs.GetAllJobs()[^1];

    public void AssertFailed(string said)
        => Assert.Equal((JobStatus.Failed, said), (LastJob.Status, LastJob.Error));

    public async Task EndLibraryScanAsync()
    {
        using var scope = CreateScope();
        await Extension.ScanAsync(new ScanContext([], new NoScanProgress(), scope.ServiceProvider), Ct);
    }

    /// <summary>
    /// Has Whisparr take its scenes from ThePornDB, and gives Cove that provider in place of StashDB.
    /// </summary>
    /// <remarks>Said before the first request, because a source Whisparr has locked is held.</remarks>
    public void TakeScenesFromThePornDb()
    {
        Whisparr.TakesScenesFromThePornDb();
        Configuration.Scraping.MetadataServers.Clear();
        Configuration.Scraping.MetadataServers.AddRange(
            TestProviderCatalogues.Configured(IdentityEndpoint.ThePornDb).Scraping.MetadataServers);
    }

    /// <summary>Sends what Whisparr's webhook would, with the secret the registration gave it.</summary>
    public async Task<HttpResponseMessage> DeliverAsync(object delivery)
    {
        using var request = new HttpRequestMessage(HttpMethod.Post, Route("callback"))
        {
            Content = JsonContent.Create(delivery),
        };
        request.Headers.Add(WebhookBody.SecretHeaderName, CallbackSecret);
        return await Http.SendAsync(request, Ct);
    }

    public async Task<WhisparrSyncOptions> StoredOptionsAsync()
    {
        using var scope = CreateScope();
        return await scope.ServiceProvider.GetRequiredService<OptionsStore>().LoadAsync(Ct);
    }

    public async Task StoreOptionsAsync(WhisparrSyncOptions options)
    {
        using var scope = CreateScope();
        await scope.ServiceProvider.GetRequiredService<OptionsStore>().SaveAsync(options, Ct);
    }

    /// <summary>Stores a settings blob as an edit by hand left it.</summary>
    public Task StoreBlobAsync(string blob) => Store.SetAsync(OptionsStore.Key, blob, Ct);

    /// <summary>The settings as Cove keeps them, or null where none are kept.</summary>
    public Task<string?> StoredBlobAsync() => Store.GetAsync(OptionsStore.Key, Ct);

    public async Task<(string? Address, string? Key)?> StoredConnectionAsync()
    {
        await using var db = NewContext();
        return await db.Set<WhisparrCredentialEntity>()
            .SingleOrDefaultAsync(one => one.Name != WhisparrCredentialSchema.CallbackSecretName, Ct) is { } row
            ? (row.Address, row.ApiKey)
            : null;
    }

    /// <summary>Saves another address below the settings route, so nothing held in memory is dropped.</summary>
    public async Task MoveConnectionAsync(string address)
    {
        await using var db = NewContext();
        await db.Set<WhisparrCredentialEntity>()
            .ExecuteUpdateAsync(row => row.SetProperty(entity => entity.Address, address), Ct);
    }

    /// <summary>
    /// Does what a user does until the setup checklist passes, and answers the library folder.
    /// </summary>
    public async Task<string> FinishSetupAsync()
    {
        var folder = AddLibraryFolder();
        await AddFileAsync(folder + "/held/scene.mp4");
        var registered = await Http.PostAsJsonAsync(
            Route("callback/register"), new { callbackAddress = "http://cove:9999" + Route("callback") }, Ct);
        registered.EnsureSuccessStatusCode();
        return folder;
    }

    public async ValueTask DisposeAsync()
    {
        Http?.Dispose();
        await _app.DisposeAsync();
        _overlay.Dispose();
        await Cove.DisposeAsync();
        await _keptOpen.DisposeAsync();
        RemoveFolders();

        Assert.Empty(Whisparr.Unanswered);
    }

    private static async Task<T> ReadAsync<T>(HttpResponseMessage answered)
    {
        Assert.True(
            answered.IsSuccessStatusCode,
            $"{(int)answered.StatusCode} {await answered.Content.ReadAsStringAsync(Ct)}");
        return (await answered.Content.ReadFromJsonAsync<T>(Ct))!;
    }

    private ContainerRoot BuildTheContainer()
    {
        var context = new ExtensionContext
        {
            Configuration = new ConfigurationBuilder().Build(),
            DataDirectory = string.Empty,
            CoveVersion = string.Empty,
        };
        _overlay.TryBuildProvider(
            Extension.Id,
            new EdgesReplaced(Extension, _replacing),
            context,
            (_, failure) => throw new InvalidOperationException("The container was not built.", failure));

        using var scope = CreateScope();
        return scope.ServiceProvider.GetRequiredService<ContainerRoot>();
    }

    private async Task ConnectAsync()
    {
        await StoreOptionsAsync(new WhisparrSyncOptions
        {
            Connection = new WhisparrSyncConnection
            {
                BackstopWatermarkUtc = Services.GetRequiredService<TimeProvider>().GetUtcNow(),
            },
        });
        await using var db = NewContext();
        db.Add(new WhisparrCredentialEntity
        {
            Name = WhisparrCredentialSchema.ConnectionName,
            Address = WhisparrDouble.Address,
            ApiKey = WhisparrDouble.ApiKey,
        });
        await db.SaveChangesAsync(Ct);
    }

    // As Cove mounts them: the parameters bind against the extension's container, and each request
    // runs in a scope of it.
    private async Task MountAsync()
    {
        var mounted = new HostRoutes(Services);
        Extension.MapEndpoints(mounted);
        Routes = [.. mounted.Endpoints.OfType<RouteEndpoint>()];

        _app.UseRouting();
        _app.Use(async (context, next) =>
        {
            Cove.GetRequiredService<ICurrentPrincipalAccessor>().Set(Caller);
            using var scope = CreateScope();
            context.RequestServices = scope.ServiceProvider;
            context.Connection.LocalPort = LocalPort;
            await next(context);
        });
        ((IEndpointRouteBuilder)_app).DataSources.Add(mounted);
        await _app.StartAsync(Ct);
        Http = _app.GetTestClient();
        Whisparr.Calling = call =>
        {
            // A proxy takes the path that it serves Cove under off the address.
            call.RequestUri = new Uri(Http.BaseAddress!, Route("callback") + call.RequestUri!.Query);
            return Http.SendAsync(call, Ct);
        };
    }

    // The shipped handlers stay in place down to the one that opens a connection.
    private void ReplaceTheNetwork(IServiceCollection services)
    {
        services.ConfigureAll<HttpClientFactoryOptions>(options =>
        {
            // A handler that expires is held by a timer, which outlives the host and keeps all of it in memory.
            options.HandlerLifetime = Timeout.InfiniteTimeSpan;
            options.HttpMessageHandlerBuilderActions.Add(
                client => client.PrimaryHandler = OverTheDouble(client.PrimaryHandler));
        });
    }

    private HttpMessageHandler OverTheDouble(HttpMessageHandler shipped)
    {
        if (shipped is not DelegatingHandler outermost)
        {
            shipped.Dispose();
            return Whisparr;
        }

        var last = outermost;
        while (last.InnerHandler is DelegatingHandler inner)
        {
            last = inner;
        }

        last.InnerHandler?.Dispose();
        last.InnerHandler = Whisparr;
        return outermost;
    }

    private sealed class HasBody : IHttpRequestBodyDetectionFeature
    {
        public bool CanHaveBody => true;
    }

    private sealed class NoScanProgress : Cove.Plugins.IJobProgress
    {
        public void Report(double percent, string? message = null)
        {
        }
    }

    private sealed class EdgesReplaced(
        global::WhisparrSync.WhisparrSync shipped, Action<IServiceCollection> replace) : FullExtensionBase
    {
        public override void ConfigureServices(IServiceCollection services, ExtensionContext context)
        {
            shipped.ConfigureServices(services, context);
            replace(services);
        }
    }

    // A factory of a singleton is handed the container itself, which refuses to resolve a scoped
    // service. Its own scope factory does not count the scopes it opens, so Cove's is answered.
    private sealed class ContainerRoot(IServiceProvider root) : IServiceProvider
    {
        public object? GetService(Type serviceType)
            => root.GetService(
                serviceType == typeof(IServiceScopeFactory) ? typeof(IExtensionServiceScopeFactory) : serviceType);
    }
}
