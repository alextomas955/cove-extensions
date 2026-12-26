using WhisparrSync.Adding;
using WhisparrSync.Identity;
using WhisparrSync.Jobs;

namespace WhisparrSync.Monitoring;

// Resolved when the run starts, not when it was enqueued: the instance can change the profile and
// the root at any time.
internal sealed record AddAllMissingAiming(
    MetadataSource Source,
    Func<string, CancellationToken, Task<SceneRegistration>> Register,
    Func<CancellationToken, Task> RefreshCatalogue);

/// <summary>The add-all-missing job's id and the line it reports.</summary>
public static class AddAllMissingJob
{
    public const string JobId = "add-all-missing";

    // Counts, never a list of scenes: the sentence must not grow with the entity.
    internal static string SummaryOf(AddAllMissingRun run)
    {
        ArgumentNullException.ThrowIfNull(run);

        if (run.NothingToRegister)
        {
            return "Nothing was added. No video has an ID from the metadata source Whisparr uses.";
        }

        return SummaryCounts.Outcome(
            "added",
            CountedNoun.Scene,
            run.Registered,
            run.Ending,
            (run.AlreadyHeld, "already in Whisparr"),
            (run.Excluded, "excluded in Whisparr"),
            (run.Refused, SummaryCounts.RefusedByWhisparr),
            (run.Unanswered, SummaryCounts.NotConfirmed));
    }
}
