using Cove.Plugins;
using Microsoft.Extensions.DependencyInjection;

namespace Cove.Extensions.Shared.Testing;

/// <summary>
/// Gives a plain container the scope factory Cove hands an extension. Cove's own also counts the open
/// scopes, which this one does not.
/// </summary>
public static class ExtensionScopes
{
    public static IServiceCollection AddExtensionScopes(this IServiceCollection services)
        => services.AddSingleton<IExtensionServiceScopeFactory, ContainerScopes>();

    private sealed class ContainerScopes(IServiceScopeFactory scopes) : IExtensionServiceScopeFactory
    {
        public IServiceScope CreateScope() => scopes.CreateScope();

        public AsyncServiceScope CreateAsyncScope() => scopes.CreateAsyncScope();
    }
}
