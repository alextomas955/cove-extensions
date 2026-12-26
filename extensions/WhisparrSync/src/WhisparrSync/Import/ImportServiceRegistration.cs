using Microsoft.Extensions.DependencyInjection;
using WhisparrSync.Diagnostics;

namespace WhisparrSync.Import;

/// <summary>Registers what takes a file into the library.</summary>
internal static class ImportServiceRegistration
{
    internal static IServiceCollection AddImport(this IServiceCollection services)
    {
        services.AddScoped<CoveLibraryPort>();
        services.AddScoped<VideoDetailsPort>();
        services.AddScoped<ArrivedFiles>();
        services.AddScoped<ReportedRootPort>();
        services.AddScoped<DeliveredIdentities>();
        services.AddScoped<ImportCore>();
        services.AddScoped<BackstopWalk>();
        services.AddScoped<BackstopPass>();

        // Each holds state spanning more than one delivery. The pending batch is what makes a burst of
        // deliveries one scan instead of one each, and the root cache is what keeps each delivered
        // file from a reading of its own.
        services.AddSingleton<FollowUpScanCoalescer>();
        services.AddSingleton<ImportFollowUp>();
        services.AddSingleton<BackstopRefusalTrail>();
        services.AddSingleton<ReportedRootCache>();
        services.AddSingleton<SerialGate<ImportCore>>();
        return services;
    }
}
