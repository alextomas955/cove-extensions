using Cove.Core.Events;
using Cove.Data;
using Cove.Plugins;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;
using Renamer.Tests.TestSupport;

namespace Renamer.Tests;

// What a load does to the values only older versions wrote to the store.
public sealed class InitializeAsyncTests
{
    // The catch that keeps a load completing when an obsolete value cannot be deleted.
    private const int ObsoleteValuePurgeFailedEvent = 1053;

    private sealed class ThrowingDeleteStore : IExtensionStore
    {
        public Task<string?> GetAsync(string key, CancellationToken ct = default) => Task.FromResult<string?>(null);
        public Task SetAsync(string key, string value, CancellationToken ct = default) => Task.CompletedTask;
        public Task DeleteAsync(string key, CancellationToken ct = default)
            => throw new InvalidOperationException("store unavailable");
        public Task<Dictionary<string, string>> GetAllAsync(CancellationToken ct = default)
            => Task.FromResult(new Dictionary<string, string>());
    }

    private static async Task InitializeWithStoreAsync(IExtensionStore store)
    {
        // A database carrying the journal and nothing else: the extension refuses to load without a
        // readable journal, and these tests are about what load does to the store.
        await using var journalDb = await JournalOnlyDatabase.CreateAsync();
        var ext = RenamerFixture.Create();
        ((IStatefulExtension)ext).SetStore(store);
        await ext.InitializeAsync(journalDb.BuildProvider());
    }

    [Theory]
    [InlineData("last-scan-result")]
    [InlineData("revertlog")]
    [InlineData("journal-schema")]
    public async Task InitializeAsync_WithAnObsoleteValue_DeletesIt_WithoutEverReadingIt(string key)
    {
        var store = new FakeStore();
        await store.SetAsync(key, "[an oversized value]");
        store.GetKeys.Clear();

        await InitializeWithStoreAsync(store);

        // Reading the value to decide whether to delete it is the one operation guaranteed to hurt: the
        // host's bulk read already fails on it, and its own delete materializes the row it removes.
        Assert.DoesNotContain(key, store.GetKeys);
        Assert.Null(await store.GetAsync(key));
    }

    [Fact]
    public async Task InitializeAsync_WithNoObsoleteValue_CompletesAndWritesNothing()
    {
        var store = new FakeStore();
        int setsBefore = store.SetCallCount;

        await InitializeWithStoreAsync(store);

        Assert.Equal(setsBefore, store.SetCallCount);
    }

    [Fact]
    public async Task InitializeAsync_LeavesAPreExistingScanSummaryUntouched()
    {
        var store = new FakeStore();
        await store.SetAsync(Renamer.LastScanSummaryKey, "{\"schemaVersion\":1}");
        await store.SetAsync("last-scan-result", "[legacy]");

        await InitializeWithStoreAsync(store);

        Assert.Equal("{\"schemaVersion\":1}", await store.GetAsync(Renamer.LastScanSummaryKey));
        Assert.Null(await store.GetAsync("last-scan-result"));
    }

    [Fact]
    public async Task InitializeAsync_WhenTheDeleteThrows_CompletesAndLogsTheFailureOnce()
    {
        // A load that refuses to finish because the cleanup failed leaves the user strictly worse off.
        var (db, conn) = await CoveContextFactory.CreateSqliteContextAsync();
        await db.DisposeAsync();
        try
        {
            var log = new CapturingLogger<Renamer>();
            var services = new ServiceCollection();
            services.AddScoped<DbContext>(_ => new CoveContext(
                new DbContextOptionsBuilder<CoveContext>().UseSqlite(conn).Options, principalAccessor: null));
            services.AddSingleton<IEventBus>(new CapturingEventBus());
            services.AddSingleton<ILogger<Renamer>>(log);

            var ext = RenamerFixture.Create();
            ((IStatefulExtension)ext).SetStore(new ThrowingDeleteStore());
            await ext.InitializeAsync(services.BuildServiceProvider());

            Assert.Single(log.Entries, e => e.EventId == ObsoleteValuePurgeFailedEvent && e.Error is InvalidOperationException);
        }
        finally
        {
            await conn.DisposeAsync();
        }
    }
}
