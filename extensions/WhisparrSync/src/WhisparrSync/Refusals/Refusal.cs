using WhisparrSync.Contracts;
using WhisparrSync.Whisparr;

namespace WhisparrSync.Refusals;

// Why something was not done. GoneQualityProfile names the quality profile that was chosen and that
// the instance no longer has. LibraryPath is the library path, as the instance sees it, that has no
// root folder of the instance in it. Each is null for every other kind.
internal readonly record struct Refusal(
    MonitorRefusalKind Kind, string? GoneQualityProfile = null, string? LibraryPath = null)
{
    public static implicit operator Refusal(MonitorRefusalKind kind) => new(kind);

    // Why a read gave nothing to act on. None where a whole answer arrived, also one that could not be
    // read: what is missing from it is for the reader of it to say.
    internal static MonitorRefusalKind OfRead(WhisparrAnswer answer)
        => answer.Outcome switch
        {
            WhisparrOutcome.Accepted or WhisparrOutcome.Unreadable => MonitorRefusalKind.None,
            WhisparrOutcome.TooLarge => MonitorRefusalKind.AnswerTooLargeToRead,
            WhisparrOutcome.NoAnswer => MonitorRefusalKind.DidNotReachWhisparr,
            WhisparrOutcome.Refused or WhisparrOutcome.KeyRejected or WhisparrOutcome.Failed
                => MonitorRefusalKind.InstanceRefused,
            _ => throw new ArgumentOutOfRangeException(nameof(answer), answer.Outcome, "Not an outcome of a request."),
        };

    // Why a write changed nothing, or None where the instance took it.
    internal static MonitorRefusalKind OfWrite(WhisparrAnswer answer)
        => answer.Taken ? MonitorRefusalKind.None : OfRead(answer);
}
