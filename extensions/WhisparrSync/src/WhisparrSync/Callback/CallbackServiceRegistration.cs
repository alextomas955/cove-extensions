using Microsoft.Extensions.DependencyInjection;

namespace WhisparrSync.Callback;

/// <summary>Registers the webhook Whisparr reports its imports to.</summary>
internal static class CallbackServiceRegistration
{
    internal static IServiceCollection AddCallback(this IServiceCollection services)
    {
        services.AddScoped<CallbackSecretPort>();
        services.AddScoped<ImportWebhook>();
        services.AddScoped<CallbackRegistrar>();
        services.AddScoped<CallbackViewReader>();
        services.AddScoped<CallbackRepair>();

        // A gate held per scope would hold back no other request.
        services.AddSingleton<SerialGate<ImportWebhook>>();
        services.AddSingleton<MachineAddressSource>(CallbackCandidates.OfThisMachine);

        return services;
    }
}
