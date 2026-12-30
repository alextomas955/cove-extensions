using Cove.Core.Interfaces;
using WhisparrSync.Contracts;

namespace WhisparrSync.Refusals;

internal static class RefusedUnit
{
    // A scene already in the state asked for succeeded. A refusal taken before anything was sent is
    // a skip, and so is an entity Whisparr does not hold. An answer that turned the request down,
    // or none, is a failure, and so is a change Whisparr accepted and did not report.
    internal static JobUnitOutcome OutcomeOf(RefusalKind refusal)
        => refusal switch
        {
            RefusalKind.None
                or RefusalKind.WhisparrAlreadyHoldsThisScene
                or RefusalKind.SceneIsAlreadyExcluded
                or RefusalKind.SceneIsNotExcluded
                or RefusalKind.FileIsAtTheWantedQuality
                or RefusalKind.SceneIsAlreadyInThatState => JobUnitOutcome.Succeeded,
            RefusalKind.DidNotReachWhisparr
                or RefusalKind.InstanceRefused
                or RefusalKind.AnswerTooLargeToRead
                or RefusalKind.MetadataSourceNotRead
                or RefusalKind.StartDateHasNoTag
                or RefusalKind.InstanceDidNotReportTheChange => JobUnitOutcome.Failed,
            RefusalKind.NotConfigured
                or RefusalKind.CallerMayNotReachThisEntity
                or RefusalKind.NoIdentityInThisNamespace
                or RefusalKind.SeveralIdentitiesInThisNamespace
                or RefusalKind.NoQualityProfile
                or RefusalKind.NoRootFolder
                or RefusalKind.NoAgreedRootForThisEntity
                or RefusalKind.NoRootFolderInThisLibraryPath
                or RefusalKind.ChosenQualityProfileGone
                or RefusalKind.InstanceHoldsNoSuchEntity
                or RefusalKind.WhisparrHasNoEntryForScene
                or RefusalKind.WhisparrIsNotMonitoringThisScene
                or RefusalKind.WhisparrHasNoFileForScene
                or RefusalKind.QualityProfileAllowsNoUpgrades
                or RefusalKind.SceneIsExcluded
                or RefusalKind.DownloadsPaused
                or RefusalKind.LibraryMayHaveScene
                or RefusalKind.VideoIsMovie => JobUnitOutcome.Skipped,
            _ => throw new ArgumentOutOfRangeException(
                nameof(refusal), refusal, "This refusal kind has no unit outcome written down for it."),
        };
}
