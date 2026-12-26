using Microsoft.Extensions.DependencyInjection;

namespace WhisparrSync.Addressing;

/// <summary>Registers the reading of one folder by both systems.</summary>
internal static class AddressingServiceRegistration
{
    internal static IServiceCollection AddAddressing(this IServiceCollection services)
    {
        services.AddScoped<SampleFilePort>();
        services.AddScoped<FolderAddressPort>();
        services.AddScoped<LibraryPathReader>();

        // One reading serves every folder under a root, so a cache held per scope would take the
        // reading again on every request.
        services.AddSingleton<FolderAgreementCache>();
        return services;
    }
}
