using Cove.Core.Interfaces;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;
using WhisparrSync.Contracts;
using WhisparrSync.Tests.TestSupport;

namespace WhisparrSync.Tests;

// The worker from its start to its stop. Cove runs it once and does not start it again after a failure,
// so one that ended would take the reading of Whisparr's history with it.
public sealed class BackgroundLifecycleTests
{
    private static readonly DateTimeOffset Now = new(2026, 12, 12, 9, 30, 0, TimeSpan.Zero);

    private static readonly int WakeSeconds = (int)RunningWorker.Period.TotalSeconds;

    // Cove logs anything but a cancellation as a fault.
    [Fact]
    public async Task TheWorkerRunsUntilItIsStoppedAndEndsAsCancelled()
    {
        await using var host = await StartAsync(WakeSeconds);
        Assert.Equal((null, null), await LifecycleAsync(host));

        await using var worker = RunningWorker.Start(host);
        await worker.WakeAsync();
        await worker.WakeAsync();
        Assert.False(worker.Body.IsCompleted);
        Assert.Equal((Now, null), await LifecycleAsync(host));

        await worker.StopAsync();
        Assert.True(worker.Body.IsCanceled);
        Assert.Equal((Now, host.Clock.GetUtcNow()), await LifecycleAsync(host));
        Assert.DoesNotContain(host.Log.Lines, line => line.Message.Contains("dropped", StringComparison.Ordinal));
    }

    [Fact]
    public async Task WakesThatComeDuringAPassStartOneMoreAfterIt()
    {
        await using var host = await StartAsync(WakeSeconds);
        await using var worker = RunningWorker.Start(host);
        var history = host.Whisparr.HoldBack(HttpMethod.Get, "history");

        worker.Fire(RunningWorker.Period);
        await worker.TakenAsync();
        await history.Asked;
        for (var wake = 0; wake < 3; wake++)
        {
            worker.Fire(RunningWorker.Period);
        }

        Assert.Equal(1, Passes(host));

        history.Release();
        await worker.TakenAsync();
        await worker.WakeAsync(TimeSpan.Zero);
        Assert.Equal(2, Passes(host));
    }

    [Fact]
    public async Task APassRunsOnTheFirstWakeAndThenOnceInEachInterval()
    {
        await using var host = await StartAsync(3 * WakeSeconds);
        await using var worker = RunningWorker.Start(host);
        var passes = new List<int>();

        for (var wake = 0; wake < 5; wake++)
        {
            await worker.WakeAsync();
            passes.Add(Passes(host));
        }

        Assert.Equal([1, 1, 1, 2, 2], passes);
    }

    // Raised where the pass takes it neither for an instance that is down nor for a stop.
    [Fact]
    public async Task APassThatBreaksIsLoggedAndTheNextOneRuns()
    {
        await using var host = await StartAsync(WakeSeconds);
        await using var worker = RunningWorker.Start(host);
        host.Whisparr.Answering = sent =>
            sent.Is(HttpMethod.Get, "history") ? throw new InvalidOperationException("Something else.") : null;
        await worker.WakeAsync();
        Assert.Equal(1, Logged(host, "a backstop pass ended in an unexpected failure"));

        host.Whisparr.Answering = null;
        await worker.WakeAsync();

        Assert.NotNull((await host.StoredOptionsAsync()).Connection!.BackstopWatermarkUtc);
        Assert.Equal(1, Logged(host, "a backstop pass ended in an unexpected failure"));
    }

    // The files stay for the wake after it.
    [Fact]
    public async Task AScanThatCannotBeStartedIsLoggedAndStartedAtTheNextWake()
    {
        var broken = false;
        WhisparrSyncHost? started = null;
        await using var host = await WhisparrSyncHost.StartAsync(
            clock: new MovableClock(Now),
            alsoReplacing: services => services.AddScoped<IScanService>(_ => broken
                ? throw new InvalidOperationException("Cove has no scan service to give.")
                : started!.Scans));
        started = host;
        await host.FinishSetupAsync();
        await using var worker = RunningWorker.Start(host);
        await worker.PassAsync();
        await DeliverAsync(host);

        broken = true;
        await worker.WakeAsync();
        Assert.Empty(host.Scans.Started);
        Assert.NotEqual(0, Logged(host, "what an import left to do could not be started"));

        broken = false;
        await worker.WakeAsync();
        Assert.Single(host.Scans.Started);
    }

    // A read that takes too long raises a cancellation that nobody asked for. The settings name a shorter
    // interval than the default, which holds while they cannot be read.
    [Theory]
    [InlineData(typeof(InvalidOperationException))]
    [InlineData(typeof(TaskCanceledException))]
    public async Task SettingsThatCannotBeReadLeaveTheWorkerRunningAtTheDefaultInterval(Type raised)
    {
        await using var host = await StartAsync(WakeSeconds);
        await using var worker = RunningWorker.Start(host);
        host.Store.Reading = () => throw (Exception)Activator.CreateInstance(raised)!;

        await worker.WakeAsync();
        await worker.WakeAsync();
        Assert.Equal(1, Logged(host, "a backstop pass ended in an unexpected failure"));

        await worker.PassAsync();
        Assert.Equal(2, Logged(host, "a backstop pass ended in an unexpected failure"));

        host.Store.Reading = () => Task.CompletedTask;
        await worker.WakeAsync();
        Assert.Equal(1, Passes(host));
    }

