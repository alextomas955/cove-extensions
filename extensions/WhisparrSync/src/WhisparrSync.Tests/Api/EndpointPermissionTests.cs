using System.Net;
using System.Net.Http.Json;
using Cove.Core.Auth;
using Cove.Plugins;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Routing;
using Microsoft.AspNetCore.TestHost;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging.Abstractions;
using WhisparrSync.Connection;
using WhisparrSync.Contracts;
using WhisparrSync.Identity;
using WhisparrSync.Library;
using WhisparrSync.Options;
using WhisparrSync.Tests.TestSupport;
using WhisparrSync.Whisparr;
using static Cove.Extensions.Shared.Testing.HttpResultUnwrap;

namespace WhisparrSync.Tests.Api;

// The host enforces each declaration in middleware this test host does not run, so the deny cases
// read the gate each handler checks through ICurrentPrincipalAccessor. Each deny case is paired
// with a caller who holds the gate: a 403 alone could mean the handler is broken for everyone.
public sealed class EndpointPermissionTests : IDisposable
{
    private readonly ExtensionTables _tables = new();

    public void Dispose() => _tables.Dispose();

    // The one route that answers a caller holding no Cove permission. A single value rather than a
    // list, so a second anonymous route fails here instead of being added beside this one.
    private const string AnonymousRoute = "POST /api/extensions/com.alextomas955.whisparrsync/callback";

    private const string Prefix = "/api/extensions/com.alextomas955.whisparrsync/";

    // Every route not named here or above is in the configure tier.
    private static readonly string[] ReadTierRoutes =
    [
        $"GET {Prefix}access",
        $"GET {Prefix}activity",
        $"GET {Prefix}entity/{{kind}}/{{coveId}}/missing",
        $"GET {Prefix}entity/{{kind}}/{{coveId}}/missing/count",
        $"GET {Prefix}entity/{{kind}}/{{coveId}}/missing/entry",
        $"GET {Prefix}entity/{{kind}}/{{coveId}}/monitoring",
        $"GET {Prefix}host-configuration",
        $"GET {Prefix}scene/{{coveId}}",
        $"GET {Prefix}setup",
        $"GET {Prefix}whisparr-health",
        $"POST {Prefix}library/{{kind}}/status",
        $"POST {Prefix}setup/read-again",
    ];

