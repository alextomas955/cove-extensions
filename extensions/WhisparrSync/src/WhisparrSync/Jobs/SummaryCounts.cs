using System.Diagnostics;
using System.Globalization;
using WhisparrSync.Refusals;

namespace WhisparrSync.Jobs;

internal readonly record struct CountedNoun(string One, string Many)
{
    internal static CountedNoun Scene { get; } = new("scene", "scenes");

    internal static CountedNoun Movie { get; } = new("movie", "movies");

    internal string For(int count) => count == 1 ? One : Many;

    internal string Counted(int count)
        => string.Create(CultureInfo.InvariantCulture, $"{count:N0} {For(count)}");
}

internal static class SummaryCounts
{
    internal const string RefusedByWhisparr = "refused by Whisparr";

    // Whisparr can have answered: an answer past the read limit is counted here too.
    internal const string NotConfirmed = "not confirmed by Whisparr";

    internal const string NotInWhisparr = "not in Whisparr";

    internal const string NotAddedToWhisparr = "not added to Whisparr";

    internal const string JobWasCancelled = "The job was cancelled.";

    // Whisparr can have a search command that the job was stopped behind.
    internal const string CancelledBehindASearch = JobWasCancelled + " Whisparr can still start the search.";

    // The same where the line states the searches Whisparr took before that one.
    internal const string CancelledBehindOneMoreSearch =
        JobWasCancelled + " Whisparr can still start 1 more search.";

    // The first figure always stands, and a later zero is left out: a standing "0 failed" reads as
    // a fault.
    internal static string Figures(params ReadOnlySpan<(int Count, string Words)> figures)
    {
        var stated = new List<string>(figures.Length);
        for (var i = 0; i < figures.Length; i++)
        {
            if (i == 0 || figures[i].Count != 0)
            {
                stated.Add(string.Create(
                    CultureInfo.InvariantCulture, $"{figures[i].Count:N0} {figures[i].Words}"));
            }
        }

        return string.Join(", ", stated);
    }

    // A run that changed nothing says so in words, and its first other figure then names what was
    // counted. One with unconfirmed work keeps its zero, because Whisparr can have done that work.
    internal static string Outcome(
        string done,
        CountedNoun noun,
        int changed,
        RunEnding ending,
        params ReadOnlySpan<(int Count, string Words)> others)
        => Outcome($"Nothing was {done}.", done, noun, changed, ending, others);

    internal static string Outcome(
        string nothing,
        string done,
        CountedNoun noun,
        int changed,
        RunEnding ending,
        params ReadOnlySpan<(int Count, string Words)> others)
    {
        List<(int Count, string Words)> stated = [];
        foreach (var other in others)
        {
            if (other.Count != 0)
            {
                stated.Add(other);
            }
        }

        if (changed != 0 || stated.Exists(other => other.Words == NotConfirmed))
        {
            return Closed(Figures([(changed, $"{noun.For(changed)} {done}"), .. stated]), ending);
        }

        if (stated.Count == 0)
        {
            return AfterASentence(nothing, ending);
        }

        var (count, words) = stated[0];
        return nothing + " " + (stated.Count, ending, words) switch
        {
            (1, RunEnding.Reached, RefusedByWhisparr) => (count == 1
                    ? $"Whisparr refused the {noun.One}. "
                    : $"Whisparr refused all {noun.Counted(count)}. ")
                + RunRefusal.ReasonIsInItsLog,
            (1, RunEnding.Reached, NotInWhisparr) => $"Whisparr does not have the {noun.For(count)}.",
            _ => Closed(
                Figures([(count, $"{noun.For(count)} {words}"), .. stated[1..]]), ending),
        };
    }

    // A search that Whisparr took is under way and nothing is found yet, so its line is not a
    // count.
    internal static string SearchStarted(
        string searchedFor, RunEnding ending, params ReadOnlySpan<(int Count, string Words)> others)
        => WithOthers($"Whisparr is searching for {searchedFor}.", ending, others);

    // Not one of the figures, because it also says where the user finds the video. The verb names the
    // card's button.
    internal static string MayBeOwned(int count, string verb)
        => count switch
        {
            0 => string.Empty,
            1 => $" 1 skipped because you may already have it. {ToSeeTheVideo(verb)}",
            _ => string.Create(
                CultureInfo.InvariantCulture,
                $" {count:N0} skipped because you may already have them. {ToSeeTheVideo(verb)}"),
        };

    private static string ToSeeTheVideo(string verb) => $"To see the video, select {verb} on the card.";

    internal static string NotExcluded(int count) => count == 1 ? "was not excluded" : "were not excluded";

    // For a run that removed exclusions.
    internal static string StillMonitored(int count)
        => count switch
        {
            0 => string.Empty,
            1 => " Whisparr still monitors 1 scene and can download it.",
            _ => $" Whisparr still monitors {CountedNoun.Scene.Counted(count)} and can download them.",
        };

    internal static string Unchecked((int Count, string? NotAnsweredBy) scenes)
        => scenes.Count == 0
            ? string.Empty
            : $" Cove could not check {CountedNoun.Scene.Counted(scenes.Count)} against your library, because "
                + $"{scenes.NotAnsweredBy} did not send the file fingerprints.";

    internal static string WithOthers(
        string sentence, RunEnding ending, params ReadOnlySpan<(int Count, string Words)> others)
    {
        List<string> stated = [];
        foreach (var other in others)
        {
            if (other.Count != 0)
            {
                stated.Add(Figures(other));
            }
        }

        return stated.Count == 0
            ? AfterASentence(sentence, ending)
            : sentence + " " + Closed(string.Join(", ", stated), ending);
    }

    // Takes only the counts, so that it stands directly after them. Counts of nothing but refusals say it
    // already.
    internal static string WithWhereTheReasonIs(string counts, int refused, RunEnding ending)
        => refused > 0
            && ending is RunEnding.Reached
            && !counts.Contains(RunRefusal.ReasonIsInItsLog, StringComparison.Ordinal)
                ? counts + " " + RunRefusal.ReasonIsInItsLog
                : counts;

    internal static string Closed(string counts, RunEnding ending)
        => counts + ending switch
        {
            RunEnding.Cancelled => ", then cancelled.",
            RunEnding.StoppedAnswering
                => ", then Whisparr stopped answering. " + RunRefusal.CheckThatItIsRunning,
            RunEnding.Reached => ".",
            _ => throw new UnreachableException(),
        };

    internal static string AfterASentence(string sentence, RunEnding ending)
        => sentence + ending switch
        {
            RunEnding.Cancelled => " " + JobWasCancelled,
            RunEnding.StoppedAnswering
                => " Whisparr stopped answering. " + RunRefusal.CheckThatItIsRunning,
            RunEnding.Reached => string.Empty,
            _ => throw new UnreachableException(),
        };
}
