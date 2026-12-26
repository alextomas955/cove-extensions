using Cove.Core.Interfaces;
using Cove.Plugins;
using Cove.Sdk;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Logging.Abstractions;
using WhisparrSync.Adding;
using WhisparrSync.Addressing;
using WhisparrSync.Connection;
using WhisparrSync.Import;
using WhisparrSync.Library;
using WhisparrSync.Linking;
using WhisparrSync.Missing;
using WhisparrSync.Monitoring;
using WhisparrSync.Options;
using WhisparrSync.Providers;
using WhisparrSync.Renaming;
using WhisparrSync.Setup;
using WhisparrSync.Whisparr;
using CoveConfiguration = Cove.Core.Interfaces.CoveConfiguration;

namespace WhisparrSync;

public sealed partial class WhisparrSync : FullExtensionBase
{
    // Identity and metadata come from extension.json, which the host applies to this instance
    // (IManifestAware.ApplyManifest) before it reads any of them. The host reads each value straight
    // off the property, so an override declared here overrides the manifest silently.

    private CoveConfiguration? _coveConfig;

    // Null until InitializeAsync, which the host calls before it dispatches any event.
    private IServiceScopeFactory? _scopes;

    // Defaults to a no-op logger so the generated [LoggerMessage] methods never dereference null.
    // The generator binds to this field by its ILogger type.
    private ILogger _log = NullLogger.Instance;

    private bool ConfigurationResolved => _coveConfig is not null;

    private bool ScanServiceResolved { get; set; }

    private bool MetadataServerServiceResolved { get; set; }

    private int LibraryRootCount => CoveLibraryPort.ReadLibraryRoots(_coveConfig).Count;

    public override void ConfigureServices(IServiceCollection services, ExtensionContext context)
    {
        ArgumentNullException.ThrowIfNull(services);
        base.ConfigureServices(services, context);

        // Singletons: a registration per request would be a handler pool per request.
        services.AddSingleton(_ => new GeneratedClientRegistry(
            target => WhisparrTransport.Register(target, WhisparrTransport.CreateHandler)));

        // The host stands the AddHttpClient stack up before this call.
        services.AddHttpClient<WhisparrTransport>(WhisparrTransport.Configure)
            .ConfigurePrimaryHttpMessageHandler(WhisparrTransport.CreateHandler);

        // The address and key are a stored setting read per request, so an instance registered here
        // would predate the connection it describes.
        services.AddTransient<WhisparrClientSource>(services =>
        {
            var transport = services.GetRequiredService<WhisparrTransport>();
            var log = services.GetRequiredService<ILogger<WhisparrInstance>>();
            return binding => new WhisparrInstance(binding, transport, log);
        });

        services.AddSingleton(TimeProvider.System);

        services.AddScoped(services => new WhisparrAccess(
            services.GetRequiredService<OptionsStore>(),
            services.GetRequiredService<CredentialPort>(),
            services.GetRequiredService<WhisparrClientSource>(),
            services.GetRequiredService<MetadataSourcePort>(),
            services.GetRequiredService<SetupReadingHold>(),
            _log));
        services.AddScoped<BackgroundWork>();
        services.AddScoped<OptionsWriting>();
        services.AddScoped<CallbackAddressing>();
        services.AddScoped<CallbackRegistering>();
        services.AddScoped(services => new CallbackRepair(
            services.GetRequiredService<CallbackAddressing>(),
            services.GetRequiredService<CallbackRegistering>(),
            Id));
        services.AddSingleton<MachineAddressSource>(CallbackCandidates.OfThisMachine);
        services.AddScoped<ConnectionTester>();
        services.AddScoped<ConnectionTestRunner>();
        services.AddScoped<CredentialPort>();
        services.AddScoped(services => new HostLockdownPort(services.GetService<CoveConfiguration>()));
        services.AddScoped<CallbackSecretPort>();
        services.AddScoped(services => new NotificationPort(
            services.GetRequiredService<WhisparrClientSource>(),
            CallbackRoute,
            services.GetRequiredService<ILogger<NotificationPort>>()));
        services.AddScoped(_ => NewOptionsStore());
        services.AddScoped<IEntityIdentityPort, EntityIdentityPort>();
        services.AddScoped<IEntityFolderPort, EntityFolderPort>();
        services.AddScoped<EntitySceneIdentityPort>();

        // Singletons because each holds state spanning more than one request. Per scope the write
        // gate would serialise nothing, the registration gate would not close a window spanning two
        // requests, a locked metadata source would be asked for again on every request, the root cache would take a reading per delivered file, and the preview slot
        // would be filled by a background run the later reader never sees.
        services.AddSingleton<OptionsWriteGate>();
        services.AddSingleton<RegistrationGate>();
        services.AddSingleton<MetadataSourcePort>();
        services.AddSingleton<ReportedRootCache>();
        services.AddSingleton<SyncPreviewCache>();
        services.AddScoped<IImportPathPort, ImportPathPort>();
        services.AddScoped<ReportedRootPort>();

        // Both host services are optional: a container that cannot produce one still builds the
        // port, and the ingest reports the refusal instead of failing to resolve.
        services.AddScoped<ICoveLibraryPort>(services => new CoveLibraryPort(
            services.GetRequiredService<DbContext>(),
            services.GetService<IScanService>(),
            services.GetService<IMetadataServerService>(),
            _coveConfig,
            _log));
        // The pending batch is what makes a burst of deliveries one scan instead of one each, and a
        // batch held per scope would be a batch per delivery.
        services.AddSingleton<FollowUpScanCoalescer>();
        services.AddSingleton(services => new ImportFollowUp(
            services.GetRequiredService<FollowUpScanCoalescer>(),
            new ArrivedScenes((remoteIds, ct) => ListScenePerformersAsync(
                services.GetRequiredService<IServiceScopeFactory>(), remoteIds, ct)),
            new RenamerFollowUp(
                services.GetRequiredService<RenamerPresence>(),
                services.GetRequiredService<FollowUpScanCoalescer>(),
                // What Cove's event bus does with this event, except that it can be awaited.
                videoId => Task.Run(() => services.GetRequiredService<ExtensionManager>()
                    .DispatchEventAsync(new ExtensionEvent("video.updated", "video", videoId))))));
        services.AddScoped<BackstopPass>();
        services.AddSingleton<BackstopRefusalTrail>();
        services.AddScoped(services => new ImportCore(
            services.GetRequiredService<ReportedRootPort>(),
            services.GetRequiredService<ICoveLibraryPort>(),
            new ImportFilesystem(
                services.GetRequiredService<IImportPathPort>(),
                services.GetRequiredService<ITreeLinkPort>()),
            services.GetRequiredService<OptionsWriting>(),
            services.GetRequiredService<ImportFollowUp>(),
            services.GetRequiredService<ProviderEndpointPort>(),
            _log));

        services.AddScoped<ListedPerformerPort>();
        services.AddScoped<LibraryStatusPort>();
        services.AddScoped<ILibraryCardIdentityPort, LibraryCardIdentityPort>();
        services.AddScoped<ILibrarySceneIdentityPort, LibrarySceneIdentityPort>();

        // One reading serves every folder under a root, so a cache held per scope would take the
        // reading again on every request.
        services.AddSingleton<FolderAgreementCache>();
        services.AddScoped<ISampleFilePort, SampleFilePort>();
        services.AddScoped<FolderAddressPort>();
        services.AddScoped<LibraryPathReader>();
        services.AddScoped<QualityProfileReader>();

        // Holds nothing between calls: each one reaches the filesystem.
        services.AddSingleton<ITreeLinkPort, TreeLinkPort>();
        services.AddSingleton<RenamerPresence>();
        services.AddScoped<WhisparrRenaming>();

        // A singleton holding one reading, so gated requests that follow it within a minute reuse it.
        services.AddScoped<SetupCheck>();
        services.AddScoped<LibraryPathCheck>();
        services.AddSingleton(new SetupChecking(
            (elevated, ct) => elevated.GetRequiredService<SetupCheck>().RunAsync(
                elevated.GetRequiredService<RenamerPresence>().IsActive(), ct)));
        services.AddSingleton<SetupReadingHold>();

        services.AddMissingProviders();
        services.AddMissingDerivation();
    }

