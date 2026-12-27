using Microsoft.Extensions.DependencyInjection;

namespace WhisparrSync.Identity;

/// <summary>Registers the reads of what the library knows a studio or performer by.</summary>
internal static class IdentityServiceRegistration
{
    internal static IServiceCollection AddIdentity(this IServiceCollection services)
    {
        services.AddScoped<EntityIdentityPort>();
        services.AddScoped<EntityNamePort>();
        return services;
    }
}
