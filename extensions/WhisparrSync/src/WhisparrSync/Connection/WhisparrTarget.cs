using WhisparrSync.Contracts;
using WhisparrSync.Identity;
using WhisparrSync.Options;
using WhisparrSync.Refusals;
using WhisparrSync.Whisparr;

namespace WhisparrSync.Connection;

// The Whisparr one request or one run acts on. SourceRead is the read of the metadata source that
// Whisparr identifies scenes by, taken once when the target is resolved. Source is null where it named
// none: a verb that needs an identity refuses rather than guessing a namespace.
// PageAddress is where the Open in Whisparr links are built.
// Unanswered counts the requests sent through this target that got no answer.
internal sealed record WhisparrTarget(
    WhisparrInstance Instance,
    WhisparrAnswer<MetadataSource?> SourceRead,
    Uri PageAddress)
{
    internal WhisparrBinding Binding => Instance.Binding;

    internal MetadataSource? Source => SourceRead.Value;

    // The quality profile the reader chose in this Whisparr, as it was stored when the target was
    // resolved. Null where none was chosen in it.
    internal ChosenQualityProfile? ChosenProfile { get; init; }

    internal UnansweredRequests Unanswered { get; } = new();

    // Why a verb refuses where Source is null.
    internal MonitorRefusalKind SourceRefusal
        => SourceRead.Taken ? MonitorRefusalKind.MetadataSourceNotRead : Refusal.OfRead(SourceRead);

    // What a studio or performer of the library is known as in the source this Whisparr reads.
    internal async Task<Resolved<string>> IdentityOfAsync(
        EntityIdentityPort identities, WhisparrEntityKind kind, int coveId, CancellationToken ct)
        => Source is { } source
            ? await identities.ResolveAsync(kind, coveId, source, ct).ConfigureAwait(false)
            : SourceRefusal;

    internal TAnswer Counted<TAnswer>(TAnswer answer)
        where TAnswer : WhisparrAnswer
    {
        if (answer.Outcome is WhisparrOutcome.NoAnswer)
        {
            Unanswered.NotAnswered();
        }
        else
        {
            Unanswered.Answered();
        }

        return answer;
    }

    // For a list of what the instance holds or excludes. One it refused to answer, or that cannot be
    // read, stops a run as an answer that did not arrive does.
    internal WhisparrAnswer<T> CountedWhereRead<T>(WhisparrAnswer<T> answer)
    {
        if (answer.Value is null)
        {
            Unanswered.NotAnswered();
        }
        else
        {
            Unanswered.Answered();
        }

        return answer;
    }
}

/// <summary>How many requests in a row one connection sent that Whisparr gave no answer to.</summary>
/// <remarks>
/// One request with no answer can be a dropped connection. Several in a row with no answer between
/// them is an instance that has stopped or is restarting, and a run that went on would send every
/// item it has left to it and count each as failed. A run checks this before each item it starts.
/// </remarks>
internal sealed class UnansweredRequests
{
    private const int StoppedAfter = 3;

    private int _inARow;

    internal void Answered() => Interlocked.Exchange(ref _inARow, 0);

    internal void NotAnswered() => Interlocked.Increment(ref _inARow);

    /// <exception cref="WhisparrStoppedAnsweringException">
    /// The last requests in a row had no answer.
    /// </exception>
    internal void ThrowIfStopped()
    {
        if (Volatile.Read(ref _inARow) >= StoppedAfter)
        {
            throw new WhisparrStoppedAnsweringException();
        }
    }
}

/// <summary>Whisparr gave no answer to several requests in a row, so a run sent it nothing more.</summary>
internal sealed class WhisparrStoppedAnsweringException() : Exception(Reason)
{
    internal const string Reason =
        "Whisparr stopped answering, so nothing more was sent to it. Start Whisparr, then run "
            + "this again.";
}