    public override async Task InitializeAsync(
        IServiceProvider services, CancellationToken ct = default)
    {
        // Both are taken with GetService: a host that forwards neither must still load the
        // extension, and what is missing is reported rather than thrown on.
        _log = services.GetService<ILogger<WhisparrSync>>() ?? _log;
        _coveConfig = services.GetService<CoveConfiguration>();
        _scopes = services.GetRequiredService<IServiceScopeFactory>();
        if (_coveConfig is null)
        {
            LogNoCoveConfiguration();
        }

        ScanServiceResolved = CanObtain<IScanService>(services);
        if (!ScanServiceResolved)
        {
            LogNoScanService();
        }

        MetadataServerServiceResolved = CanObtain<IMetadataServerService>(services);
        if (!MetadataServerServiceResolved)
        {
            LogNoMetadataServerService();
        }

        await base.InitializeAsync(services, ct).ConfigureAwait(false);
    }

    // A factory over this instance: the host hands an extension its store through
    // IStatefulExtension.SetStore and registers it in no container.
    internal OptionsStore NewOptionsStore() => new(Store, _log);

    // The host copies its own scoped registrations into the extension container and builds it
    // with scope validation on, so resolving one from the provider handed to InitializeAsync throws
    // and the throw disables the extension. The instance is discarded: a scoped one kept in a field
    // outlives its scope.
    private static bool CanObtain<T>(IServiceProvider services)
        where T : class
    {
        try
        {
            using var scope = services.GetRequiredService<IServiceScopeFactory>().CreateScope();
            return scope.ServiceProvider.GetService<T>() is not null;
        }
#pragma warning disable CA1031 // Load-time probe: an unobtainable service is the answer, not a fault.
        catch (Exception ex) when (ex is not OperationCanceledException)
#pragma warning restore CA1031
        {
            return false;
        }
    }
}
