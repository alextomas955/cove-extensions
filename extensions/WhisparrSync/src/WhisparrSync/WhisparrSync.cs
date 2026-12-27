using Cove.Plugins;
using Cove.Sdk;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;
using WhisparrSync.Adding;
using WhisparrSync.Addressing;
using WhisparrSync.Callback;
using WhisparrSync.Connection;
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

public sealed partial class WhisparrSync : FullExtensionBase
{
    // Identity and metadata come from extension.json, which the host applies to this instance
    // (IManifestAware.ApplyManifest) before it reads any of them. The host reads each value straight
    // off the property, so an override declared here overrides the manifest silently.

    private ExtensionIdentity Identity => new(Id, Name);

    private AddedFilesLinkQueue? _addedFiles;

    public override void ConfigureServices(IServiceCollection services, ExtensionContext context)
    {
        ArgumentNullException.ThrowIfNull(services);
        base.ConfigureServices(services, context);

        services.AddSingleton(TimeProvider.System);
        services.AddSingleton(_ => Identity);

        // The host hands an extension its store through SetStore and registers it in no container.
        services.AddScoped(services => new OptionsStore(
            Store, services.GetRequiredService<ILogger<OptionsStore>>()));

        services.AddAdding();
        services.AddAddressing();
        services.AddCallback();
        services.AddConnection();
        services.AddIdentity();
        services.AddImport();
        services.AddJobs();
        services.AddLibrary();
        services.AddLinking();
        services.AddLinkTree();
        services.AddMissing();
        services.AddMonitoring();
        services.AddPaths();
        services.AddProviders();
        services.AddRenaming();
        services.AddScene();
        services.AddSetup();
        services.AddStoredOptions();
        services.AddSyncing();
        services.AddWhisparr();
    }

    public override async Task InitializeAsync(
        IServiceProvider services, CancellationToken ct = default)
    {
        _addedFiles = services.GetRequiredService<AddedFilesLinkQueue>();
        await base.InitializeAsync(services, ct).ConfigureAwait(false);
    }
}
