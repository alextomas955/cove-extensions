using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;

namespace Renamer.Tests.TestSupport;

// Puts the extension's own registrations over the services a test stands in for the host with.
internal static class ShippedServices
{
    internal static IServiceCollection AddShipped(this IServiceCollection services, Renamer extension)
    {
        extension.ConfigureServices(services.AddLogging(), new Cove.Plugins.ExtensionContext
        {
            Configuration = new ConfigurationBuilder().Build(),
            DataDirectory = string.Empty,
            CoveVersion = string.Empty,
        });
        return services;
    }

    // Scopes are validated, as Cove validates them.
    internal static ServiceProvider BuildShipped(this IServiceCollection services, Renamer extension)
        => services.AddShipped(extension).BuildServiceProvider(validateScopes: true);

    // Hands every category of the container to one logger.
    internal static IServiceCollection AddCapturedLog(this IServiceCollection services, ILogger log)
        => services.AddLogging(logging => logging
            .SetMinimumLevel(LogLevel.Trace)
            .AddProvider(new OneLoggerProvider(log)));

    private sealed class OneLoggerProvider(ILogger log) : ILoggerProvider
    {
        public ILogger CreateLogger(string categoryName) => log;

        public void Dispose()
        {
        }
    }
}
