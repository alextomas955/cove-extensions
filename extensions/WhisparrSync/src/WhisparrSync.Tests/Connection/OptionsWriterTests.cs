using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;
using WhisparrSync.Connection;
using WhisparrSync.Contracts;
using WhisparrSync.Options;
using WhisparrSync.Tests.TestSupport;

namespace WhisparrSync.Tests.Connection;

// The store waits on a signal that a case releases, so a case chooses the moment one writer has
// loaded and not yet saved.
public sealed class OptionsWriterTests
{
    private const string StoredWatermark = "2026-01-01T00:00:00+00:00";

    // The interval is a string where the model declares an int, which is what fails the bind. A
    // save built on the defaults would replace the watermark.
    private const string UnbindableBlob = $$"""
        {"connection":{"backstopWatermarkUtc":"{{StoredWatermark}}"},"upgradeBehavior":"every so often"}
        """;

    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    [Fact]
    public async Task TwoSavesThatMeetBothSurviveInTheStoredBlob()
    {
        await using var host = await WhisparrSyncHost.StartAsync();
        var parked = new Parked();
        host.Store.Reading = _ => parked.ArriveAsync();

        var web = SaveAsync(host, new { webAddress = "https://whisparr.example.net" });
        await parked.Begun;
        var behavior = SaveAsync(host, new { upgradeBehavior = "replace" });

        // Both writers are now as far as they can get: one inside the gate at its load, the other
        // waiting for the gate or, with no gate, at a load of its own.
        await HappenedOrLapsedAsync(() => Task.FromResult(parked.Arrived >= 2));
        parked.Release();
        await Task.WhenAll(web, behavior).WaitAsync(WhisparrSyncHost.Budget, Ct);

        var stored = await host.StoredOptionsAsync();
        Assert.Equal("https://whisparr.example.net", stored.WhisparrWebAddress);
        Assert.Equal(UpgradeBehavior.Replace, stored.UpgradeBehavior);
    }

    // A settings save writes the connection row and then the blob. Written outside the gate, two
    // saves could leave the row of one beside the blob of the other.
    [Fact]
    public async Task TheConnectionRowOfASecondSaveWaitsForTheBlobOfTheFirst()
    {
        await using var host = await WhisparrSyncHost.StartAsync();
        var parked = new Parked();
        host.Store.Writing = _ => parked.ArriveAsync();

        var first = SaveAsync(host, new { connection = new { address = "http://first:6969" } });
        await parked.Begun;
        Assert.Equal("http://first:6969", (await host.StoredConnectionAsync())?.Address);

        var second = SaveAsync(host, new { connection = new { address = "http://second:6969" } });
        await HappenedOrLapsedAsync(
            async () => (await host.StoredConnectionAsync())?.Address != "http://first:6969");
        Assert.Equal("http://first:6969", (await host.StoredConnectionAsync())?.Address);

        parked.Release();
        await Task.WhenAll(first, second).WaitAsync(WhisparrSyncHost.Budget, Ct);
        Assert.Equal("http://second:6969", (await host.StoredConnectionAsync())?.Address);
    }

    [Fact]
    public async Task ASaveThatChangesNothingWritesNothing()
    {
        await using var host = await WhisparrSyncHost.StartAsync();
        await SaveAsync(host, new { upgradeBehavior = "replace" });
        var writes = host.Store.SetCallCount;

        Assert.Equal(UpgradeBehavior.Replace, (await SaveAsync(host, new { upgradeBehavior = "replace" })).UpgradeBehavior);

        Assert.Equal(writes, host.Store.SetCallCount);
    }

    [Fact]
    public async Task ASaveThatFailsLeavesTheGateOpenForTheNext()
    {
        await using var host = await WhisparrSyncHost.StartAsync();
        host.Store.Reading = _ => throw new InvalidOperationException("Cove's database is down.");
        await Assert.ThrowsAsync<InvalidOperationException>(
            () => SaveAsync(host, new { upgradeBehavior = "replace" }));

        host.Store.Reading = _ => Task.CompletedTask;
        var answered = await SaveAsync(host, new { upgradeBehavior = "replace" }).WaitAsync(WhisparrSyncHost.Budget, Ct);

        Assert.Equal(UpgradeBehavior.Replace, answered.UpgradeBehavior);
    }

