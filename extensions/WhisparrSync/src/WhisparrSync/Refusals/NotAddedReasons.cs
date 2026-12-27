using WhisparrSync.Contracts;

namespace WhisparrSync.Refusals;

/// <summary>Why a run over a selection could not add some of it, each reason once.</summary>
/// <remarks>
/// The unit of each item carries only its own outcome and the line of the run only counts, so neither
/// says what a person can do about it.
/// </remarks>
internal sealed class NotAddedReasons
{
    private readonly List<Refusal> _reasons = [];

    // Only a refusal that names a profile or a path is a reason here.
    internal void Note(Refusal refusal)
    {
        if (refusal is not { GoneQualityProfile: null, LibraryPath: null } && !_reasons.Contains(refusal))
        {
            _reasons.Add(refusal);
        }
    }

    internal string After(string line) => string.Join(' ', [line, .. _reasons.Select(RunRefusal.SentenceFor)]);
}
