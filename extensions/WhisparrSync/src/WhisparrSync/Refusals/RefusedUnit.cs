using Cove.Core.Interfaces;
using WhisparrSync.Contracts;

namespace WhisparrSync.Refusals;

/// <summary>How the unit of one item of a selection ends, by what acting on the item answered.</summary>
internal static class RefusedUnit
{
    // Every member is named, so a refusal kind added without an arm throws rather than arriving
    // under whichever outcome a fallthrough chose.
    // A scene already in the asked-for state needed nothing, so it succeeded. Any other refusal taken
    // before contacting the instance is a skip. Only an answer from the instance, or a request that
    // produced none, is a failure. An instance that does not hold the entity is the one instance answer
    // that is still a skip, because nothing was sent that failed. A change the instance did not report
    // is a failure: the request was accepted, so the entity is not known to be monitored.
    internal static JobUnitOutcome OutcomeOf(RefusalKind refusal)
        => refusal switch
        {
            RefusalKind.None
                or RefusalKind.WhisparrAlreadyHoldsThisScene
                or RefusalKind.SceneIsAlreadyExcluded
                or RefusalKind.SceneIsNotExcluded
                or RefusalKind.SceneIsAlreadyInThatState => JobUnitOutcome.Succeeded,
            RefusalKind.DidNotReachWhisparr
                or RefusalKind.InstanceRefused
                or RefusalKind.AnswerTooLargeToRead
                or RefusalKind.MetadataSourceNotRead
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
                or RefusalKind.SceneIsExcluded => JobUnitOutcome.Skipped,
            _ => throw new ArgumentOutOfRangeException(
                nameof(refusal), refusal, "This refusal kind has no unit outcome written down for it."),
        };
}
