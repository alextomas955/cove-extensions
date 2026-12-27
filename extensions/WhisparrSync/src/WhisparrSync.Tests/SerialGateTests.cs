using WhisparrSync.Tests.TestSupport;

namespace WhisparrSync.Tests;

// Read off the order of the calls, because two calls that overlapped are also two calls.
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

        // The second is sent only once the first is inside, so the two really overlap.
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

        // Without the gate the second would have completed by now.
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

        // A gate that kept its slot after a throw would pass the case above and hold back every
        // later call.
        var after = gate.RunAsync(this, (_, _) => Task.FromResult(7), TestContext.Current.CancellationToken);
        Assert.Equal(7, await after.WaitAsync(WhisparrSyncHost.Budget, TestContext.Current.CancellationToken));
    }

    // The stopped call did not hold the gate, so nothing is given back.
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