    [Fact]
    public async Task EveryMountedRouteDeclaresItsTranscribedAccessTierAndExactlyOneIsAnonymous()
    {
        var builder = WebApplication.CreateSlimBuilder();
        builder.WebHost.UseTestServer();
        builder.Services.AddWhisparrSyncBindingServices();
        builder.Services.AddRouting();

        await using var app = builder.Build();
        WhisparrSyncFixture.Create().MapEndpoints(app);

        // Route registrations are not folded into the DI EndpointDataSource until routing
        // middleware is built at start. Without this the data source is empty and every assertion
        // below holds over nothing.
        await app.StartAsync(TestContext.Current.CancellationToken);

        var routes = app.Services
            .GetRequiredService<EndpointDataSource>()
            .Endpoints.OfType<RouteEndpoint>()
            .ToList();

        Assert.NotEmpty(routes);

        var anonymous = routes
            .Where(route => route.Metadata.GetMetadata<CoveAllowAnonymousMetadata>() is not null)
            .Select(Describe)
            .Order()
            .ToList();

        Assert.Equal([AnonymousRoute], anonymous);

        // The host admits an endpoint that declares nothing anonymously, so a route missing from both
        // tiers is one any caller reaches.
        Assert.Equal(ReadTierRoutes.Order(), Declaring("videos.read"));
        Assert.Equal(
            routes.Select(Describe).Except([.. ReadTierRoutes, AnonymousRoute]).Order(),
            Declaring("extensions.configure"));

        // The conventions are mutually exclusive. An anonymous route also carrying a permission
        // requirement is not stricter, it is a registration the host refuses.
        var callback = routes.Single(route => Describe(route) == AnonymousRoute);
        Assert.Null(callback.Metadata.GetMetadata<CovePermissionRequirementMetadata>());

        await app.StopAsync(TestContext.Current.CancellationToken);

        IEnumerable<string> Declaring(string permission)
            => routes
                .Where(route => route.Metadata.GetMetadata<CovePermissionRequirementMetadata>()
                    is { Permissions: [var only] } && only == permission)
                .Select(Describe)
                .Order();
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void TheHostConfigurationProbeRefusesACallerWithoutTheReadTier(bool noPrincipalAtAll)
    {
        var extension = WhisparrSyncFixture.Create();
        var refused = noPrincipalAtAll
            ? FakePrincipalAccessor.NullPrincipal()
            : FakePrincipalAccessor.None();

        Assert.Equal(403, StatusOf(extension.HostConfiguration(refused)));
        Assert.NotEqual(
            403,
            StatusOf(extension.HostConfiguration(
                FakePrincipalAccessor.WithPermissions(Permissions.VideosRead))));
    }

    [Fact]
    public async Task TheSceneReadRefusesACallerWithoutTheReadTierAndResolvesNoIdentity()
    {
        var (store, options) = NewStore();
        var credentials = _tables.Credentials;
        var identities = new RecordingCardIdentities();
        var client = new RecordingWhisparrClient();

        var refused = await global::WhisparrSync.WhisparrSync.SceneDetailAsync(
            1,
            FakePrincipalAccessor.None(),
            Access(options, credentials, client),
            identities,
            TestCt);

        Assert.Equal(403, StatusOf(refused));
        Assert.Empty(store.GetKeys);
        Assert.Empty(identities.Resolved);

        var answered = await global::WhisparrSync.WhisparrSync.SceneDetailAsync(
            1,
            FakePrincipalAccessor.WithPermissions(Permissions.VideosRead),
            Access(options, credentials, client),
            identities,
            TestCt);

        Assert.NotEqual(403, StatusOf(answered));
        Assert.NotEmpty(store.GetKeys);
    }

    // The refused caller holds the read tier, the tier the scene read sits at, so a pass here is
    // about the configure gate and not about holding no permission at all. One case per route, so
    // the failure names the handler whose own re-check was dropped.
    [Theory]
    [InlineData("add")]
    [InlineData("monitor")]
    [InlineData("unmonitor")]
    [InlineData("exclude")]
    [InlineData("remove-exclusion")]
    [InlineData("search")]
    public async Task EachSceneWriteRefusesACallerWithoutTheConfigureTierAndReachesNothing(
        string verb)
    {
        var (store, options) = NewStore();
        var credentials = _tables.Credentials;
        var identities = new RecordingCardIdentities();
        var client = new RecordingWhisparrClient();

        var refused = await SceneWriteAsync(
            verb,
            FakePrincipalAccessor.WithPermissions(Permissions.VideosRead),
            options,
            credentials,
            client,
            identities);

        Assert.Equal(403, StatusOf(refused));
        Assert.Empty(store.GetKeys);
        Assert.Empty(identities.Resolved);
        Assert.Empty(client.Verbs);

        var answered = await SceneWriteAsync(
            verb, Configure(), options, credentials, client, identities);

        Assert.NotEqual(403, StatusOf(answered));
        Assert.NotEmpty(store.GetKeys);
    }

    [Fact]
    public async Task TheConnectionTestRefusesACallerWithoutTheConfigureTierAndRunsNoTest()
    {
        var instance = StatusRecordingHandler.Reporting("5.0.0.320");
        var (_, options) = NewStore();
        using var gate = new OptionsWriteGate(NullLogger<OptionsWriteGate>.Instance);
        var runner = new ConnectionTestRunner(
            instance.Tester(),
            options,
            gate,
            _tables.Credentials,
            TimeProvider.System);

        var refused = await global::WhisparrSync.WhisparrSync.ConnectionTestAsync(
            new ConnectionTestRequest("http://whisparr:6969", "a-key"),
            FakePrincipalAccessor.WithPermissions(Permissions.VideosRead),
            runner,
            TestCt);

        Assert.Equal(403, StatusOf(refused));
        Assert.Empty(instance.Calls);

        var answered = await global::WhisparrSync.WhisparrSync.ConnectionTestAsync(
            new ConnectionTestRequest("http://whisparr:6969", "a-key"),
            Configure(),
            runner,
            TestCt);

        Assert.NotEqual(403, StatusOf(answered));
        Assert.Single(instance.Calls);
    }

    [Fact]
    public async Task TheSettingsReadRefusesACallerWithoutTheConfigureTierAndReadsNothing()
    {
        var (store, options) = NewStore();
        var credentials = _tables.Credentials;

        var refused = await global::WhisparrSync.WhisparrSync.ReadSettingsAsync(
            FakePrincipalAccessor.WithPermissions(Permissions.VideosRead), options, credentials, TestCt);

        Assert.Equal(403, StatusOf(refused));
        Assert.Empty(store.GetKeys);

        var answered = await global::WhisparrSync.WhisparrSync.ReadSettingsAsync(
            Configure(), options, credentials, TestCt);

        Assert.NotEqual(403, StatusOf(answered));
        Assert.NotEmpty(store.GetKeys);
    }

    [Fact]
    public async Task TheSettingsWriteRefusesACallerWithoutTheConfigureTierAndWritesNothing()
    {
        var (store, options) = NewStore();
        var credentials = _tables.Credentials;
        using var gate = new OptionsWriteGate(NullLogger<OptionsWriteGate>.Instance);
        var whisparr = new NamingInstance().Access(options, credentials);
        var renaming = RenamerHost.WithoutRenamer().Renaming(whisparr, gate);
        var save = new WhisparrSyncSettingsSaveRequest(
            new WhisparrSyncConnectionSaveRequest("http://whisparr:6969", KeyWriteSignal.Replace, "a-key"));

        var refused = await global::WhisparrSync.WhisparrSync.SaveSettingsAsync(
            save,
            FakePrincipalAccessor.WithPermissions(Permissions.VideosRead),
            whisparr,
            gate,
            TimeProvider.System,
            renaming,
            TestCt);

        Assert.Equal(403, StatusOf(refused));
        Assert.Null(_tables.StoredConnection());
        Assert.Equal(0, store.SetCallCount);

        var answered = await global::WhisparrSync.WhisparrSync.SaveSettingsAsync(
            save, Configure(), whisparr, gate, TimeProvider.System, renaming, TestCt);

        Assert.NotEqual(403, StatusOf(answered));
        Assert.Equal("a-key", _tables.StoredConnection()?.ApiKey);
    }

    private static async Task<IResult> SceneWriteAsync(
        string verb,
        ICurrentPrincipalAccessor principal,
        OptionsStore options,
        CredentialPort credentials,
        IWhisparrClient client,
        ILibraryCardIdentityPort identities)
        => verb switch
        {
            "add" => await global::WhisparrSync.WhisparrSync.AddSceneAsync(
                1,
                principal,
                Access(options, credentials, client),
                identities,
                new UnreachableScopes(),
                TestCt),
            "monitor" => await global::WhisparrSync.WhisparrSync.MonitorSceneAsync(
                1,
                principal,
                Access(options, credentials, client),
                identities,
                TestCt),
            "unmonitor" => await global::WhisparrSync.WhisparrSync.UnmonitorSceneAsync(
                1,
                principal,
                Access(options, credentials, client),
                identities,
                TestCt),
            "exclude" => await global::WhisparrSync.WhisparrSync.ExcludeSceneAsync(
                1,
                principal,
                Access(options, credentials, client),
                identities,
                TestCt),
            "remove-exclusion" => await global::WhisparrSync.WhisparrSync.RemoveSceneExclusionAsync(
                1,
                principal,
                Access(options, credentials, client),
                identities,
                TestCt),
            "search" => await global::WhisparrSync.WhisparrSync.SearchSceneNowAsync(
                1,
                principal,
                Access(options, credentials, client),
                identities,
                TestCt),
            _ => throw new ArgumentOutOfRangeException(nameof(verb)),
        };

    private static WhisparrAccess Access(
        OptionsStore options, CredentialPort credentials, IWhisparrClient client)
        => new(
            options,
            credentials,
            TestWhisparrClient.SourceOf(client),
            new MetadataSourcePort(NullLogger<MetadataSourcePort>.Instance),
            SetupHolds.HoldingNothing(),
            NullLogger.Instance);

    private sealed class UnreachableScopes : IServiceScopeFactory
    {
        public IServiceScope CreateScope()
            => throw new InvalidOperationException(
                "A refused caller must reach no scope, and therefore no library read.");
    }

    private static CancellationToken TestCt => TestContext.Current.CancellationToken;

    private static FakePrincipalAccessor Configure()
        => FakePrincipalAccessor.WithPermissions(Permissions.ExtensionsConfigure);

    private sealed class RecordingCardIdentities : ILibraryCardIdentityPort
    {
        public List<int> Resolved { get; } = [];

        public Task<IReadOnlyList<LibraryCardIdentity>> ResolveAsync(
            IReadOnlyList<int> coveIds, MetadataSource source, CancellationToken ct)
        {
            Resolved.AddRange(coveIds);
            return Task.FromResult<IReadOnlyList<LibraryCardIdentity>>([]);
        }

        public Task<SceneCardIdentity> ResolveOneAsync(
            int coveId, MetadataSource source, CancellationToken ct)
        {
            Resolved.Add(coveId);
            return Task.FromResult(SceneCardIdentity.Unmatched);
        }

        public Task<string?> TitleOfAsync(int coveId, CancellationToken ct)
            => Task.FromResult<string?>(null);

        public Task<string?> FolderOfAsync(int coveId, CancellationToken ct)
            => throw new InvalidOperationException(
                "An unmatched scene must reach no read of its files.");

        public Task<LibraryFilePlace?> PlaceOfFileAsync(int coveId, int fileId, CancellationToken ct)
            => throw new InvalidOperationException("No route reads where one file is.");

        public Task<IReadOnlyList<AddedVideoFile>> FilesAddedAfterAsync(
            LinkAfterScanMark after, int take, CancellationToken ct)
            => throw new InvalidOperationException("No route reads the files a scan added.");

        public Task<int> LastIdentifierRowAsync(CancellationToken ct)
            => throw new InvalidOperationException("No route reads the identifier rows.");

        public Task<IReadOnlyList<IdentifierRow>> IdentifierRowsAfterAsync(
            LinkAfterScanMark mark, int throughRow, int take, CancellationToken ct)
            => throw new InvalidOperationException("No route reads the identifier rows.");

        public Task<bool> IdentifiedAfterAsync(LinkAfterScanMark mark, int coveId, CancellationToken ct)
            => throw new InvalidOperationException("No route reads the identifier rows.");
    }

    // Every mounted route is driven, so a route added later is refused here rather than waiting for
    // someone to write a case for it. The anonymous one is left out: the case above pins it as the
    // only route authenticated by this extension's own secret. One literal serves every id, which
    // each route answers for whether or not it names anything.
    [Fact]
    public async Task EveryMountedRouteRefusesAnAnonymousCallerAndReachesNothing()
    {
        await using var host = await MonitorHost.CreateAsync(
            principal: FakePrincipalAccessor.None());

        var admitted = new List<string>();
        foreach (var (method, pattern) in host.MountedRoutes)
        {
            if ($"{method} {pattern}" == AnonymousRoute)
            {
                continue;
            }

            using var request = new HttpRequestMessage(new HttpMethod(method), Filled(pattern));
            if (method is "POST" or "PUT")
            {
                request.Content = JsonContent.Create(new { entityType = "studios", entityIds = new[] { 1 } });
            }

            var response = await host.Http.SendAsync(request, TestCt);
            if (response.StatusCode != HttpStatusCode.Forbidden)
            {
                admitted.Add($"{method} {pattern} answered {(int)response.StatusCode}");
            }
        }

        Assert.NotEmpty(host.MountedRoutes);
        Assert.Empty(admitted);
        Assert.Empty(host.Client.Verbs);
        Assert.Empty(host.Jobs.Enqueued);
    }

    private static string Filled(string pattern)
        => string.Join(
            '/',
            pattern.Split('/').Select(segment => segment.StartsWith('{') ? "1" : segment));

    private static (FakeStore Store, OptionsStore Options) NewStore()
    {
        var store = new FakeStore();
        return (store, new OptionsStore(store, NullLogger.Instance));
    }

    private static string Describe(RouteEndpoint route)
    {
        var methods = route.Metadata.GetMetadata<HttpMethodMetadata>()?.HttpMethods ?? [];
        return $"{string.Join('|', methods)} /{route.RoutePattern.RawText?.TrimStart('/')}";
    }
}
