namespace WhisparrSync.Tests.TestSupport;

// The background worker, run as Cove runs it.
internal sealed partial class WhisparrSyncHost
{
    /// <summary>
    /// Runs the worker until it sends a request <paramref name="until"/> answers true for, and stops it.
    /// </summary>
    /// <remarks>
    /// The wait for a wake is real unless the host was started with a clock that ends it. The bound is
    /// for a worker that never gets there.
    /// </remarks>
    public async Task RunWorkerUntilAsync(Func<SentRequest, bool> until)
    {
        var there = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        var before = Whisparr.Arriving;
        Whisparr.Arriving = async sent =>
        {
            await before(sent);
            if (until(sent))
            {
                there.TrySetResult();
            }
        };

        using var stopping = CancellationTokenSource.CreateLinkedTokenSource(Ct);
        var worker = Extension.RunAsync(Services, stopping.Token);
        try
        {
            await there.Task.WaitAsync(TimeSpan.FromMinutes(1), Ct);
        }
        finally
        {
            Whisparr.Arriving = before;
            await stopping.CancelAsync();
            await Assert.ThrowsAnyAsync<OperationCanceledException>(() => worker);
        }
    }
}
