using Microsoft.Extensions.DependencyInjection;

namespace WhisparrSync.Whisparr;

/// <summary>Registers what reaches Whisparr.</summary>
internal static class WhisparrServiceRegistration
{
    internal static IServiceCollection AddWhisparr(this IServiceCollection services)
    {
        // The host stands the AddHttpClient stack up before this call.
        WhisparrTransport.Register(services);
        return services;
    }
}
