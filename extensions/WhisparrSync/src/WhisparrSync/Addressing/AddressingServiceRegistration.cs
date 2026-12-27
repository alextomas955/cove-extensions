using Microsoft.Extensions.DependencyInjection;

namespace WhisparrSync.Addressing;

/// <summary>Registers the reading of one folder by both systems.</summary>
internal static class AddressingServiceRegistration
{
    internal static IServiceCollection AddAddressing(this IServiceCollection services)
    {
        services.AddScoped<SampleFilePort>();
        services.AddScoped<ReportedRootPort>();
        services.AddScoped<FolderAddressPort>();
        services.AddScoped<LibraryPathReader>();
        services.AddScoped<OutboundRefusals>();

        // One reading serves every folder and file under a root, so a cache held per scope would take the
        // reading again on every request.
        services.AddSingleton<FolderAgreementCache>();
        services.AddSingleton<ReportedRootCache>();
        return services;
    }
}