    // The store here ignores cancellation, so only the wait for the gate can answer a cancelled
    // token.
    [Fact]
    public async Task ACancelledWaitIsCancelledAndTakesNothingWithIt()
    {
        await using var host = await WhisparrSyncHost.StartAsync();
        var parked = new Parked();
        host.Store.Reading = _ => parked.ArriveAsync();

        var held = SaveAsync(host, new { webAddress = "https://whisparr.example.net" });
        await parked.Begun;

        using var scope = host.CreateScope();
        using var cancelling = new CancellationTokenSource();
        var abandoned = scope.ServiceProvider.GetRequiredService<OptionsWriter>().MutateAsync(
            stored => stored with { UpgradeBehavior = UpgradeBehavior.Replace },
            cancelling.Token);
        await cancelling.CancelAsync();
        await Assert.ThrowsAnyAsync<OperationCanceledException>(() => abandoned.WaitAsync(WhisparrSyncHost.Budget, Ct));

        parked.Release();
        await held.WaitAsync(WhisparrSyncHost.Budget, Ct);
        await SaveAsync(host, new { newVideoBehavior = "link" }).WaitAsync(WhisparrSyncHost.Budget, Ct);

        var stored = await host.StoredOptionsAsync();
        Assert.NotNull(stored.LinkAfterScan);
        Assert.Equal("https://whisparr.example.net", stored.WhisparrWebAddress);
        Assert.Equal(UpgradeBehavior.Add, stored.UpgradeBehavior);
    }

    // A setup reading records what it found about the callback. The defaults hold no such record,
    // so an unchanged value does not explain the missing save.
    [Fact]
    public async Task ABlobTheModelCannotBindIsNotSavedOverByAReading()
    {
        await using var host = await WhisparrSyncHost.StartAsync();
        await host.StoreBlobAsync(UnbindableBlob);
        var writes = host.Store.SetCallCount;

        await host.GetAsync<SetupCheckView>("setup");

        Assert.Equal(UnbindableBlob, await host.StoredBlobAsync());
        Assert.Equal(writes, host.Store.SetCallCount);
        Assert.Single(host.Log.Lines, RefusedTheChange);
    }

    // Without this, a writer that refused every write would pass the case above.
    [Fact]
    public async Task WithNothingStoredTheSameReadingIsSaved()
    {
        await using var host = await WhisparrSyncHost.StartAsync();
        await host.Store.DeleteAsync(OptionsStore.Key, Ct);

        await host.GetAsync<SetupCheckView>("setup");

        Assert.Equal(
            RegistrationStatus.NotRegistered,
            (await host.StoredOptionsAsync()).Connection?.CallbackRegistration);
        Assert.DoesNotContain(host.Log.Lines, RefusedTheChange);
    }

    private static bool RefusedTheChange((LogLevel Level, string Message) line)
        => line.Message.Contains("a change was NOT written over it", StringComparison.Ordinal);

    private static async Task<WhisparrSyncSettingsView> SaveAsync(WhisparrSyncHost host, object save)
        => (await host.PutAsync<WhisparrSyncSettingsSaveResult>("settings", save)).Settings;

    // How long a second writer is given to reach the store before it is taken to be waiting for the
    // gate.
    private static async Task HappenedOrLapsedAsync(Func<Task<bool>> happened)
    {
        for (var tries = 0; tries < 50 && !await happened(); tries++)
        {
            await Task.Delay(10, Ct);
        }
    }

    private sealed class Parked
    {
        private readonly TaskCompletionSource _begun = new(TaskCreationOptions.RunContinuationsAsynchronously);
        private readonly TaskCompletionSource _released = new(TaskCreationOptions.RunContinuationsAsynchronously);
        private int _arrived;

        public Task Begun => _begun.Task.WaitAsync(WhisparrSyncHost.Budget, Ct);

        public int Arrived => Volatile.Read(ref _arrived);

        public Task ArriveAsync()
        {
            Interlocked.Increment(ref _arrived);
            _begun.TrySetResult();
            return _released.Task;
        }

        public void Release() => _released.TrySetResult();
    }
}
