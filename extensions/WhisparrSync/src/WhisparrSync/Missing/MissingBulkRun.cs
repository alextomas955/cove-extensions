using WhisparrSync.Adding;
using WhisparrSync.Contracts;
using WhisparrSync.Jobs;

namespace WhisparrSync.Missing;

internal enum MissingBulkRunOutcome
{
    // Nothing kept the run from its scenes. Its ending says whether it reached the last one.
    ScenesOffered,

    NothingToMark,

    // Every scene the run offered failed, so nothing was marked and the run is not a completion.
    EverySceneFailed,

    // The run was refused before its first scene, so it offered none.
    NotStarted,

    // The list of scenes the run works from could not be read whole, so it offered nothing.
    ScenesNotRead,
}

// Counts only: a member listing the identifiers would grow with the selection. Refusal is why the run
// did not start, or why it added none of the NotAdded scenes. It is None beside a NotAdded count
// where the sum of several runs has more than one reason.
internal sealed record MissingBulkRun(MissingBulkRunOutcome Outcome, Refusal Refusal = default)
{
    // A scene counted as registered is one the run marked.
    internal RegistrationTally Scenes { get; init; } = new();

    internal RunEnding Ending { get; init; }

    // No scene was marked, because each one failed or because the run was kept from starting.
    internal bool NothingWorked
        => Outcome is MissingBulkRunOutcome.EverySceneFailed
            or MissingBulkRunOutcome.NotStarted
            or MissingBulkRunOutcome.ScenesNotRead;

    internal static MissingBulkRun NotStarted(Refusal refusal)
        => new(MissingBulkRunOutcome.NotStarted, refusal);
}
