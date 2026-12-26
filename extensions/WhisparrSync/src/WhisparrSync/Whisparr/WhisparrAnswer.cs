using System.Net;

namespace WhisparrSync.Whisparr;

/// <summary>What came of one request to a Whisparr instance.</summary>
internal enum WhisparrOutcome
{
    /// <summary>The instance took the request, and its body was read where the caller needs one.</summary>
    Accepted,

    /// <summary>
    /// The instance turned the request down, or a read before a write gave nothing that can be sent
    /// back, so nothing was written.
    /// </summary>
    Refused,

    /// <summary>The instance does not accept the key.</summary>
    KeyRejected,

    /// <summary>The instance failed while it answered, so the same request can succeed later.</summary>
    Failed,

    /// <summary>The body is larger than this product reads at once.</summary>
    TooLarge,

    /// <summary>The instance took the request, and its body is not what was asked for.</summary>
    Unreadable,

    /// <summary>No whole answer arrived.</summary>
    NoAnswer,
}

/// <summary>The outcome of one request to a Whisparr instance, without what the body says.</summary>
/// <remarks>
/// The status is null where no answer arrived, and where the answer was known without a request.
/// </remarks>
internal record WhisparrAnswer(WhisparrOutcome Outcome, int? StatusCode)
{
    // The instance did what it was asked. A body that is too large or not readable does not undo a
    // write that the status says was made.
    internal bool Taken
        => Outcome is WhisparrOutcome.Accepted or WhisparrOutcome.Unreadable
            || (Outcome is WhisparrOutcome.TooLarge && StatusCode is >= 200 and < 300);

    // The instance holds nothing under the identifier asked about.
    internal bool NotFound => StatusCode is (int)HttpStatusCode.NotFound;

    // The same request can succeed later, which a refusal the instance stated does not promise.
    internal bool NotAnswered => Outcome is WhisparrOutcome.NoAnswer or WhisparrOutcome.Failed;

    // A 403 is a rejected key too: a proxy that checks the login can answer with it, and the key is
    // the setting to check.
    internal static WhisparrOutcome OutcomeOf(int statusCode)
        => statusCode switch
        {
            >= 200 and < 300 => WhisparrOutcome.Accepted,
            (int)HttpStatusCode.Unauthorized or (int)HttpStatusCode.Forbidden => WhisparrOutcome.KeyRejected,
            >= 500 => WhisparrOutcome.Failed,
            _ => WhisparrOutcome.Refused,
        };
}

/// <summary>The outcome of one request to a Whisparr instance, and what its body says.</summary>
/// <remarks>
/// The value is present only where the outcome is <see cref="WhisparrOutcome.Accepted"/>. The text of
/// a body that nothing has read yet is the exception: it is kept on a refusal too, because a refusal
/// can say why in it.
/// </remarks>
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
