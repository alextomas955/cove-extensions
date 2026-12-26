using System.Globalization;
using WhisparrSync.Contracts;
using WhisparrSync.Monitoring;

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

    // The catalogue read or the command produced no answer.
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
    MonitorRefusalKind Refusal = MonitorRefusalKind.None)
{
    internal static MissingBulkSearchRun NotStarted(MonitorRefusalKind refusal)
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
            MissingBulkSearchOutcome.Searching => string.Create(
                CultureInfo.InvariantCulture,
                $"Whisparr is searching for {Scenes(run.Searched.Count)}.{Skipped(run)}"),
            MissingBulkSearchOutcome.Unconfirmed
                => "Whisparr accepted the search, but Cove could not confirm it." + Skipped(run),
            MissingBulkSearchOutcome.NothingToSearch when run.Excluded > 0
                => "Nothing was searched." + Skipped(run),
            MissingBulkSearchOutcome.NothingToSearch
                => "Nothing was searched. Whisparr does not have the selected scenes.",
            MissingBulkSearchOutcome.NotStarted
                => "Nothing was searched. " + RunRefusal.SentenceFor(run.Refusal),
            MissingBulkSearchOutcome.NotReached
                => "Nothing was searched. Cove could not reach Whisparr.",
            _ => "Nothing was searched. Whisparr refused the search.",
        };
    }

    private static string Scenes(int count)
        => count == 1 ? "1 scene" : string.Create(CultureInfo.InvariantCulture, $"{count} scenes");

    private static string Skipped(MissingBulkSearchRun run)
        => WithoutAnEntry(run.WithoutAnEntry) + Excluded(run.Excluded);

    private static string Excluded(int count)
        => count switch
        {
            0 => string.Empty,
            1 => " 1 skipped because it is excluded in Whisparr.",
            _ => string.Create(
                CultureInfo.InvariantCulture,
                $" {count} skipped because they are excluded in Whisparr."),
        };

    private static string WithoutAnEntry(int count)
        => count switch
        {
            0 => string.Empty,
            1 => " 1 skipped because Whisparr does not have it.",
            _ => string.Create(
                CultureInfo.InvariantCulture,
                $" {count} skipped because Whisparr does not have them."),
        };
}
