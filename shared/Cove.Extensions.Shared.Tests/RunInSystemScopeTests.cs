using Cove.Core.Auth;
using Cove.Plugins;
using Microsoft.Extensions.DependencyInjection;

namespace Cove.Extensions.Shared.Tests;

public sealed class RunInSystemScopeTests
{
    private static ServiceProvider ProviderWith(ICurrentPrincipalAccessor accessor) =>
        new ServiceCollection()
            .AddSingleton(accessor)
            .AddScoped<ScopedMarker>()
            .AddExtensionScopes()
            .BuildServiceProvider();

    private sealed class ScopedMarker : IDisposable
    {
        public bool Disposed { get; private set; }

        public void Dispose() => Disposed = true;
    }

    [Fact]
    public async Task TheBody_RunsElevated_OverTheNewScopesServices_AndReturnsItsValue()
    {
        var accessor = FakePrincipalAccessor.WithPermissions();
        var caller = accessor.Current;
        await using var provider = ProviderWith(accessor);

        PrincipalKind? seenInside = null;
        IServiceProvider? handed = null;

        int returned = await RunAsSystem.RunInSystemScopeAsync(
            provider.GetRequiredService<IExtensionServiceScopeFactory>(),
            services =>
            {
                seenInside = accessor.Current?.Kind;
                handed = services;
                return Task.FromResult(5);
            });

        Assert.Equal(PrincipalKind.System, seenInside);
        Assert.Equal(5, returned);
        Assert.NotNull(handed);

        Assert.NotSame(provider, handed);
        Assert.Same(caller, accessor.Current);
    }

    [Fact]
    public async Task TheVoidOverload_RunsTheBodyElevated_AndRestoresTheCaller()
    {
        var accessor = FakePrincipalAccessor.WithPermissions();
        var caller = accessor.Current;
        await using var provider = ProviderWith(accessor);

        PrincipalKind? seenInside = null;
        await RunAsSystem.RunInSystemScopeAsync(
            provider.GetRequiredService<IExtensionServiceScopeFactory>(),
            services =>
            {
                seenInside = accessor.Current?.Kind;
                return Task.CompletedTask;
            });

        Assert.Equal(PrincipalKind.System, seenInside);
        Assert.Same(caller, accessor.Current);
    }

    [Fact]
    public async Task TheScope_IsDisposedWhenTheBodyCompletes()
    {
        var accessor = FakePrincipalAccessor.WithPermissions();
        await using var provider = ProviderWith(accessor);

        ScopedMarker? resolved = null;
        await RunAsSystem.RunInSystemScopeAsync(
            provider.GetRequiredService<IExtensionServiceScopeFactory>(),
            services =>
            {
                resolved = services.GetRequiredService<ScopedMarker>();
                Assert.False(resolved.Disposed);
                return Task.CompletedTask;
            });

        Assert.NotNull(resolved);
        Assert.True(resolved!.Disposed);
    }

    [Fact]
    public async Task ABodyThatThrows_SurfacesTheException_AndStillRestoresTheCaller_AndDisposesTheScope()
    {
        var accessor = FakePrincipalAccessor.WithPermissions();
        var caller = accessor.Current;
        await using var provider = ProviderWith(accessor);

        ScopedMarker? resolved = null;
        var thrown = await Assert.ThrowsAsync<InvalidOperationException>(
            () => RunAsSystem.RunInSystemScopeAsync(
                provider.GetRequiredService<IExtensionServiceScopeFactory>(),
                services =>
                {
                    resolved = services.GetRequiredService<ScopedMarker>();
                    throw new InvalidOperationException("the detached body failed");
                }));

        Assert.Equal("the detached body failed", thrown.Message);
        Assert.Same(caller, accessor.Current);
        Assert.NotNull(resolved);
        Assert.True(resolved!.Disposed);
    }

    [Fact]
    public async Task APriorPrincipalThatWasAbsent_ComesBackAbsent_AndNotAsADefault()
    {
        var accessor = new FakePrincipalAccessor();
        await using var provider = ProviderWith(accessor);

        PrincipalKind? seenInside = null;
        await RunAsSystem.RunInSystemScopeAsync(
            provider.GetRequiredService<IExtensionServiceScopeFactory>(),
            services =>
            {
                seenInside = accessor.Current?.Kind;
                return Task.CompletedTask;
            });

        Assert.Equal(PrincipalKind.System, seenInside);
        Assert.Null(accessor.Current);
    }

    [Fact]
    public async Task AScopeWithNoAccessor_RunsTheBody_AndReturnsItsValue()
    {
        await using var provider = new ServiceCollection().AddExtensionScopes().BuildServiceProvider();

        int returned = await RunAsSystem.RunInSystemScopeAsync(
            provider.GetRequiredService<IExtensionServiceScopeFactory>(),
            services => Task.FromResult(11));

        Assert.Equal(11, returned);
    }
}
