using WhisparrSync.Contracts;
using WhisparrSync.Refusals;

namespace WhisparrSync.Monitoring;

// The sentence a run ends on where a refusal kept it from its work. A route answers the refusal
// itself and the browser words it; a run has only its one line.
internal static class RunRefusal
{
    internal const string SourceNotRead = "Cove could not read which metadata source Whisparr uses.";

    // Every member a run can be refused with is named, so one added without a sentence throws rather
    // than arriving under another's.
    internal static string SentenceFor(Refusal refusal)
        => refusal.Kind switch
        {
            MonitorRefusalKind.NotConfigured
                => "Whisparr is not connected. Connect it in Settings → Extensions → Whisparr Sync.",
            MonitorRefusalKind.NoIdentityInThisNamespace
                => "This studio or performer has no ID from the metadata source Whisparr uses.",
            MonitorRefusalKind.SeveralIdentitiesInThisNamespace
                => "This studio or performer has more than one ID from the metadata source Whisparr uses.",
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
                => "Cove does not know the video folder's path in Whisparr. Enter it under \"Connection\" in "
                    + "Settings → Extensions → Whisparr Sync.",
            MonitorRefusalKind.NoRootFolderInThisLibraryPath
                => "Whisparr has no root folder that holds this library path. Add one in Whisparr's "
                    + "Settings → Media Management.",
            MonitorRefusalKind.DidNotReachWhisparr
                => "Cove could not reach Whisparr. Check that Whisparr is running.",
            MonitorRefusalKind.InstanceRefused
                => "Whisparr refused the request. The reason is in Whisparr's System → Log Files.",
            MonitorRefusalKind.AnswerTooLargeToRead
                => "Whisparr's answer is too large for Cove to read.",
            MonitorRefusalKind.MetadataSourceNotRead => SourceNotRead,
            MonitorRefusalKind.InstanceHoldsNoSuchEntity
                => "Whisparr does not have this studio or performer.",
            _ => throw new ArgumentOutOfRangeException(
                nameof(refusal), refusal.Kind, "This refusal has no run sentence written down for it."),
        };
}
