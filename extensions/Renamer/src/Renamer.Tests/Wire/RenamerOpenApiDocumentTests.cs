using Cove.Core.Auth;
using Cove.Core.Interfaces;
using Cove.Plugins;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Renamer.Tests.TestSupport;

namespace Renamer.Tests.Wire;

public sealed class RenamerOpenApiDocumentTests : ExtensionOpenApiDocumentTests
{
    protected override IApiExtension CreateExtension()
    {
        var extension = RenamerFixture.Create();
        ((IStatefulExtension)extension).SetStore(new FakeStore());
        return extension;
    }

    // The shipped registrations, after what Cove registers itself. Minimal-API binding takes an
    // unregistered type for a body parameter, so a route that takes a service neither of them has fails
    // to mount here, as it would in Cove. No service is resolved.
    protected override void ConfigureBindingServices(IServiceCollection services)
    {
        services.AddSingleton<DbContext>(_ => null!);
        services.AddSingleton<ICurrentPrincipalAccessor>(_ => null!);
        services.AddSingleton<IJobService>(_ => null!);
        services.AddSingleton<IAuthorizationService>(_ => null!);
        services.AddSingleton<IExtensionServiceScopeFactory>(_ => null!);
        services.AddShipped(RenamerFixture.Create());
    }
}
