using Cove.Plugins;
using Microsoft.Extensions.Logging;
using Renamer.Jobs;
using Renamer.Tests.TestSupport;

namespace Renamer.Tests;

public sealed class InitializeAsyncTests
{
    private const int ObsoleteValuePurgeFailedEvent = 1053;

    private static async Task InitializeWithStoreAsync(FakeStore store, ILogger? log = null)
    {
        // The journal alone, because the extension does not load without one.
        await using var journalDb = await JournalOnlyDatabase.CreateAsync();
        var ext = RenamerFixture.Create();
        ((IStatefulExtension)ext).SetStore(store);
        await ext.InitializeAsync(journalDb.HostServices(log).BuildShipped(ext));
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

        // Reading the value is what fails: it can be too large.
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
        await store.SetAsync(RunSummaryStore.ScanKey, "{\"schemaVersion\":1}");
        await store.SetAsync("last-scan-result", "[legacy]");

        await InitializeWithStoreAsync(store);

        Assert.Equal("{\"schemaVersion\":1}", await store.GetAsync(RunSummaryStore.ScanKey));
        Assert.Null(await store.GetAsync("last-scan-result"));
    }

    [Fact]
    public async Task InitializeAsync_WhenTheDeleteThrows_CompletesAndLogsTheFailureOnce()
    {
        var log = new CapturingLogger<Renamer>();
        var store = new FakeStore { Deleting = _ => throw new InvalidOperationException("store unavailable") };

        await InitializeWithStoreAsync(store, log);

        Assert.Single(log.Entries, e => e.EventId == ObsoleteValuePurgeFailedEvent && e.Error is InvalidOperationException);
    }
}
