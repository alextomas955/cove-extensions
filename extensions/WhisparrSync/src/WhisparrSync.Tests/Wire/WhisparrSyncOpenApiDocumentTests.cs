using Cove.Core.Auth;
using Cove.Core.Interfaces;
using Cove.Plugins;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using WhisparrSync.Tests.TestSupport;

namespace WhisparrSync.Tests.Wire;

public sealed class WhisparrSyncOpenApiDocumentTests : ExtensionOpenApiDocumentTests
{
    protected override IApiExtension CreateExtension() => WhisparrSyncFixture.Create();

    // The shipped registrations, after what Cove registers itself. A route that takes a service neither
    // of them has fails to mount here, as it would in Cove. No service is resolved.
    protected override void ConfigureBindingServices(IServiceCollection services)
    {
        services.AddSingleton<ICurrentPrincipalAccessor>(_ => null!);
        services.AddSingleton<IJobService>(_ => null!);
        services.AddSingleton<IExtensionServiceScopeFactory>(_ => null!);
        CreateExtension().ConfigureServices(services, new ExtensionContext
        {
            Configuration = new ConfigurationBuilder().Build(),
            DataDirectory = string.Empty,
            CoveVersion = string.Empty,
        });
    }
}
