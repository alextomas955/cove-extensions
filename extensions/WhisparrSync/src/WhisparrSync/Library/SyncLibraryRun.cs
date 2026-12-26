using WhisparrSync.Adding;
using WhisparrSync.Jobs;
using WhisparrSync.Linking;

namespace WhisparrSync.Library;

/// <summary>What one sync of the library did.</summary>
/// <remarks>
/// Counts only, because a list of scenes would grow with the library. <c>Monitoring</c> is null where the
/// reader did not ask for the scenes to be monitored.
/// </remarks>
internal sealed record SyncLibraryRun(
    RunEnding Ending, int Offered, RegistrationTally Scenes, SceneMonitorTally? Monitoring, LinkRun Linked)
{
    internal bool NothingToRegister => Ending is RunEnding.Reached && Offered == 0;

    internal bool EverySceneFailed
        => Ending is RunEnding.Reached
            && Offered > 0
            && Scenes.Refused + Scenes.Unanswered + Scenes.NotAdded == Offered;

    internal bool LeftWorkUndone
        => !NothingToRegister && (Linked.LeftFilesUnlinked || Monitoring is { Refused: > 0 });

    // The linking part says why no request was sent for the scenes that were not added.
    internal string Summary => ScenesSummary + " " + LinkSummary.Of(Linked);

    // Every scene that is not monitored is in the one figure, the excluded ones too.
    internal string ScenesSummary
    {
        get
        {
            if (NothingToRegister)
            {
                return "Nothing was added. No video in your library has an ID from the metadata source "
                    + "Whisparr uses.";
            }

            var monitoring = Monitoring ?? default;
            return SummaryCounts.Outcome(
                "added",
                CountedNoun.Scene,
                Scenes.Registered,
                Ending,
                (Scenes.AlreadyHeld, "already in Whisparr"),
                (Scenes.Moved, "moved to another folder"),
                (Scenes.Excluded, "excluded in Whisparr"),
                (Scenes.Refused, SummaryCounts.RefusedByWhisparr),
                (Scenes.Unanswered, SummaryCounts.NotConfirmed),
                (Scenes.NotAdded, SummaryCounts.NotAddedToWhisparr),
                (monitoring.Monitored, "monitored"),
                (monitoring.Refused + monitoring.LeftOut, "not monitored"));
        }
    }
}
