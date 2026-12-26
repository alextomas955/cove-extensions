using Microsoft.Extensions.DependencyInjection;
using WhisparrSync.Options;

namespace WhisparrSync.Tests.TestSupport;

/// <summary>The extension's worker, running as Cove runs it and woken when a case says so.</summary>
/// <remarks>
/// The timer it waits on is fired by hand, and the time is the host's own <see cref="MovableClock"/>.
/// What it does in between is the shipped body over the host's container.
/// </remarks>
internal sealed class RunningWorker : IAsyncDisposable
{
    public static readonly TimeSpan Period = TimeSpan.FromSeconds(WhisparrSyncOptions.BackstopIntervalFloorSeconds);

    public static readonly TimeSpan PassInterval =
        TimeSpan.FromSeconds(WhisparrSyncOptions.DefaultBackstopIntervalSeconds);

    // Bounds a broken run. A working one is never waited for, and a busy machine takes far longer over
    // one than a free one.
    private static readonly TimeSpan Budget = TimeSpan.FromMinutes(3);

    private readonly CancellationTokenSource _stopping = new();
    private readonly SemaphoreSlim _taken = new(0);
    private readonly MovableClock _clock;
    private readonly HandTimer _timer;
    private bool _readTheInterval;

    private RunningWorker(WhisparrSyncHost host)
    {
        _clock = host.Clock;
        _timer = new HandTimer(this);
        Body = host.Extension.RunAsync(new Watched(host.Services, this), _stopping.Token);
    }

    /// <summary>What Cove holds while the worker runs.</summary>
    public Task Body { get; }

    /// <summary>Starts it for a host whose clock is a <see cref="MovableClock"/>.</summary>
    public static RunningWorker Start(WhisparrSyncHost host) => new(host);

    /// <summary>Starts it and runs the pass that its first wake always runs.</summary>
    /// <remarks>That pass marks where the history ends and scans whatever batch is waiting.</remarks>
    public static async Task<RunningWorker> StartWithAPassAsync(WhisparrSyncHost host)
    {
        var worker = Start(host);
        await worker.PassAsync();
        return worker;
    }

    /// <summary>Runs one pass of a worker that is started for it and then stopped.</summary>
    public static async Task RunOnePassAsync(WhisparrSyncHost host)
    {
        await using var worker = await StartWithAPassAsync(host);
    }

    /// <summary>Wakes the worker and answers once that wake is over.</summary>
    /// <remarks>
    /// The body takes no wake before the last one is over, so a second one says so. No time passes
    /// between the two, so the second runs no pass.
    /// </remarks>
    public async Task WakeAsync(TimeSpan? after = null)
    {
        Fire(after ?? Period);
        await TakenAsync();
        Fire(TimeSpan.Zero);
        await TakenAsync();
    }

    /// <summary>Wakes it once the default interval has gone by, so the wake runs a pass.</summary>
    public Task PassAsync() => WakeAsync(PassInterval);

    /// <summary>Fires the timer and waits for nothing.</summary>
    public void Fire(TimeSpan after)
    {
        _clock.Advance(after);
        _timer.Fire();
    }

    /// <summary>Answers once the body has taken one more wake.</summary>
    public async Task TakenAsync()
    {
        var taken = _taken.WaitAsync(Budget, TestContext.Current.CancellationToken);
        if (await Task.WhenAny(taken, Body) == Body)
        {
            await Body;
        }

        Assert.True(await taken, "the worker took no wake");
    }

    /// <summary>Stops it as Cove does, by its token.</summary>
    public async Task StopAsync()
    {
        await _stopping.CancelAsync();
        await Assert.ThrowsAnyAsync<OperationCanceledException>(() => Body.WaitAsync(Budget, CancellationToken.None));
    }

    public async ValueTask DisposeAsync()
    {
        await _stopping.CancelAsync();
        await Body.ContinueWith(_ => { }, TaskScheduler.Default);
        _stopping.Dispose();
        _taken.Dispose();
    }

    // The body reads the time once on each wake just after it has read the interval.
    private void TimeRead()
    {
        if (_readTheInterval)
        {
            _readTheInterval = false;
            _taken.Release();
        }
    }

    // Answers the worker's own clock, and sees which service the body itself takes from a scope.
    private sealed class Watched(IServiceProvider inner, RunningWorker worker) : IServiceProvider
    {
        public object? GetService(Type serviceType)
        {
            if (serviceType == typeof(TimeProvider))
            {
                return new WorkerClock(worker);
            }

            if (serviceType == typeof(OptionsStore))
            {
                worker._readTheInterval = true;
            }

            return inner.GetService(serviceType) is IServiceScopeFactory scopes
                ? new WatchedScopes(scopes, worker)
                : inner.GetService(serviceType);
        }
    }

    private sealed class WatchedScopes(IServiceScopeFactory inner, RunningWorker worker) : IServiceScopeFactory
    {
        public IServiceScope CreateScope() => new WatchedScope(inner.CreateAsyncScope(), worker);
    }

    private sealed class WatchedScope(AsyncServiceScope inner, RunningWorker worker)
        : IServiceScope, IAsyncDisposable
    {
        public IServiceProvider ServiceProvider { get; } = new Watched(inner.ServiceProvider, worker);

        public void Dispose() => inner.Dispose();

        public ValueTask DisposeAsync() => inner.DisposeAsync();
    }

    private sealed class WorkerClock(RunningWorker worker) : TimeProvider
    {
        public override DateTimeOffset GetUtcNow()
        {
            worker.TimeRead();
            return worker._clock.GetUtcNow();
        }

        public override ITimer CreateTimer(TimerCallback callback, object? state, TimeSpan dueTime, TimeSpan period)
        {
            worker._timer.Fires = () => callback(state);
            return worker._timer;
        }
    }

    private sealed class HandTimer(RunningWorker worker) : ITimer
    {
        public Action Fires { get; set; } = () => { };

        public void Fire()
        {
            Assert.False(worker.Body.IsCompleted, "the worker has ended");
            Fires();
        }

        public bool Change(TimeSpan dueTime, TimeSpan period) => true;

        public void Dispose() => Fires = () => { };

        public ValueTask DisposeAsync()
        {
            Dispose();
            return ValueTask.CompletedTask;
        }
    }
}
