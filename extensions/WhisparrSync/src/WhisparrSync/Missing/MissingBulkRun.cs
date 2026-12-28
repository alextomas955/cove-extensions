using WhisparrSync.Adding;
using WhisparrSync.Contracts;
using WhisparrSync.Jobs;

namespace WhisparrSync.Missing;

internal enum MissingBulkRunOutcome
{
    // Nothing kept the run from its scenes. Its ending says whether it reached the last one.
    ScenesOffered,

    NothingToMark,

    EverySceneFailed,

    NotStarted,

    // The list of scenes the run works from could not be read whole, so it offered nothing.
    ScenesNotRead,
}

// Refusal is why the run did not start, or why it added none of the NotAdded scenes. It is None
// beside a NotAdded count where the sum of several runs has more than one reason.
internal sealed record MissingBulkRun(MissingBulkRunOutcome Outcome, Refusal Refusal = default)
{
    // A scene counted as registered is one the run marked.
    internal RegistrationTally Scenes { get; init; } = new();

    // How many of the registered scenes were not looked for in the library, and the source that did
    // not send their fingerprints.
    internal (int Count, string? NotAnsweredBy) Unchecked { get; init; }

    internal RunEnding Ending { get; init; }

    internal bool FoundNoneToMark
        => Outcome is MissingBulkRunOutcome.NothingToMark
            || (Outcome is MissingBulkRunOutcome.ScenesOffered
                && Ending is RunEnding.Reached
                && Scenes[SceneRegistration.AlreadyHeld] == Scenes.Offered);

    internal bool NothingWorked
        => Outcome is MissingBulkRunOutcome.EverySceneFailed
            or MissingBulkRunOutcome.NotStarted
            or MissingBulkRunOutcome.ScenesNotRead;

    internal static MissingBulkRun NotStarted(Refusal refusal)
        => new(MissingBulkRunOutcome.NotStarted, refusal);
}
