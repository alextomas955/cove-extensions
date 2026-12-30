using System.Net;

namespace WhisparrSync.Whisparr;

internal enum WhisparrOutcome
{
    /// <summary>
    /// Whisparr took the request, and its body was read where the caller needs one.
    /// </summary>
    Accepted,

    /// <summary>
    /// Whisparr turned the request down, or a read before a write gave nothing that can be sent
    /// back, so nothing was written.
    /// </summary>
    Refused,

    KeyRejected,

    /// <summary>Whisparr failed while it answered, so the same request can succeed later.</summary>
    Failed,

    /// <summary>The body is larger than this extension reads at once.</summary>
    TooLarge,

    /// <summary>Whisparr took the request, and its body is not what was asked for.</summary>
    Unreadable,

    /// <summary>No whole answer arrived.</summary>
    NoAnswer,

    /// <summary>
    /// Nothing was asked, because this extension does not work with a version of Whisparr this old.
    /// </summary>
    VersionTooOld,
}

/// <summary>
/// The outcome of one request, without what the body says. The status is null where no answer
/// arrived, and where the answer was known without a request.
/// </summary>
internal record WhisparrAnswer(WhisparrOutcome Outcome, int? StatusCode)
{
    // Whisparr's own words on an add or a move it did not take, as RefusalText gives them. Null where it
    // said nothing, and for every other request.
    internal string? Refusal { get; init; }

    // A body that is too large or not readable does not undo a write that the status says was made.
    internal bool Taken
        => Outcome is WhisparrOutcome.Accepted or WhisparrOutcome.Unreadable
            || (Outcome is WhisparrOutcome.TooLarge && StatusCode is >= 200 and < 300);

    internal bool NotFound => StatusCode is (int)HttpStatusCode.NotFound;

    // The same request can succeed later, which a refusal does not promise.
    internal bool NotAnswered => Outcome is WhisparrOutcome.NoAnswer or WhisparrOutcome.Failed;

    // A 403 is a rejected key too: a proxy that checks the login can answer with it.
    internal static WhisparrOutcome OutcomeOf(int statusCode)
        => statusCode switch
        {
            >= 200 and < 300 => WhisparrOutcome.Accepted,
            (int)HttpStatusCode.Unauthorized or (int)HttpStatusCode.Forbidden => WhisparrOutcome.KeyRejected,
            >= 500 => WhisparrOutcome.Failed,
            _ => WhisparrOutcome.Refused,
        };
}

/// <summary>
/// <c>Value</c> is present only where the outcome is <see cref="WhisparrOutcome.Accepted"/>. A body
/// that nothing has parsed yet is kept on a refusal too, because it can say why.
/// </summary>
internal sealed record WhisparrAnswer<T>(WhisparrOutcome Outcome, int? StatusCode, T? Value)
    : WhisparrAnswer(Outcome, StatusCode)
{
    // read answers null where the body does not hold what was asked for.
    internal WhisparrAnswer<TRead> Read<TRead>(Func<T, TRead?> read)
    {
        if (Outcome is not WhisparrOutcome.Accepted || Value is not { } body)
        {
            return new WhisparrAnswer<TRead>(Outcome, StatusCode, default);
        }

        var value = read(body);
        return new WhisparrAnswer<TRead>(
            value is null ? WhisparrOutcome.Unreadable : Outcome, StatusCode, value);
    }
}
