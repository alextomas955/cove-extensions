using System.Diagnostics;
using System.Globalization;
using WhisparrSync.Contracts;
using WhisparrSync.Refusals;

namespace WhisparrSync.Missing;

internal enum MissingBulkSearchOutcome
{
    // Whisparr took the one command, and reading it back by its id confirmed it.
    Searching,

    // Whisparr took the one command, and reading it back by its id did not confirm it.
    Unconfirmed,

    // Every selected scene has no Whisparr entry or is excluded, so the command had no scene to
    // name.
    NothingToSearch,

    // The run was refused before the command, and the run's refusal says why.
    NotStarted,

    // The scenes the instance holds, or the ones it excludes, could not be read, so no command was
    // sent.
    ScenesNotRead,

    // The command produced no answer.
    NotReached,

    // Whisparr answered and did not take the command.
    Declined,
}

// Searched holds the provider ids the command named, so each scene's unit reports its own outcome. It
// is bounded by the selection one request carries.
internal sealed record MissingBulkSearchRun(
    MissingBulkSearchOutcome Outcome,
    IReadOnlyCollection<string> Searched,
    int WithoutAnEntry = 0,
    int Excluded = 0,
    Refusal Refusal = default)
{
    internal static MissingBulkSearchRun NotStarted(Refusal refusal)
        => new(MissingBulkSearchOutcome.NotStarted, [], Refusal: refusal);
}

/// <summary>The one line a search over a selection of catalogue scenes reports.</summary>
internal static class MissingBulkSearch
{
    internal static string SummaryOf(MissingBulkSearchRun run)
    {
        ArgumentNullException.ThrowIfNull(run);

        return run.Outcome switch
        {
            MissingBulkSearchOutcome.Searching => SummaryCounts.SearchStarted(
                CountedNoun.Scene.Counted(run.Searched.Count), RunEnding.Reached) + Skipped(run),
            MissingBulkSearchOutcome.Unconfirmed => SummaryCounts.SearchNotConfirmed + Skipped(run),
            MissingBulkSearchOutcome.NothingToSearch when run.Excluded > 0
                => "Nothing was searched." + Skipped(run),
            MissingBulkSearchOutcome.NothingToSearch
                => SummaryCounts.Outcome(
                    "searched",
                    CountedNoun.Scene,
                    0,
                    RunEnding.Reached,
                    (run.WithoutAnEntry, SummaryCounts.NotInWhisparr)),
            MissingBulkSearchOutcome.ScenesNotRead => "Nothing was searched. " + RunRefusal.ScenesNotRead,
            MissingBulkSearchOutcome.NotStarted
                => "Nothing was searched. " + RunRefusal.SentenceFor(run.Refusal),
            MissingBulkSearchOutcome.NotReached
                => "Nothing was searched. " + RunRefusal.SentenceFor(MonitorRefusalKind.DidNotReachWhisparr),
            MissingBulkSearchOutcome.Declined
                => "Nothing was searched. Whisparr refused the search. " + RunRefusal.ReasonIsInItsLog,
            _ => throw new UnreachableException(),
        };
    }

    private static string Skipped(MissingBulkSearchRun run)
        => WithoutAnEntry(run.WithoutAnEntry) + Excluded(run.Excluded);

    private static string Excluded(int count)
        => count switch
        {
            0 => string.Empty,
            1 => " 1 skipped because it is excluded in Whisparr.",
            _ => string.Create(
                CultureInfo.InvariantCulture,
                $" {count:N0} skipped because they are excluded in Whisparr."),
        };

    private static string WithoutAnEntry(int count)
        => count switch
        {
            0 => string.Empty,
            1 => " 1 skipped because Whisparr does not have it.",
            _ => string.Create(
                CultureInfo.InvariantCulture,
                $" {count:N0} skipped because Whisparr does not have them."),
        };
}
