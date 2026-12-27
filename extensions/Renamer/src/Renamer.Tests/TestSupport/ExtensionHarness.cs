using Cove.Core.Auth;
using Cove.Core.Events;
using Cove.Plugins;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Logging.Abstractions;
using Renamer.Options;

namespace Renamer.Tests.TestSupport;

// Builds the extension with options saved to its store.
internal static class ExtensionHarness
{
    // For a path that needs the saved options and none of the seams InitializeAsync captures.
    internal static async Task<(Renamer Extension, FakeStore Store)> CreateUninitializedAsync(RenamerOptions options)
    {
        var store = new FakeStore();
        await new OptionsStore(store, NullLogger.Instance).SaveAsync(options);

        var extension = RenamerFixture.Create();
        ((IStatefulExtension)extension).SetStore(store);
        return (extension, store);
    }

    internal static async Task<(Renamer Extension, FakeStore Store)> CreateOverAsync(
        IServiceProvider services, RenamerOptions options)
    {
        var created = await CreateUninitializedAsync(options);
        await created.Extension.InitializeAsync(services);
        return created;
    }

    // Every scope resolves the one seeded context the test also reads, so a test asserts on the rows
    // the extension wrote. Only single-scope paths may use it: a path that opens one scope per worker
    // would race on a DbContext that is not thread-safe.
    internal static Task<(Renamer Extension, FakeStore Store)> CreateWithSharedContextAsync(
        DbContext db, RenamerOptions options, params string[] libraryPaths)
        => CreateWithSharedContextAsync(db, options, new CapturingEventBus(), libraryPaths);

    internal static Task<(Renamer Extension, FakeStore Store)> CreateWithSharedContextAsync(
        DbContext db, RenamerOptions options, IEventBus bus, params string[] libraryPaths)
        => CreateOverAsync(
            new ServiceCollection()
                .AddSingleton(db)
                .AddSingleton(bus)
                .AddLibraryPaths(libraryPaths)
                .AddExtensionScopes()
                .BuildServiceProvider(),
            options);

    // Every scope resolves a context of its own, the production shape. Give the contexts a connection
    // each, from SharedCacheSqlite, and the parallel workers of a batch genuinely run at once. Contexts
    // that share one connection need SameVolumeConcurrency = 1.
    internal static Task<(Renamer Extension, FakeStore Store)> CreateWithScopedContextsAsync(
        Func<DbContext> newContext,
        RenamerOptions options,
        string[]? libraryPaths = null,
        IEventBus? bus = null,
        IAuthorizationService? authorization = null,
        ILogger<Renamer>? log = null)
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
            services.AddSingleton(log);
        }

        return CreateOverAsync(services.BuildServiceProvider(), options);
    }
}
