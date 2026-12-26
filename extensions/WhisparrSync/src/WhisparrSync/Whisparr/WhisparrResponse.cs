using System.Net;
using WhisparrSync.Contracts;

namespace WhisparrSync.Whisparr;

/// <summary>What one Whisparr request answered with.</summary>
/// <remarks>
/// The content type is the header as received, unparsed. Only the connection test reads it, so a
/// request put together by hand leaves it out. A rejected key answers with none, so an empty one is
/// a real observation there. The body is empty when there was none.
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

    // No answer arrived, or the instance failed while it answered. The same request can succeed
    // later, which a refusal the instance stated does not promise.
    internal static bool NotAnswered(WhisparrResponse? answer) => NotAnswered(answer?.StatusCode);

    // The same rule where only the status was kept, null where no answer arrived.
    internal static bool NotAnswered(int? statusCode) => statusCode is null or >= 500;

    // A 403 folds in: an instance behind an auth proxy is unobserved, and the key is the setting to
    // check when the status came from Whisparr.
    internal static bool KeyRejectedBy(int? statusCode)
        => statusCode is (int)HttpStatusCode.Unauthorized or (int)HttpStatusCode.Forbidden;
}
