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

    /// <summary>The refusal this answer amounts to, or None where the instance accepted it.</summary>
    /// <remarks>
    /// A refusal the seam established outranks the status. An answer past the read bound arrives
    /// with whatever status the instance gave, so a success one, and an empty body: parsing it would
    /// report the entity as absent and lose the reason the send established.
    /// </remarks>
    internal MonitorRefusalKind Outcome()
        => Refusal is MonitorRefusalKind.None ? OutcomeOf(StatusCode) : Refusal;

    // A conflict is never read as "it already exists": the entity is read before the add, so a
    // conflict here is the instance declining, and the one measured cause is a value the add was
    // composed without.
    internal static MonitorRefusalKind OutcomeOf(int statusCode)
        => statusCode is >= 200 and < 300
            ? MonitorRefusalKind.None
            : MonitorRefusalKind.InstanceRefused;
}
