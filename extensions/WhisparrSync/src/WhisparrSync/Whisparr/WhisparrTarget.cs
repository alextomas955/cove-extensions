using WhisparrSync.Contracts;
using WhisparrSync.Identity;
using WhisparrSync.Options;
using WhisparrSync.Refusals;

namespace WhisparrSync.Whisparr;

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