    [Fact]
    public async Task AStopInsideAStepEndsTheWorkerAsCancelledAndIsNotLoggedAsAFailure()
    {
        await using var host = await StartAsync(WakeSeconds);
        await using var worker = RunningWorker.Start(host);
        var stopping = new TaskCompletionSource<Task>(TaskCreationOptions.RunContinuationsAsynchronously);
        host.Store.Reading = () =>
        {
            stopping.TrySetResult(worker.StopAsync());
            throw new OperationCanceledException();
        };

        worker.Fire(RunningWorker.Period);
        await await stopping.Task.WaitAsync(TimeSpan.FromSeconds(30), TestContext.Current.CancellationToken);

        Assert.True(worker.Body.IsCanceled);
        Assert.Empty(host.Whisparr.Requests);
        Assert.DoesNotContain(host.Log.Lines, line => line.Level >= LogLevel.Warning);
    }

    // A scan started now would reach a Cove that is stopping. The files are on disk, and Cove's own
    // library scan finds them.
    [Fact]
    public async Task FilesThatWaitForTheirScanAreDroppedWhenTheWorkerStops()
    {
        await using var host = await WhisparrSyncHost.StartAsync(clock: new MovableClock(Now));
        await host.FinishSetupAsync();
        await using (var worker = RunningWorker.Start(host))
        {
            await worker.PassAsync();
            await DeliverAsync(host);
            await worker.StopAsync();
        }

        Assert.Equal(1, Logged(host, "a follow-up scan over 1 imported files was dropped at shutdown"));

        await using var next = RunningWorker.Start(host);
        await next.WakeAsync();
        Assert.Empty(host.Scans.Started);
    }

    // Cove tells its extensions nothing about the others, so the worker compares each wake with the one
    // before it. Whisparr is asked on the wake that finds a change and with each pass.
    [Fact]
    public async Task ARenamerTurnedOnTurnsWhisparrsRenamingOffAtTheNextWake()
    {
        await using var host = await StartAsync(intervalSeconds: 100 * WakeSeconds);
        await using var worker = RunningWorker.Start(host);
        SetRenaming(host, true);
        await worker.WakeAsync();
        await worker.WakeAsync();
        Assert.True(Renames(host));

        host.Renamer.Install();
        await worker.WakeAsync();
        Assert.False(Renames(host));

        host.Whisparr.Forget();
        SetRenaming(host, true);
        await worker.WakeAsync();
        Assert.True(Renames(host));
        Assert.Empty(host.Whisparr.Requests);

        await host.Renamer.DisableAsync();
        await worker.WakeAsync();
        await host.Renamer.EnableAsync();
        await worker.WakeAsync();
        Assert.False(Renames(host));
    }

    [Fact]
    public async Task EachPassTurnsOffRenamingThatWasTurnedOnAgainBesideRenamer()
    {
        await using var host = await StartAsync(WakeSeconds);
        host.Renamer.Install();
        await using var worker = RunningWorker.Start(host);

        for (var pass = 0; pass < 2; pass++)
        {
            SetRenaming(host, true);
            await worker.WakeAsync();
            Assert.False(Renames(host));
        }
    }

    private static async Task<WhisparrSyncHost> StartAsync(int intervalSeconds)
    {
        var host = await WhisparrSyncHost.StartAsync(clock: new MovableClock(Now));
        await host.StoreOptionsAsync((await host.StoredOptionsAsync()) with { BackstopIntervalSeconds = intervalSeconds });
        return host;
    }

    private static Task DeliverAsync(WhisparrSyncHost host)
        => host.DeliverTakenAsync(host.Whisparr.Downloads(
            ExampleLibrary.OtherScene, WhisparrDouble.RootFolder + "/arrived/scene.mp4", Now));

    private static async Task<(DateTimeOffset? Started, DateTimeOffset? Stopped)> LifecycleAsync(WhisparrSyncHost host)
    {
        var view = await host.GetAsync<HostConfigurationView>("host-configuration");
        return (view.WorkerStartedAtUtc, view.WorkerCancelledAtUtc);
    }

    // Each pass over an empty history asks for one page of it.
    private static int Passes(WhisparrSyncHost host)
        => host.Whisparr.Requests.Count(sent => sent.Is(HttpMethod.Get, "history"));

    private static int Logged(WhisparrSyncHost host, string said)
        => host.Log.Lines.Count(line => line.Message.Contains(said, StringComparison.Ordinal));

    private static void SetRenaming(WhisparrSyncHost host, bool on)
        => (host.Whisparr.Naming["renameMovies"], host.Whisparr.Naming["renameScenes"]) = (on, on);

    private static bool Renames(WhisparrSyncHost host)
        => host.Whisparr.Naming["renameMovies"]!.GetValue<bool>() || host.Whisparr.Naming["renameScenes"]!.GetValue<bool>();
}
