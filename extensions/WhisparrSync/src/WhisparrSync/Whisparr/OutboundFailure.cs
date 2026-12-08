namespace WhisparrSync.Whisparr;

/// <summary>The failures of an outbound request that are contained rather than propagated.</summary>
internal static class OutboundFailure
{
    /// <summary>
    /// True when no whole answer arrived: the connection failed, the body broke off part way
    /// through, or the attempt ran past its bound.
    /// </summary>
    /// <remarks>
    /// IOException is named as well as HttpRequestException because a body is read out of the
    /// response stream, and a connection dropped part way through an answer raises the former. A
    /// timed-out attempt raises a cancellation, so a cancellation counts only while the caller's own
    /// token is still live. A shutdown is not a verdict about the instance: it is left to propagate
    /// and classify as cancelled.
    /// </remarks>
    internal static bool Contained(Exception failure, CancellationToken ct)
        => failure is HttpRequestException or IOException
            || (failure is OperationCanceledException && !ct.IsCancellationRequested);
}
