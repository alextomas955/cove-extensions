using Cove.Plugins;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;
using WhisparrSync.Adding;
using WhisparrSync.Addressing;
using WhisparrSync.Callback;
using WhisparrSync.Connection;
using WhisparrSync.Contracts;
using WhisparrSync.Identity;
using WhisparrSync.Import;
using WhisparrSync.Jobs;
using WhisparrSync.Library;
using WhisparrSync.Linking;
using WhisparrSync.LinkTree;
using WhisparrSync.Missing;
using WhisparrSync.Monitoring;
using WhisparrSync.Options;
using WhisparrSync.Paths;
using WhisparrSync.Providers;
using WhisparrSync.Renaming;
using WhisparrSync.Scene;
using WhisparrSync.Setup;
using WhisparrSync.Syncing;
using WhisparrSync.Whisparr;

namespace WhisparrSync;

public sealed partial class WhisparrSync
{
    /// <summary>Registers every service, grouped by the folder that holds it.</summary>
    /// <remarks>
    /// A <see cref="SerialGate{T}"/> is always a singleton: one held per scope would hold back no
    /// other request.
    /// </remarks>
    public override void ConfigureServices(IServiceCollection services, ExtensionContext context)
    {
        ArgumentNullException.ThrowIfNull(services);
        base.ConfigureServices(services, context);

        services.AddSingleton(TimeProvider.System);
        services.AddSingleton(_ => Identity);

        // The host hands an extension its store through SetStore and registers it in no container.
        services.AddScoped(services => new OptionsStore(
            Store, services.GetRequiredService<ILogger<OptionsStore>>()));

        // Adding
        services.AddScoped<AddDefaultsResolver>();
        services.AddScoped<EntityRoot>();

        // Addressing
        services.AddScoped<SampleFilePort>();
        services.AddScoped<ReportedRootPort>();
        services.AddScoped<FolderAddressPort>();
        services.AddScoped<LibraryPathReader>();
        services.AddScoped<OutboundRefusals>();
        // One reading serves every folder and file under a root, so a cache held per scope would take the
        // reading again on every request.
        services.AddSingleton<FolderAgreementCache>();
        services.AddSingleton<ReportedRootCache>();

        // Callback
        services.AddScoped<CallbackSecretPort>();
        services.AddScoped<ImportWebhook>();
        services.AddScoped<CallbackRegistrar>();
        services.AddScoped<CallbackViewReader>();
        services.AddScoped<CallbackRepair>();
        services.AddSingleton<SerialGate<ImportWebhook>>();
        services.AddSingleton<MachineAddressSource>(CallbackCandidates.OfThisMachine);

        // Connection
        services.AddScoped<CredentialPort>();
        services.AddScoped<OptionsWriter>();
        services.AddSingleton<SerialGate<OptionsWriter>>();
        services.AddScoped<ConnectionTester>();
        services.AddScoped<ConnectionTestRunner>();
        services.AddScoped<WhisparrTargets>();
        services.AddScoped<HeldEntityReader>();
        // Held per scope, a locked metadata source would be asked for again on every request.
        services.AddSingleton<MetadataSourcePort>();

        // Identity
        services.AddScoped<EntityIdentityPort>();
        services.AddScoped<EntityNamePort>();

        // Import
        services.AddScoped<CoveLibraryPort>();
        services.AddScoped<VideoDetailsPort>();
        services.AddScoped<ArrivedFiles>();
        services.AddScoped<DeliveredIdentities>();
        services.AddScoped<ImportCore>();
        services.AddScoped<BackstopWalk>();
        services.AddScoped<BackstopPass>();
        // Each holds state spanning more than one delivery. The pending batch is what makes a burst of
        // deliveries one scan instead of one each.
        services.AddSingleton<FollowUpScanCoalescer>();
        services.AddSingleton<ImportFollowUp>();
        services.AddSingleton<BackstopRefusalTrail>();
        services.AddSingleton<SerialGate<ImportCore>>();

        // Jobs
        services.AddSingleton<JobQueue>();
        services.AddScoped<EntityJobs>();
        services.AddScoped<SetupRecheck>();
        services.AddScoped<SelectionRun>();

        // Library
        services.AddScoped<LibraryStatusPort>();
        services.AddScoped<LibraryCardIdentityPort>();
        services.AddScoped<LibrarySceneIdentityPort>();
        services.AddScoped<EntityFiles>();
        services.AddScoped<OwnedScenePort>();

        // Linking
        services.AddSingleton<LinkingSizes>();
        services.AddScoped<ListedPerformerPort>();
        services.AddScoped<PerformerLister>();
        services.AddScoped<LinkAiming>();
        services.AddScoped<SceneTreeLinking>();
        services.AddScoped<SceneHandOver>();
        services.AddScoped<SceneLinking>();
        services.AddScoped<EntityLinking>();
        services.AddScoped<AddedFilesReader>();
        services.AddScoped<AddedFilesPosition>();
        services.AddScoped<AddedFilesHandOver>();
        services.AddScoped<AddedFilesLinking>();
        services.AddScoped<LinkEntityFilesJob>();
        services.AddScoped<LinkSceneFileJob>();
        services.AddScoped<LinkAddedFilesJob>();
        services.AddScoped<LinkDownloadsJob>();
        services.AddSingleton<AddedFilesLinkQueue>();
        // Each is written in one scope and read in another.
        services.AddSingleton<ArrivedScenes>();
        services.AddSingleton<DownloadsToLink>();
        services.AddSingleton<AddedFilesLinkState>();

        // LinkTree
        services.AddScoped<FileRefusalLog>();
        services.AddScoped<TreeReconcileStep>();
        services.AddScoped<TreeSweepStep>();

        // Missing
        // One slot for the last entity's catalogue, shared by every request, so the count beside a
        // tab and the page under it are one read of the instance.
        services.AddSingleton<InstanceCatalogueCache>();
        services.AddScoped<MissingIdentityResolver>();
        services.AddScoped<MissingSetReader>();
        services.AddScoped<MissingPagePlanner>();
        services.AddScoped<MissingEndpoints>();
        services.AddScoped<MissingBulkEndpoints>();
        services.AddScoped<MissingCardEndpoints>();
        services.AddScoped<HeldSceneRows>();
        services.AddScoped<SceneMarker>();
        services.AddScoped<MissingBulkJob>();
        services.AddScoped<MissingSearchJob>();

        // Monitoring
        services.AddScoped<EntityMonitoring>();
        services.AddScoped<MonitoringEndpoints>();
        services.AddScoped<MissingTrackEndpoints>();
        services.AddScoped<BulkVerbs>();
        services.AddScoped<BulkLinking>();
        services.AddScoped<MonitoringBulkJob>();
        services.AddScoped<AddMyScenesAimReader>();
        services.AddScoped<AddMyScenesJob>();

        // Paths
        services.AddScoped<LibraryRoots>();

        AddProviders(services);

        // Renaming
        services.AddSingleton<RenamerPresence>();
        services.AddScoped<WhisparrRenaming>();

        // Scene
        services.AddScoped<SceneReader>();
        services.AddScoped<SceneActions>();
        services.AddScoped<SceneBatchJob>();

        // Setup
        services.AddScoped<SetupCheck>();
        services.AddScoped<LibraryPathCheck>();
        // Holds one reading, so gated requests that follow it within a minute reuse it.
        services.AddSingleton<SetupReadingHold>();
        services.AddSingleton<SerialGate<SettingChange>>();

        // Syncing
        services.AddScoped<SyncCount>();
        services.AddScoped<CountWhatWouldSyncJob>();
        services.AddScoped<SyncLibraryAiming>();
        services.AddScoped<SyncLibraryWalk>();
        services.AddScoped<SyncLibraryJob>();
        // Filled by a job in one scope and read by a later request in another.
        services.AddSingleton<SyncPreviewCache>();

        // Whisparr
        // The host stands the AddHttpClient stack up before this call.
        WhisparrTransport.Register(services);
    }

