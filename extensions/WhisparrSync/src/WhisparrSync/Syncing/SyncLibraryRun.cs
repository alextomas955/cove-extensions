using WhisparrSync.Adding;
using WhisparrSync.Contracts;
using WhisparrSync.Jobs;
using WhisparrSync.Linking;
using WhisparrSync.Providers;

namespace WhisparrSync.Syncing;

/// <summary>
/// What one sync of the library did. Counts only, because a list of scenes would grow with the
/// library. <c>Monitoring</c> is null where the user did not ask for the scenes to be monitored.
/// </summary>
internal sealed record SyncLibraryRun(
    RunEnding Ending,
    MetadataSource Source,
    RegistrationTally Scenes,
    SceneMonitorTally? Monitoring,
    LinkRun Linked)
{
    internal bool NothingToRegister => Ending is RunEnding.Reached && Scenes.Offered == 0;

    internal bool EverySceneFailed => Ending is RunEnding.Reached && Scenes.EveryOneFailed;

    internal bool LeftWorkUndone
        => !NothingToRegister
            && (Linked.LeftFilesUnlinked || Linked.NotChanged > 0 || Monitoring is { Refused: > 0 });

    // The linking part says why no request was sent for the scenes that were not added.
    internal string Summary => ScenesSummary + " " + LinkSummary.Of(Linked);

    // Every scene that is not monitored is in the one figure, the excluded ones too.
    internal string ScenesSummary
    {
        get
        {
            if (NothingToRegister)
            {
                return $"Nothing was added. No video in your library has a {MetadataSourceName.Of(Source)} ID.";
            }

            var monitoring = Monitoring ?? default;
            return SummaryCounts.Outcome(
                "added",
                CountedNoun.Scene,
                Scenes[SceneRegistration.Registered],
                Ending,
                (monitoring.Monitored, "monitored"),
                (Linked.ScenesMoved, "moved to another folder"),
                (Scenes[SceneRegistration.AlreadyHeld], "already in Whisparr"),
                (Scenes[SceneRegistration.Excluded], "skipped (excluded)"),
                (Scenes[SceneRegistration.Refused], SummaryCounts.RefusedByWhisparr),
                (Scenes[SceneRegistration.Unanswered], SummaryCounts.NotConfirmed),
                (Scenes[SceneRegistration.NotAdded], SummaryCounts.NotAddedToWhisparr),
                (monitoring.Refused + monitoring.LeftOut, "not monitored"));
        }
    }
}
