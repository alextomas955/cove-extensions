using Cove.Core.Auth;
using Cove.Plugins;
using Microsoft.Extensions.DependencyInjection;

namespace Cove.Extensions.Shared;

/// <summary>Runs work as <see cref="CovePrincipal.System()"/>.</summary>
/// <remarks>
/// Background work runs as whichever caller reached it, and Cove's query filters then hide rows without an
/// error. With no principal at all the filters are off too, so a test without one does not show this.
/// <para>
/// A job for a user's request runs as System too, and checks each entity against a copy of that user's
/// principal. A request itself stays on its caller.
/// </para>
/// </remarks>
public static class RunAsSystem
{
    /// <summary>Restores the previous principal also when the body throws.</summary>
    public static async Task<T> RunAsSystemAsync<T>(IServiceProvider scopeServices, Func<Task<T>> body)
    {
        var principals = scopeServices.GetService<ICurrentPrincipalAccessor>();
        var previousPrincipal = principals?.Current;
        principals?.Set(CovePrincipal.System());
        try
        {
            return await body();
        }
        finally
        {
            principals?.Set(previousPrincipal);
        }
    }

    public static Task RunAsSystemAsync(IServiceProvider scopeServices, Func<Task> body)
        => RunAsSystemAsync(scopeServices, async () =>
        {
            await body();
            return true;
        });

    /// <summary>Runs the body in a new scope, which is disposed when the body's task ends.</summary>
    /// <remarks>
    /// Cove keeps an extension's services alive while a scope of <paramref name="scopes"/> is open, and does
    /// not count a scope of the container's own factory. After the extension is disabled a new scope is refused
    /// with an <see cref="InvalidOperationException"/>.
    /// </remarks>
    public static async Task<T> RunInSystemScopeAsync<T>(
        IExtensionServiceScopeFactory scopes, Func<IServiceProvider, Task<T>> body)
    {
        await using var scope = scopes.CreateAsyncScope();
        return await RunAsSystemAsync(scope.ServiceProvider, () => body(scope.ServiceProvider));
    }

    public static Task RunInSystemScopeAsync(
        IExtensionServiceScopeFactory scopes, Func<IServiceProvider, Task> body)
        => RunInSystemScopeAsync(scopes, async services =>
        {
            await body(services);
            return true;
        });
}
