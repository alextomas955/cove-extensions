using System.Diagnostics;
using Cove.Core.Auth;
using WhisparrSync.Contracts;

namespace WhisparrSync.Refusals;

// The sentence a run ends on. The browser words the refusal of a route.
internal static class RunRefusal
{
    internal const string SourceNotRead = "Cove could not read which metadata source Whisparr uses.";

    internal const string ScenesNotRead = "Cove could not read the list of scenes. Try again.";

    internal const string CheckThatItIsRunning = "Check that Whisparr is running.";

    internal const string ReasonIsInItsLog = "The reason is in Whisparr's System → Log Files.";

    // The heading in the settings under which the user enters the path.
    private const string LibraryPathsCard = "Library paths";

    private const string ResumeThem = "Resume them in Settings → Extensions → Whisparr Sync.";

    // To resume them, the account opens the settings and changes one.
    internal static string SearchWhilePaused(CovePrincipal? caller)
        => "Downloads are paused, so nothing was searched. "
            + (caller?.Has(Permissions.SystemSettingsWrite) is true
                && caller.Has(Permissions.ExtensionsConfigure)
                ? ResumeThem
                : "Ask someone who can change the Whisparr Sync settings to resume them.");

    internal static string SentenceFor(Refusal refusal)
        => refusal.Kind switch
        {
            RefusalKind.NotConfigured
                => "Whisparr is not connected. Connect it in Settings → Extensions → Whisparr Sync.",
            RefusalKind.NoIdentityInThisNamespace
                => "This studio or performer has no ID from the metadata source Whisparr uses. Add it under "
                    + "\"Remote IDs\" in its Edit dialog.",
            RefusalKind.SeveralIdentitiesInThisNamespace
                => "This studio or performer has more than one ID from the metadata source Whisparr uses. "
                    + "Remove the wrong ones under \"Remote IDs\" in its Edit dialog.",
            RefusalKind.NoQualityProfile
                => "Whisparr has no quality profile. Add one in Whisparr's Settings → Profiles.",
            RefusalKind.NoRootFolder
                => "Whisparr has no root folder. Add one in Whisparr's Settings → Media Management.",
            RefusalKind.ChosenQualityProfileGone
                => $"The quality profile \"{refusal.GoneQualityProfile}\" is no longer in Whisparr. Choose another "
                    + "one in Settings → Extensions → Whisparr Sync.",
            RefusalKind.NoAgreedRootForThisEntity
                => "Cove does not know where the video folder is in Whisparr. See "
                    + $"\"{LibraryPathsCard}\" in Settings → Extensions → Whisparr Sync.",
            RefusalKind.NoRootFolderInThisLibraryPath
                => $"Whisparr has no root folder for {refusal.LibraryPath}. Add one in Whisparr's "
                    + "Settings → Media Management.",
            RefusalKind.DidNotReachWhisparr
                => "Cove could not reach Whisparr. " + CheckThatItIsRunning,
            RefusalKind.InstanceRefused
                => "Whisparr refused the request. " + ReasonIsInItsLog,
            RefusalKind.AnswerTooLargeToRead
                => "Whisparr's answer is too large for Cove to read.",
            RefusalKind.MetadataSourceNotRead => SourceNotRead,
            RefusalKind.InstanceHoldsNoSuchEntity
                => "Whisparr does not have this studio or performer.",
            RefusalKind.InstanceDidNotReportTheChange
                => "Cove could not confirm the change in Whisparr.",
            RefusalKind.StartDateHasNoTag
                => "Monitor new releases needs two tag names in Whisparr, and Cove could not fill them in. Enter "
                    + "them in Whisparr's Settings → General, under \"Exclude Studio's after date Scenes Tag\" and "
                    + "\"Exclude Performer's after date Scenes Tag\", then try again.",
            RefusalKind.CallerMayNotReachThisEntity
                => "The account that started this job may no longer see this studio or performer.",
            RefusalKind.None
                or RefusalKind.WhisparrHasNoEntryForScene
                or RefusalKind.WhisparrAlreadyHoldsThisScene
                or RefusalKind.WhisparrIsNotMonitoringThisScene
                or RefusalKind.WhisparrHasNoFileForScene
                or RefusalKind.FileIsAtTheWantedQuality
                or RefusalKind.QualityProfileAllowsNoUpgrades
                or RefusalKind.SceneIsExcluded
                or RefusalKind.SceneIsNotExcluded
                or RefusalKind.SceneIsAlreadyExcluded
                or RefusalKind.SceneIsAlreadyInThatState
                or RefusalKind.LibraryMayHaveScene
                or RefusalKind.VideoIsMovie
                or RefusalKind.DownloadsPaused
                => throw new ArgumentException($"No run ends on {refusal.Kind}.", nameof(refusal)),
            _ => throw new UnreachableException(),
        };
}
