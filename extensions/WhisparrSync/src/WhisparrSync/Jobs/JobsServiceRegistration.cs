using Microsoft.Extensions.DependencyInjection;

namespace WhisparrSync.Jobs;

/// <summary>Registers what starts and runs a job.</summary>
internal static class JobsServiceRegistration
{
    internal static IServiceCollection AddJobs(this IServiceCollection services)
    {
        services.AddSingleton<JobQueue>();
        services.AddScoped<EntityJobs>();
        services.AddScoped<SetupRecheck>();
        services.AddScoped<SelectionRun>();
        return services;
    }
}