    private static void AddProviders(IServiceCollection services)
    {
        // Scoped: the host configuration is read per request, so a source the host is reconfigured
        // to is picked up without the container being rebuilt.
        services.AddScoped<ProviderEndpointPort>();

        // Singleton: pacing has to hold across concurrent requests.
        services.AddSingleton<ProviderPacer>();

        // Each provider carries its own client rather than sharing the instance transport's. The
        // timeout and the handler are read off the transport so one setting bounds one attempt
        // everywhere.
        services
            .AddHttpClient<StashDbCatalogue>(client => client.Timeout = WhisparrTransport.RequestTimeout)
            .ConfigurePrimaryHttpMessageHandler(WhisparrTransport.CreateHandler);

        services
            .AddHttpClient<ThePornDbCatalogue>(client =>
                client.Timeout = WhisparrTransport.RequestTimeout)
            .ConfigurePrimaryHttpMessageHandler(WhisparrTransport.CreateHandler);

        // The interface itself is not registered: a catalogue is asked for by source rather than
        // injected, so no call site can hold one before the instance's source has been read.
        // Registered per scope, so both arms of one request answer against the same catalogue
        // instances.
        services.AddScoped<ProviderCatalogueSource>(provider =>
        {
            var stashDb = provider.GetRequiredService<StashDbCatalogue>();
            var thePornDb = provider.GetRequiredService<ThePornDbCatalogue>();
            return source => source == MetadataSource.ThePornDb ? thePornDb : stashDb;
        });
    }
}
