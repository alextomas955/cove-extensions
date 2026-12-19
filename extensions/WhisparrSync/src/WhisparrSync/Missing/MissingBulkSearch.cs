using System.Globalization;

namespace WhisparrSync.Missing;

internal enum MissingBulkSearchOutcome
{
    // Whisparr took the one command, and reading it back by its id confirmed it.
    Searching,

    // No selected scene has a Whisparr entry, so the command had no scene to name.
    NothingToSearch,

    // The catalogue read or the command produced no answer.
    NotReached,

    // Whisparr answered and did not take the command.
    Declined,
}

// Counts only: a member listing the identifiers would grow with the selection.
internal sealed record MissingBulkSearchRun(
    MissingBulkSearchOutcome Outcome, int Searched, int WithoutAnEntry);

/// <summary>The one line a search over a selection of catalogue scenes reports.</summary>
internal static class MissingBulkSearch
{
    internal static string SummaryOf(MissingBulkSearchRun run)
    {
        ArgumentNullException.ThrowIfNull(run);

        return run.Outcome switch
        {
            MissingBulkSearchOutcome.Searching => string.Create(
                CultureInfo.InvariantCulture,
                $"Whisparr is searching for {Scenes(run.Searched)}.{WithoutAnEntry(run.WithoutAnEntry)}"),
            MissingBulkSearchOutcome.NothingToSearch
                => "Nothing was searched: Whisparr has no entry for any selected scene.",
            MissingBulkSearchOutcome.NotReached
                => "Nothing was searched, because Whisparr could not be reached.",
            _ => "Nothing was searched: Whisparr declined the search.",
        };
    }

    private static string Scenes(int count)
        => count == 1 ? "1 scene" : string.Create(CultureInfo.InvariantCulture, $"{count} scenes");

    private static string WithoutAnEntry(int count)
        => count switch
        {
            0 => string.Empty,
            1 => " 1 has no Whisparr entry and was not searched.",
            _ => string.Create(
                CultureInfo.InvariantCulture,
                $" {count} have no Whisparr entry and were not searched."),
        };
}
