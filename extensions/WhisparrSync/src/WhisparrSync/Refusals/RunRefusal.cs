using System.Diagnostics;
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
                => $"{refusal.GoneQualityProfile} is no longer in Whisparr. Choose another quality profile in "
                    + "Settings → Extensions → Whisparr Sync.",
            RefusalKind.NoAgreedRootForThisEntity
                => "Cove does not know the video folder's path in Whisparr. Enter it under "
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
                => "Whisparr accepted the change, but Cove could not confirm it.",
            RefusalKind.ScenesNotAllListed
                => "Whisparr did not list all scenes of this performer. Select Monitor new releases again later.",
            RefusalKind.SourceScenesNotRead
                => "Cove could not read the scenes of this performer from the metadata source. Check it in "
                    + "Settings → Data Sources & Data → Metadata Servers.",
            RefusalKind.CallerMayNotReachThisEntity
                => "The account that started this job may no longer see this studio or performer.",
            RefusalKind.MonitoringChangedSince
                => "The monitoring of this performer was changed after this job was started.",
            RefusalKind.None
                or RefusalKind.WhisparrHasNoEntryForScene
                or RefusalKind.WhisparrAlreadyHoldsThisScene
                or RefusalKind.WhisparrIsNotMonitoringThisScene
                or RefusalKind.SceneIsExcluded
                or RefusalKind.SceneIsNotExcluded
                or RefusalKind.SceneIsAlreadyExcluded
                or RefusalKind.SceneIsAlreadyInThatState
                or RefusalKind.LibraryMayHaveScene
                => throw new ArgumentException($"No run ends on {refusal.Kind}.", nameof(refusal)),
            _ => throw new UnreachableException(),
        };
}
