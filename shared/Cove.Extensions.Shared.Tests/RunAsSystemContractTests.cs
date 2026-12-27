using Cove.Core.Auth;
using Microsoft.Extensions.DependencyInjection;

namespace Cove.Extensions.Shared.Tests;

public sealed class RunAsSystemContractTests
{
    [Fact]
    public async Task TheGenericOverload_ElevatesForTheBody_ReturnsItsValue_AndRestoresTheCaller()
    {
        var accessor = Caller();
        var caller = accessor.Current;

        PrincipalKind? seenInside = null;
        int returned = await RunAsSystem.RunAsSystemAsync(
            ProviderWith(accessor),
            () =>
            {
                seenInside = accessor.Current?.Kind;
                return Task.FromResult(7);
            });

        Assert.Equal(PrincipalKind.System, seenInside);
        Assert.Equal(7, returned);
        Assert.Same(caller, accessor.Current);
    }

    [Fact]
    public async Task TheVoidOverload_ElevatesForTheBody_AndRestoresTheCaller()
    {
        var accessor = Caller();
        var caller = accessor.Current;

        PrincipalKind? seenInside = null;
        Func<Task> body = () =>
        {
            seenInside = accessor.Current?.Kind;
            return Task.CompletedTask;
        };

        await RunAsSystem.RunAsSystemAsync(ProviderWith(accessor), body);

        Assert.Equal(PrincipalKind.System, seenInside);
        Assert.Same(caller, accessor.Current);
    }

    [Fact]
    public async Task ABodyThatThrows_SurfacesTheException_AndStillRestoresTheCaller()
    {
        var accessor = Caller();
        var caller = accessor.Current;

        PrincipalKind? seenInside = null;
        Func<Task> failing = () =>
        {
            seenInside = accessor.Current?.Kind;
            throw new InvalidOperationException("the body failed");
        };

        var thrown = await Assert.ThrowsAsync<InvalidOperationException>(
            () => RunAsSystem.RunAsSystemAsync(ProviderWith(accessor), failing));

        Assert.Equal("the body failed", thrown.Message);
        Assert.Equal(PrincipalKind.System, seenInside);

        Assert.Same(caller, accessor.Current);
    }

    [Fact]
    public async Task APriorPrincipalThatWasAbsent_ComesBackAbsent_AndNotAsADefault()
    {
        var accessor = new FakePrincipalAccessor();

        PrincipalKind? seenInside = null;
        await RunAsSystem.RunAsSystemAsync(
            ProviderWith(accessor),
            () =>
            {
                seenInside = accessor.Current?.Kind;
                return Task.FromResult(true);
            });

        Assert.Equal(PrincipalKind.System, seenInside);
        Assert.Null(accessor.Current);
    }

    [Fact]
    public async Task AScopeWithNoAccessor_RunsTheBodyUnchanged_AndReturnsItsValue()
    {
        bool ran = false;

        int returned = await RunAsSystem.RunAsSystemAsync(
            new ServiceCollection().BuildServiceProvider(),
            () =>
            {
                ran = true;
                return Task.FromResult(11);
            });

        Assert.True(ran);
        Assert.Equal(11, returned);
    }

    private static FakePrincipalAccessor Caller() => FakePrincipalAccessor.WithPermissions();

    private static ServiceProvider ProviderWith(ICurrentPrincipalAccessor accessor) =>
        new ServiceCollection().AddSingleton(accessor).BuildServiceProvider();
}
