using Microsoft.Extensions.DependencyInjection;

namespace WhisparrSync.Whisparr;

/// <summary>Registers what reaches Whisparr.</summary>
internal static class WhisparrServiceRegistration
{
    internal static IServiceCollection AddWhisparr(this IServiceCollection services)
    {
        // The host stands the AddHttpClient stack up before this call.
        WhisparrTransport.Register(services);

        services.AddScoped<WhisparrTargets>();

        // Held per scope, a locked metadata source would be asked for again on every request.
        services.AddSingleton<MetadataSourcePort>();
        return services;
    }
}
