using Cove.Plugins;
using Microsoft.Extensions.DependencyInjection;

namespace Cove.Extensions.Shared.Testing;

/// <summary>The scope factory Cove gives an extension, without Cove's count of the open scopes.</summary>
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
