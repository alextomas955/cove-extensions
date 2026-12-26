namespace WhisparrSync.Diagnostics;

/// <summary>Runs the work of one kind of owner one piece at a time, over every request and the worker.</summary>
/// <remarks>
/// A singleton for each kind of owner. One for each scope would hold nothing back. The work takes its
/// owner from here, so it cannot run under the gate of another kind.
/// </remarks>
internal sealed class SerialGate<TOwner> : IDisposable
{
    private readonly SemaphoreSlim _gate = new(1, 1);

    /// <exception cref="OperationCanceledException"><paramref name="ct"/> was cancelled while waiting.</exception>
    public async Task<T> RunAsync<T>(
        TOwner owner, Func<TOwner, CancellationToken, Task<T>> work, CancellationToken ct)
    {
        // Outside the try, so a cancelled wait releases nothing it never took.
        await _gate.WaitAsync(ct).ConfigureAwait(false);
        try
        {
            return await work(owner, ct).ConfigureAwait(false);
        }
        finally
        {
            _gate.Release();
        }
    }

    public void Dispose() => _gate.Dispose();
}
