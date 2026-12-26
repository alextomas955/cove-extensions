using Cove.Plugins;
using Cove.Sdk;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Logging.Abstractions;
using WhisparrSync.Adding;
using WhisparrSync.Addressing;
using WhisparrSync.Connection;
using WhisparrSync.Diagnostics;
using WhisparrSync.Import;
using WhisparrSync.Jobs;
using WhisparrSync.Library;
using WhisparrSync.Missing;
using WhisparrSync.Monitoring;
using WhisparrSync.Options;
using WhisparrSync.Paths;
using WhisparrSync.Providers;
using WhisparrSync.Renaming;
using WhisparrSync.Setup;
using WhisparrSync.Whisparr;

namespace WhisparrSync;

public sealed partial class WhisparrSync : FullExtensionBase
{
    // Identity and metadata come from extension.json, which the host applies to this instance
    // (IManifestAware.ApplyManifest) before it reads any of them. The host reads each value straight
    // off the property, so an override declared here overrides the manifest silently.

    private ExtensionIdentity Identity => new(Id, Name);

    // Null until InitializeAsync, which the host calls before it dispatches any event.
    private IExtensionServiceScopeFactory? _scopes;

    // Defaults to a no-op logger so the generated [LoggerMessage] methods never dereference null.
    // The generator binds to this field by its ILogger type.
    private ILogger _log = NullLogger.Instance;

    public override void ConfigureServices(IServiceCollection services, ExtensionContext context)
    {
        ArgumentNullException.ThrowIfNull(services);
        base.ConfigureServices(services, context);

        // The host stands the AddHttpClient stack up before this call.
        WhisparrTransport.Register(services);

        // The address and key are a stored setting read per request, so an instance registered here
        // would predate the connection it describes.
        services.AddTransient<WhisparrClientSource>(services =>
        {
            var transport = services.GetRequiredService<WhisparrTransport>();
            var log = services.GetRequiredService<ILogger<WhisparrInstance>>();
            return binding => new WhisparrInstance(binding, transport, log);
        });

        services.AddSingleton(TimeProvider.System);
        services.AddSingleton(_ => Identity);

        services.AddScoped(services => new WhisparrAccess(
            services.GetRequiredService<OptionsStore>(),
            services.GetRequiredService<CredentialPort>(),
            services.GetRequiredService<WhisparrClientSource>(),
            services.GetRequiredService<MetadataSourcePort>(),
            services.GetRequiredService<SetupReadingHold>(),
            _log));
        services.AddSingleton<JobQueue>();
        services.AddScoped<EntityJobs>();
        services.AddScoped<SetupRecheck>();
        services.AddScoped<SelectionRun>();
        AddJobs(services);
        services.AddScoped<OptionsWriter>();
        services.AddScoped<CallbackAddressing>();
        services.AddScoped<CallbackRegistering>();
        services.AddScoped<CallbackRepair>();
        services.AddSingleton<MachineAddressSource>(CallbackCandidates.OfThisMachine);
        services.AddScoped<ConnectionTester>();
        services.AddScoped<ConnectionTestRunner>();
        services.AddScoped<CredentialPort>();
        services.AddScoped<CallbackSecretPort>();
        services.AddScoped<NotificationPort>();
        services.AddScoped(_ => NewOptionsStore());
        services.AddScoped<EntityIdentityPort>();
        services.AddScoped<EntityFolderPort>();
        services.AddScoped<EntityRoot>();

        // Singletons because each holds state spanning more than one request. Per scope a gate would
        // hold back no other request, a locked metadata source would be asked for again on every
        // request, the root cache would take a reading per delivered file, and the preview slot would
        // be filled by a background run the later reader never sees.
        services.AddSingleton<OptionsWriteGate>();
        services.AddSingleton<SerialGate<NotificationPort>>();
        services.AddSingleton<SerialGate<ImportCore>>();
        services.AddSingleton<SerialGate<SettingChange>>();
        services.AddSingleton<MetadataSourcePort>();
        services.AddSingleton<ReportedRootCache>();
        services.AddSingleton<SyncPreviewCache>();
        services.AddScoped<ReportedRootPort>();

        services.AddScoped<LibraryRoots>();
        services.AddScoped<CoveLibraryPort>();
        services.AddScoped<ArrivedFiles>();
        // The pending batch is what makes a burst of deliveries one scan instead of one each, and a
        // batch held per scope would be a batch per delivery.
        services.AddSingleton<FollowUpScanCoalescer>();
        services.AddSingleton(services => new ImportFollowUp(
            services.GetRequiredService<FollowUpScanCoalescer>(),
            new ArrivedScenes((remoteIds, ct) => ListScenePerformersAsync(
                services.GetRequiredService<IExtensionServiceScopeFactory>(), remoteIds, ct)),
            new RenamerFollowUp(
                services.GetRequiredService<RenamerPresence>(),
                services.GetRequiredService<FollowUpScanCoalescer>(),
                // What Cove's event bus does with this event, except that it can be awaited.
                videoId => Task.Run(() => services.GetRequiredService<ExtensionManager>()
                    .DispatchEventAsync(new ExtensionEvent("video.updated", "video", videoId))))));
        services.AddScoped<BackstopPass>();
        services.AddSingleton<BackstopRefusalTrail>();
        services.AddScoped(services => new ImportCore(
            services.GetRequiredService<ArrivedFiles>(),
            services.GetRequiredService<CoveLibraryPort>(),
            services.GetRequiredService<OptionsWriter>(),
            services.GetRequiredService<ImportFollowUp>(),
            services.GetRequiredService<ProviderEndpointPort>(),
            services.GetRequiredService<SerialGate<ImportCore>>(),
            _log));

        services.AddScoped<ListedPerformerPort>();
        services.AddScoped<LibraryStatusPort>();
        services.AddScoped<LibraryCardIdentityPort>();
        services.AddScoped<LibrarySceneIdentityPort>();

        // One reading serves every folder under a root, so a cache held per scope would take the
        // reading again on every request.
        services.AddSingleton<FolderAgreementCache>();
        services.AddScoped<SampleFilePort>();
        services.AddScoped<FolderAddressPort>();
        services.AddScoped<LibraryPathReader>();
        services.AddScoped<QualityProfileReader>();

        services.AddSingleton<RenamerPresence>();
        services.AddScoped<WhisparrRenaming>();

        services.AddScoped<SetupCheck>();
        services.AddScoped<LibraryPathCheck>();

        // A singleton holding one reading, so gated requests that follow it within a minute reuse it.
        services.AddSingleton<SetupReadingHold>();

        services.AddMissingProviders();
        services.AddMissingDerivation();
    }

