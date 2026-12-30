namespace WhisparrSync;

internal static class TimeLimit
{
    /// <summary>
    /// What <paramref name="read"/> answers, or null once <paramref name="longest"/> is over.
    /// </summary>
    /// <remarks>A cancel through <paramref name="ct"/> still throws.</remarks>
    internal static async Task<T?> WithinAsync<T>(
        TimeSpan longest, TimeProvider clock, Func<CancellationToken, Task<T?>> read, CancellationToken ct)
        where T : class
    {
        using var limit = new CancellationTokenSource(longest, clock);
        using var wait = CancellationTokenSource.CreateLinkedTokenSource(ct, limit.Token);
        try
        {
            return await read(wait.Token).ConfigureAwait(false);
        }
        catch (OperationCanceledException) when (!ct.IsCancellationRequested)
        {
            return null;
        }
    }
}
