using WhisparrSync.Contracts;
using WhisparrSync.Jobs;
using WhisparrSync.Providers;

namespace WhisparrSync.Linking;

/// <summary>What the job for new videos says it did.</summary>
internal static class NewVideoSummary
{
    internal static string Of(LinkRun run, MetadataSource source)
        => LinkSummary.WithOldScenes(OfNew(run, source), run, LinkSummary.NextScanOrSync);

    private static string OfNew(LinkRun run, MetadataSource source)
    {
        // Counted below. A video that waits for its ID is expected, so it is named only where there was
        // nothing else.
        var reasons = string.Join(' ', LinkSummary.ReasonsIn(
            run with { ScenesWithoutAnEntry = 0, ScenesLeftExcluded = 0, NoIdentifiedScene = false }));
        var counted = run.ScenesAdded
            + run.FilesAttached
            + run.ScenesLeftExcluded
            + run.ScenesWithoutAnEntry
            + run.ScenesRefused
            + run.ScenesNotConfirmed
            + run.FilesRefused;
        if (counted == 0 && (reasons.Length > 0 || run.NoIdentifiedScene))
        {
            return SummaryCounts.AfterASentence(
                reasons.Length > 0
                    ? reasons
                    : $"Nothing to sync yet. No new video has a {MetadataSourceName.Of(source)} ID.",
                run.Ending);
        }

        var figures = SummaryCounts.Figures(
            (run.FilesAttached, run.FilesAttached == 1 ? "file linked" : "files linked"),
            (run.ScenesLeftExcluded, "skipped (excluded in Whisparr)"),
            (run.ScenesWithoutAnEntry, $"skipped ({SummaryCounts.NotInWhisparr})"),
            (run.ScenesRefused, SummaryCounts.RefusedByWhisparr),
            (run.ScenesNotConfirmed, SummaryCounts.NotConfirmed),
            (run.FilesRefused, (run.FilesRefused == 1 ? "file " : "files ") + SummaryCounts.RefusedByWhisparr));
        if (run.ScenesAdded > 0)
        {
            figures = $"{CountedNoun.Scene.Counted(run.ScenesAdded)} added, {figures}";
        }

        var said = SummaryCounts.Closed(figures, run.Ending);
        return reasons.Length == 0 ? said : said + " " + reasons;
    }
}
