using WhisparrSync.Contracts;

namespace WhisparrSync.Whisparr;

/// <summary>How many attempts a read is allowed.</summary>
/// <remarks>
/// Only a read is re-issued, because re-issuing one creates nothing. Every other request is sent
/// once: a second attempt after an answer that did not arrive would act twice, and a second search
/// is a second download.
/// </remarks>
public static class WhisparrRetryPolicy
{
    public const int ReadAttempts = 2;
}

/// <summary>What one Whisparr request answered with.</summary>
/// <remarks>
/// The content type is the header as received, unparsed. A rejected key answers with none, so an
/// empty one is a real observation. The body is empty when there was none.
/// </remarks>
public sealed record WhisparrResponse(int StatusCode, string? ContentType, string Body)
{
    /// <summary>Why no entity was named, where a seam established that without an instance.</summary>
    /// <remarks>
    /// Set where a seam established the outcome itself rather than from the status, such as an
    /// answer too large to hold. The reason is stated here instead of inventing a status.
    /// <para>
    /// <see cref="MonitorRefusalKind.None"/> on every answer that came from an instance, which is
    /// classified from its status.
    /// </para>
    /// </remarks>
    public MonitorRefusalKind Refusal { get; init; } = MonitorRefusalKind.None;
}
