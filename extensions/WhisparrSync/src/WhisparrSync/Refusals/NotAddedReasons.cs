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

    internal void Note(string? goneQualityProfile, string? libraryPath)
    {
        Refusal reason = (goneQualityProfile, libraryPath) switch
        {
            ({ } profile, _) => new(MonitorRefusalKind.ChosenQualityProfileGone, profile),
            (_, { } path) => new(MonitorRefusalKind.NoRootFolderInThisLibraryPath, LibraryPath: path),
            _ => default,
        };

        if (reason.Kind is not MonitorRefusalKind.None && !_reasons.Contains(reason))
        {
            _reasons.Add(reason);
        }
    }

    internal string After(string line) => string.Join(' ', [line, .. _reasons.Select(RunRefusal.SentenceFor)]);
}
