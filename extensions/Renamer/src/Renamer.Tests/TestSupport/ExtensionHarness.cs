using Cove.Core.Auth;
using Cove.Core.Events;
using Cove.Plugins;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Logging.Abstractions;
using Renamer.Options;

namespace Renamer.Tests.TestSupport;

internal static class ExtensionHarness
{
    internal static async Task<(RenamerHost Extension, FakeStore Store)> CreateUninitializedAsync(RenamerOptions options)
    {
        var (extension, store) = await WithSavedOptionsAsync(options);
        return (new RenamerHost(extension, WithoutADatabase().BuildShipped(extension)), store);
    }

    internal static RenamerHost CreateUninitialized(FakeStore store)
    {
        var extension = RenamerFixture.Create();
        ((IStatefulExtension)extension).SetStore(store);
        return new RenamerHost(extension, WithoutADatabase().BuildShipped(extension));
    }

    internal static async Task<(RenamerHost Extension, FakeStore Store)> CreateOverAsync(
        IServiceCollection services, RenamerOptions options)
    {
        var (extension, store) = await WithSavedOptionsAsync(options);
        var provider = services.BuildShipped(extension);
        await extension.InitializeAsync(provider);
        return (new RenamerHost(extension, provider), store);
    }

    // No provider, so every read of the context throws.
    private static IServiceCollection WithoutADatabase()
        => new ServiceCollection()
            .AddScoped(_ => new DbContext(new DbContextOptions<DbContext>()))
            .AddSingleton<IEventBus>(new CapturingEventBus())
            .AddExtensionScopes();

    private static async Task<(Renamer Extension, FakeStore Store)> WithSavedOptionsAsync(RenamerOptions options)
    {
        var store = new FakeStore();
        await new OptionsStore(store, NullLogger.Instance).SaveAsync(options);

        var extension = RenamerFixture.Create();
        ((IStatefulExtension)extension).SetStore(store);
        return (extension, store);
    }

    // Every scope gets the one context the test reads. A path with a scope for each worker would race on it.
    internal static Task<(RenamerHost Extension, FakeStore Store)> CreateWithSharedContextAsync(
        DbContext db, RenamerOptions options, params string[] libraryPaths)
        => CreateWithSharedContextAsync(db, options, new CapturingEventBus(), libraryPaths);

    internal static Task<(RenamerHost Extension, FakeStore Store)> CreateWithSharedContextAsync(
        DbContext db, RenamerOptions options, IEventBus bus, params string[] libraryPaths)
        => CreateOverAsync(
            new ServiceCollection()
                .AddSingleton(db)
                .AddSingleton(bus)
                .AddLibraryPaths(libraryPaths)
                .AddExtensionScopes(),
            options);

    // Every scope gets its own context, as in Cove. Contexts that share one connection need
    // SameVolumeConcurrency = 1.
    internal static Task<(RenamerHost Extension, FakeStore Store)> CreateWithScopedContextsAsync(
        Func<DbContext> newContext,
        RenamerOptions options,
        string[]? libraryPaths = null,
        IEventBus? bus = null,
        IAuthorizationService? authorization = null,
        ILogger? log = null)
    {
        var services = new ServiceCollection()
            .AddScoped(_ => newContext())
            .AddSingleton(bus ?? new CapturingEventBus())
            .AddLibraryPaths(libraryPaths ?? [])
            .AddExtensionScopes();
        if (authorization is not null)
        {
            services.AddSingleton(authorization);
        }

        if (log is not null)
        {
            services.AddCapturedLog(log);
        }

        return CreateOverAsync(services, options);
    }
}
