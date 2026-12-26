using WhisparrSync.Contracts;
using WhisparrSync.Refusals;

namespace WhisparrSync.Monitoring;

// The sentence a run ends on where a refusal kept it from its work. A route answers the refusal
// itself and the browser words it; a run has only its one line.
internal static class RunRefusal
{
    internal const string SourceNotRead = "Cove could not read which metadata source Whisparr uses.";

    internal const string ScenesNotRead = "Cove could not read the list of scenes. Try again.";

    internal const string CheckThatItIsRunning = "Check that Whisparr is running.";

    internal const string ReasonIsInItsLog = "The reason is in Whisparr's System → Log Files.";

    // The heading in the settings under which the path of a Cove folder in Whisparr is entered.
    private const string LibraryPathsCard = "Library paths";

    // Every member a run can be refused with is named, so one added without a sentence throws rather
    // than arriving under another's.
    internal static string SentenceFor(Refusal refusal)
        => refusal.Kind switch
        {
            MonitorRefusalKind.NotConfigured
                => "Whisparr is not connected. Connect it in Settings → Extensions → Whisparr Sync.",
            MonitorRefusalKind.NoIdentityInThisNamespace
                => "This studio or performer has no ID from the metadata source Whisparr uses. Add it under "
                    + "\"Remote IDs\" in its Edit dialog.",
            MonitorRefusalKind.SeveralIdentitiesInThisNamespace
                => "This studio or performer has more than one ID from the metadata source Whisparr uses. "
                    + "Remove the wrong ones under \"Remote IDs\" in its Edit dialog.",
            MonitorRefusalKind.NoQualityProfile
                => "Whisparr has no quality profile. Add one in Whisparr's Settings → Profiles.",
            MonitorRefusalKind.NoRootFolder
                => "Whisparr has no root folder. Add one in Whisparr's Settings → Media Management.",
            MonitorRefusalKind.ChosenQualityProfileGone
                => $"{refusal.GoneChoice} is no longer in Whisparr. Choose another quality profile in "
                    + "Settings → Extensions → Whisparr Sync.",
            MonitorRefusalKind.ChosenRootFolderGone
                => $"{refusal.GoneChoice} is no longer a root folder in Whisparr. Choose another in "
                    + "Settings → Extensions → Whisparr Sync.",
            MonitorRefusalKind.NoAgreedRootForThisEntity
                => "Cove does not know the video folder's path in Whisparr. Enter it under "
                    + $"\"{LibraryPathsCard}\" in Settings → Extensions → Whisparr Sync.",
            MonitorRefusalKind.NoRootFolderInThisLibraryPath
                => $"Whisparr has no root folder for {refusal.LibraryPath}. Add one in Whisparr's "
                    + "Settings → Media Management.",
            MonitorRefusalKind.DidNotReachWhisparr
                => "Cove could not reach Whisparr. " + CheckThatItIsRunning,
            MonitorRefusalKind.InstanceRefused
                => "Whisparr refused the request. " + ReasonIsInItsLog,
            MonitorRefusalKind.AnswerTooLargeToRead
                => "Whisparr's answer is too large for Cove to read.",
            MonitorRefusalKind.MetadataSourceNotRead => SourceNotRead,
            MonitorRefusalKind.InstanceHoldsNoSuchEntity
                => "Whisparr does not have this studio or performer.",
            _ => throw new ArgumentOutOfRangeException(
                nameof(refusal), refusal.Kind, "This refusal has no run sentence written down for it."),
        };
}
