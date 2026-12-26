namespace WhisparrSync.Diagnostics;

/// <summary>Which failures a step may contain so that the work around it goes on.</summary>
internal static class Containment
{
    /// <summary>False where the failure is the caller being stopped.</summary>
    /// <remarks>
    /// A shutdown has to end as cancelled, never as a failure. A request that runs out of time raises
    /// the same type, so the caller's own token tells the two apart.
    /// </remarks>
    internal static bool IsNotShutdown(Exception failure, CancellationToken ct)
        => failure is not OperationCanceledException || !ct.IsCancellationRequested;
}
