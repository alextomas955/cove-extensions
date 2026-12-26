namespace WhisparrSync.Tests.TestSupport;

/// <summary>One answer of <see cref="WhisparrDouble"/> that a case lets go when it chooses.</summary>
internal sealed class HeldAnswer(Func<SentRequest, bool> to)
{
    private readonly TaskCompletionSource _asked = new(TaskCreationOptions.RunContinuationsAsynchronously);
    private readonly TaskCompletionSource _released = new(TaskCreationOptions.RunContinuationsAsynchronously);

    /// <summary>Ends once the request is worked on and its answer waits. Fails where none was sent.</summary>
    public Task Asked => _asked.Task.WaitAsync(TimeSpan.FromSeconds(10), TestContext.Current.CancellationToken);

    public void Release() => _released.TrySetResult();

    internal bool Takes(SentRequest sent) => !_asked.Task.IsCompleted && to(sent) && _asked.TrySetResult();

    internal Task ReleasedAsync(CancellationToken ct) => _released.Task.WaitAsync(ct);
}
