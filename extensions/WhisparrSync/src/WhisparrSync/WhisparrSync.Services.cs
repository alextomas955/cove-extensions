using Cove.Plugins;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;
using WhisparrSync.Adding;
using WhisparrSync.Addressing;
using WhisparrSync.Callback;
using WhisparrSync.ChangedIds;
using WhisparrSync.Connection;
using WhisparrSync.Contracts;
using WhisparrSync.Deleting;
using WhisparrSync.Identity;
using WhisparrSync.Import;
using WhisparrSync.Jobs;
using WhisparrSync.Library;
using WhisparrSync.Linking;
using WhisparrSync.Missing;
using WhisparrSync.Monitoring;
using WhisparrSync.Options;
using WhisparrSync.Paths;
using WhisparrSync.Pausing;
using WhisparrSync.Providers;
using WhisparrSync.Releases;
using WhisparrSync.Renaming;
using WhisparrSync.Research;
using WhisparrSync.Scene;
using WhisparrSync.Setup;
using WhisparrSync.Syncing;
using WhisparrSync.Whisparr;

namespace WhisparrSync;

public sealed partial class WhisparrSync
{
    public override void ConfigureServices(IServiceCollection services, ExtensionContext context)
    {
        ArgumentNullException.ThrowIfNull(services);
        base.ConfigureServices(services, context);

        services.AddSingleton(TimeProvider.System);
        services.AddSingleton(_ => Identity);

        // Cove hands an extension its store through SetStore and registers it in no container.
        services.AddScoped(services => new OptionsStore(
            Store, services.GetRequiredService<ILogger<OptionsStore>>()));

        // Adding
        services.AddScoped<AddDefaultsResolver>();
        services.AddScoped<EntityRoot>();
        // Singleton: a press and a run are two scopes.
        services.AddSingleton<UnsettledSceneWrites>();

        // Addressing
        services.AddScoped<SampleFilePort>();
        services.AddScoped<ReportedRootPort>();
        services.AddScoped<FolderAddressPort>();
        services.AddScoped<LibraryPathReader>();
        services.AddScoped<OutboundRefusals>();
        // Held per scope, the reading would be taken again on every request.
        services.AddSingleton<FolderAgreementCache>();
        services.AddSingleton<ReportedRootCache>();

        // Callback
        services.AddScoped<CallbackSecretPort>();
        services.AddScoped<ImportWebhook>();
        services.AddScoped<CallbackRegistrar>();
        services.AddScoped<CallbackViewReader>();
        services.AddScoped<CallbackRepair>();
        services.AddSingleton<SerialGate<ImportWebhook>>();
        // Written by the callback route while a registration waits in another scope.
        services.AddSingleton<RunningWebhookTests>();
        services.AddSingleton<MachineAddressSource>(CallbackCandidates.OfThisMachine);

        // ChangedIds
        services.AddScoped<ChangedIdPort>();
        services.AddScoped<OldScenes>();
        services.AddScoped<MovedScenes>();
        services.AddScoped<MovedMovies>();
        services.AddScoped<MovedFiles>();
        services.AddScoped<MoveFilesToNewScenesJob>();
        services.AddSingleton<ChangedIdsQueue>();
        // Remembers between jobs whether files were left behind.
        services.AddSingleton<ChangedIdsState>();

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

        // Deleting
        services.AddScoped<DeletedFilesCleanUp>();
        services.AddScoped<DeletedDownloads>();
        services.AddScoped<DownloadedScenePort>();
        services.AddScoped<DownloadedMoviePort>();
        services.AddSingleton<SerialGate<DownloadedScenePort>>();
        services.AddScoped<SceneFiles>();
        services.AddScoped<FilesLeavingTheDisk>();
        services.AddScoped<CleanUpDeletedFilesJob>();
        services.AddSingleton<DeletedFilesQueue>();
        // Remembers between jobs whether scenes were left behind.
        services.AddSingleton<DeletedFilesState>();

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
        // Each holds state over more than one delivery. The pending batch makes a burst of
        // deliveries one scan.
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
        services.AddScoped<LibrarySceneIdentityPort>();
        services.AddScoped<EntityFiles>();
        services.AddScoped<OwnedScenePort>();
        services.AddScoped<FileHashPort>();

        // Linking
        services.AddSingleton<LinkingSizes>();
        services.AddScoped<ListedPerformerPort>();
        services.AddScoped<PerformerLister>();
        services.AddScoped<LinkAiming>();
        services.AddScoped<ScenePlaces>();
        services.AddScoped<SceneGiving>();
        services.AddScoped<ScenesMovedTogether>();
        services.AddScoped<SceneHandOver>();
        services.AddScoped<CatalogueReadWait>();
        services.AddScoped<EntityLinking>();
        services.AddScoped<AddedFilesReader>();
        services.AddScoped<AddedFilesPosition>();
        services.AddScoped<AddedFilesHandOver>();
        services.AddScoped<AddedFilesLinking>();
        services.AddScoped<LinkEntityFilesJob>();
        services.AddScoped<LinkSceneFileJob>();
        services.AddScoped<LinkAddedFilesJob>();
        services.AddSingleton<AddedFilesLinkQueue>();
        // Each is written in one scope and read in another.
        services.AddSingleton<ArrivedScenes>();
        services.AddSingleton<AddedFilesLinkState>();

        // Missing One slot for the last entity's catalogue, shared by every request, so the count
        // beside a tab and the page under it are one read of Whisparr.
        services.AddSingleton<InstanceCatalogueCache>();
        services.AddScoped<MissingIdentityResolver>();
        services.AddScoped<MissingSetReader>();
        services.AddScoped<MissingPagePlanner>();
        services.AddScoped<MissingEndpoints>();
        services.AddScoped<MissingBulkEndpoints>();
        services.AddScoped<MissingCardEndpoints>();
        services.AddScoped<HeldSceneRows>();
        services.AddScoped<OwnedCopies>();
        services.AddScoped<SceneMarker>();
        services.AddScoped<MissingBulkJob>();
        services.AddScoped<MissingSearchJob>();

        // Monitoring
        services.AddScoped<EntityMonitoring>();
        services.AddScoped<StudioChanges>();
        services.AddSingleton<SerialGate<StudioChanges>>();
        services.AddScoped<MonitoringEndpoints>();
        services.AddScoped<MissingTrackEndpoints>();
        services.AddScoped<BulkVerbs>();
        services.AddScoped<BulkLinking>();
        services.AddScoped<MonitoringBulkJob>();
        services.AddScoped<SceneAdding>();
        services.AddScoped<SyncScenesJob>();

        // Paths
        services.AddScoped<LibraryRoots>();

        // Pausing
        services.AddScoped<DownloadsPause>();
        services.AddSingleton<SerialGate<DownloadsPause>>();

        AddProviders(services);

        // Releases
        services.AddScoped<SceneReleases>();
        services.AddScoped<FindReleasesJob>();
        // Filled by a job in one scope and read by a later request in another.
        services.AddSingleton<FoundReleaseStore>();

        // Renaming
        services.AddSingleton<RenamerPresence>();
        services.AddScoped<WhisparrRenaming>();

        // Research
        services.AddSingleton<FilesToResearch>();
        // Written in the scope of a scan and read by the worker.
        services.AddSingleton<DownloadResearch>();

        // Scene
        services.AddScoped<SceneReader>();
        services.AddScoped<SceneDetailReader>();
        services.AddScoped<SceneActions>();
        services.AddScoped<SceneBatchLinking>();
        services.AddScoped<SceneBatchJob>();

        // Setup
        services.AddScoped<SetupCheck>();
        services.AddScoped<LibraryPathCheck>();
        services.AddSingleton<SetupReadingHold>();
        services.AddSingleton<SerialGate<SettingChange>>();

        // StuckDownloads
        services.AddSingleton<SerialGate<WhisparrInstance>>();

        // Syncing
        services.AddScoped<SyncCount>();
        services.AddScoped<CountWhatWouldSyncJob>();
        services.AddScoped<SyncLibraryAiming>();
        services.AddScoped<SyncedSceneRegistration>();
        services.AddScoped<SyncLibraryWalk>();
        services.AddScoped<SyncLibraryJob>();
        // Filled by a job in one scope and read by a later request in another.
        services.AddSingleton<SyncPreviewCache>();

        // Whisparr
        WhisparrTransport.Register(services);
    }

    private static void AddProviders(IServiceCollection services)
    {
        // Scoped, so a source that the user changes in Cove is picked up on the next request.
        services.AddScoped<ProviderEndpointPort>();

        // Singleton: pacing has to hold across concurrent requests.
        services.AddSingleton<ProviderPacer>();

        services
            .AddHttpClient<StashDbCatalogue>(client => client.Timeout = WhisparrTransport.RequestTimeout)
            .ConfigurePrimaryHttpMessageHandler(WhisparrTransport.CreateHandler);

        services
            .AddHttpClient<ThePornDbCatalogue>(client =>
                client.Timeout = WhisparrTransport.RequestTimeout)
            .ConfigurePrimaryHttpMessageHandler(WhisparrTransport.CreateHandler);

        // The interface itself is not registered, so nothing can hold a catalogue before Whisparr's
        // source has been read.
        services.AddScoped<ProviderCatalogueSource>(provider =>
        {
            var stashDb = provider.GetRequiredService<StashDbCatalogue>();
            var thePornDb = provider.GetRequiredService<ThePornDbCatalogue>();
            return source => source == MetadataSource.ThePornDb ? thePornDb : stashDb;
        });
    }
}