    // A job is made in the scope it runs in. Each one reaches the log and the settable limits through
    // this instance.
    private void AddJobs(IServiceCollection services)
    {
        services.AddSingleton(this);
        services.AddScoped<MonitorSelectionJob>();
        services.AddScoped<SceneSelectionJob>();
        services.AddScoped<MissingSelectionJob>();
        services.AddScoped<MissingListJob>();
        services.AddScoped<AddMyScenesJob>();
        services.AddScoped<LinkEntityFilesJob>();
        services.AddScoped<LinkSceneFileJob>();
        services.AddScoped<SceneLinking>();
        services.AddScoped<LinkAddedFilesJob>();
        services.AddScoped<LinkDownloadsJob>();
        services.AddScoped<SyncLibraryToWhisparrJob>();
        services.AddScoped<CountWhatWouldSyncJob>();
    }

    public override async Task InitializeAsync(
        IServiceProvider services, CancellationToken ct = default)
    {
        _log = services.GetRequiredService<ILogger<WhisparrSync>>();
        _scopes = services.GetRequiredService<IExtensionServiceScopeFactory>();
        await base.InitializeAsync(services, ct).ConfigureAwait(false);
    }

    // A factory over this instance: the host hands an extension its store through
    // IStatefulExtension.SetStore and registers it in no container.
    internal OptionsStore NewOptionsStore() => new(Store, _log);
}
