using Microsoft.Extensions.DependencyInjection;

namespace WhisparrSync.Adding;

/// <summary>Registers what adding to Whisparr needs.</summary>
internal static class AddingServiceRegistration
{
    internal static IServiceCollection AddAdding(this IServiceCollection services)
    {
        services.AddScoped<AddDefaultsResolver>();
        services.AddScoped<EntityRoot>();
        services.AddScoped<QualityProfileReader>();
        return services;
    }
}
