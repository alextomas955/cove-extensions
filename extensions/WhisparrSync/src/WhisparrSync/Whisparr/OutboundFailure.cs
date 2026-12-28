namespace WhisparrSync.Whisparr;

internal static class OutboundFailure
{
    /// <summary>
    /// True when no whole answer arrived: the connection failed, the body broke off part way
    /// through, or the attempt ran past its bound.
    /// </summary>
    /// <remarks>
    /// A connection dropped part way through a streamed list raises IOException. A timed-out
    /// attempt raises a cancellation, so one counts only while the caller's own token is still
    /// live. A shutdown is left to propagate and is classified as cancelled.
    /// </remarks>
    internal static bool Contained(Exception failure, CancellationToken ct)
        => failure is HttpRequestException or IOException
            || (failure is OperationCanceledException && !ct.IsCancellationRequested);
}
