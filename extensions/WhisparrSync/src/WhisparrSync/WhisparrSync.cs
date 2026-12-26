using Cove.Plugins;
using Cove.Sdk;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Logging.Abstractions;
using WhisparrSync.Adding;
using WhisparrSync.Addressing;
using WhisparrSync.Connection;
using WhisparrSync.Identity;
using WhisparrSync.Import;
using WhisparrSync.Jobs;
using WhisparrSync.Library;
using WhisparrSync.Linking;
using WhisparrSync.Missing;
using WhisparrSync.Monitoring;
using WhisparrSync.Options;
using WhisparrSync.Paths;
using WhisparrSync.Providers;
using WhisparrSync.Renaming;
using WhisparrSync.Scene;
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

        services.AddSingleton(TimeProvider.System);
        services.AddSingleton(_ => Identity);
        services.AddScoped(_ => NewOptionsStore());

        services.AddAdding();
        services.AddAddressing();
        services.AddConnection();
        services.AddIdentity();
        services.AddImport();
        services.AddJobs();
        services.AddLibrary();
        services.AddLinking();
        services.AddMissing();
        services.AddMonitoring();
        services.AddPaths();
        services.AddProviders();
        services.AddRenaming();
        services.AddScene();
        services.AddSetup();
        services.AddStoredOptions();
        services.AddWhisparr();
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
