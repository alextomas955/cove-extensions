namespace WhisparrSync;

/// <summary>
/// Runs the work of one kind of owner one piece at a time. Register it as a singleton: one for each
/// scope would hold nothing back.
/// </summary>
internal sealed class SerialGate<TOwner> : IDisposable
{
    private readonly SemaphoreSlim _gate = new(1, 1);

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
