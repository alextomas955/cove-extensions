using WhisparrSync.Contracts;

namespace WhisparrSync.Refusals;

/// <summary>
/// Why a run over a selection could not add some of it, each reason once, for the line the run ends
/// on. The unit of each item carries only its outcome.
/// </summary>
internal sealed class NotAddedReasons
{
    private readonly List<Refusal> _reasons = [];

    // Only a refusal that names a profile or a path, or a setting to fill in, is a reason here.
    internal void Note(Refusal refusal)
    {
        if ((refusal is not { GoneQualityProfile: null, LibraryPath: null }
                || refusal.Kind is RefusalKind.StartDateHasNoTag)
            && !_reasons.Contains(refusal))
        {
            _reasons.Add(refusal);
        }
    }

    internal IReadOnlyList<Refusal> All => _reasons;

    internal string After(string line) => string.Join(' ', [line, .. _reasons.Select(RunRefusal.SentenceFor)]);
}
