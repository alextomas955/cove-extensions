using WhisparrSync.Diagnostics;
using WhisparrSync.Tests.TestSupport;

namespace WhisparrSync.Tests.Diagnostics;

// Asserted on the interleaving rather than on a call count, because two calls that overlapped are also
// two calls. What an overlap costs is tested where each kind of work runs.
public sealed class SerialGateTests
{
    [Fact]
    public async Task ASecondCallDoesNotEnterWhileTheFirstIsInside()
    {
        using var gate = new SerialGate<SerialGateTests>();
        using var firstIsInside = new SemaphoreSlim(0, 1);
        using var releaseFirst = new SemaphoreSlim(0, 1);
        var inside = 0;
        var everOverlapped = false;

        var first = gate.RunAsync(
            this,
            async (_, _) =>
            {
                if (Interlocked.Increment(ref inside) > 1)
                {
                    everOverlapped = true;
                }

                firstIsInside.Release();
                await releaseFirst.WaitAsync(WhisparrSyncHost.Budget, TestContext.Current.CancellationToken);
                Interlocked.Decrement(ref inside);
                return 1;
            },
            TestContext.Current.CancellationToken);

        // The second is issued only once the first is provably inside, so this is a real overlap
        // attempt rather than two calls that happened to be ordered.
        Assert.True(
            await firstIsInside.WaitAsync(WhisparrSyncHost.Budget, TestContext.Current.CancellationToken),
            "the first call never reached its critical section");

        var second = gate.RunAsync(
            this,
            (_, _) =>
            {
                if (Interlocked.Increment(ref inside) > 1)
                {
                    everOverlapped = true;
                }

                Interlocked.Decrement(ref inside);
                return Task.FromResult(2);
            },
            TestContext.Current.CancellationToken);

        // The discriminating assertion: while the first still holds the gate, the second must not
        // have run. Without the gate it would already have completed by now.
        Assert.False(second.IsCompleted, "the second call entered while the first was still inside");

        releaseFirst.Release();
        Assert.Equal(1, await first);
        Assert.Equal(2, await second.WaitAsync(WhisparrSyncHost.Budget, TestContext.Current.CancellationToken));
        Assert.False(everOverlapped, "two calls were inside the gate at once");
    }

    [Fact]
    public async Task TheGateIsReleasedWhenTheCallItRanThrew()
    {
        using var gate = new SerialGate<SerialGateTests>();

        await Assert.ThrowsAsync<InvalidOperationException>(
            () => gate.RunAsync<int>(
                this,
                (_, _) => throw new InvalidOperationException("the work failed"),
                TestContext.Current.CancellationToken));

        // The control on the test above: a gate that leaked its slot on a throw would satisfy every
        // mutual-exclusion assertion there and hold back the next call for the process's life.
        var after = gate.RunAsync(this, (_, _) => Task.FromResult(7), TestContext.Current.CancellationToken);
        Assert.Equal(7, await after.WaitAsync(WhisparrSyncHost.Budget, TestContext.Current.CancellationToken));
    }

    // A reader who closes the page while the call waits did not hold the gate, so nothing is given back.
    [Fact]
    public async Task ACallThatIsStoppedWhileItWaitsLetsNoOtherIn()
    {
        using var gate = new SerialGate<SerialGateTests>();
        using var stopped = new CancellationTokenSource();
        var releaseFirst = new TaskCompletionSource<int>(TaskCreationOptions.RunContinuationsAsynchronously);
        var first = gate.RunAsync(this, (_, _) => releaseFirst.Task, TestContext.Current.CancellationToken);

        var waiting = gate.RunAsync(this, (_, _) => Task.FromResult(2), stopped.Token);
        await stopped.CancelAsync();
        await Assert.ThrowsAnyAsync<OperationCanceledException>(() => waiting);

        var third = gate.RunAsync(this, (_, _) => Task.FromResult(3), TestContext.Current.CancellationToken);
        Assert.False(third.IsCompleted);

        releaseFirst.SetResult(1);
        Assert.Equal(1, await first);
        Assert.Equal(3, await third.WaitAsync(WhisparrSyncHost.Budget, TestContext.Current.CancellationToken));
    }
}
