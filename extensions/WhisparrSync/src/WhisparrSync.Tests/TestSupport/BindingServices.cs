using Cove.Core.Auth;
using Cove.Core.Interfaces;
using Microsoft.Extensions.DependencyInjection;
using WhisparrSync.Adding;
using WhisparrSync.Addressing;
using WhisparrSync.Connection;
using WhisparrSync.Import;
using WhisparrSync.Library;
using WhisparrSync.Missing;
using WhisparrSync.Monitoring;
using WhisparrSync.Options;
using WhisparrSync.Providers;
using WhisparrSync.Setup;
using WhisparrSync.Whisparr;

namespace WhisparrSync.Tests.TestSupport;

// Minimal-API binding treats an unregistered complex type as a second body parameter and throws
// while the route is being mapped, so every non-body parameter type has to resolve here. Nothing is
// ever dereferenced, which keeps a registration-only host off a real database.
internal static class BindingServices
{
    public static IServiceCollection AddWhisparrSyncBindingServices(this IServiceCollection services)
    {
        services.AddSingleton<ICurrentPrincipalAccessor>(_ => null!);
        services.AddSingleton<ConnectionTestRunner>(_ => null!);
        services.AddSingleton<IJobService>(_ => null!);
        services.AddSingleton<WhisparrClientSource>(static (IServiceProvider _) => null!);
        services.AddSingleton<IEntityIdentityPort>(_ => null!);
        services.AddSingleton<LibraryStatusPort>(_ => null!);
        services.AddSingleton<ILibraryCardIdentityPort>(_ => null!);
        services.AddSingleton<SyncPreviewCache>(_ => null!);
        services.AddSingleton<CredentialPort>(_ => null!);
        services.AddSingleton<CallbackSecretPort>(_ => null!);
        services.AddSingleton<ProviderEndpointPort>(_ => null!);
        services.AddSingleton<MissingPagePlanner>(_ => null!);
        services.AddSingleton<OptionsStore>(_ => null!);
        services.AddSingleton<ICoveLibraryPort>(_ => null!);
        services.AddSingleton<FolderAddressPort>(_ => null!);
        services.AddSingleton<QualityProfileReader>(_ => null!);
        services.AddSingleton<OptionsWriteGate>(_ => null!);
        services.AddSingleton<RegistrationGate>(_ => null!);
        services.AddSingleton<TimeProvider>(_ => null!);
        services.AddSingleton<SetupReadingHold>(_ => null!);

        // The bundles the route lambdas name. Registered so the minimal-API binder reads each as a
        // service rather than as a body.
        services.AddSingleton<WhisparrAccess>(_ => null!);
        services.AddSingleton<WhisparrRenaming>(_ => null!);
        services.AddSingleton<BackgroundWork>(_ => null!);
        services.AddSingleton<MissingEntryAccess>(_ => null!);
        services.AddSingleton<OptionsWriting>(_ => null!);
        services.AddSingleton<CallbackAddressing>(_ => null!);
        services.AddSingleton<CallbackRegistering>(_ => null!);
        return services;
    }
}
