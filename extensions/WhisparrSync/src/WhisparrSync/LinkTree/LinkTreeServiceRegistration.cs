using Microsoft.Extensions.DependencyInjection;

namespace WhisparrSync.LinkTree;

/// <summary>Registers what keeps the folder of hard links on disk.</summary>
internal static class LinkTreeServiceRegistration
{
    internal static IServiceCollection AddLinkTree(this IServiceCollection services)
    {
        services.AddScoped<FileRefusalLog>();
        services.AddScoped<TreeReconcileStep>();
        services.AddScoped<TreeSweepStep>();

        return services;
    }
}
