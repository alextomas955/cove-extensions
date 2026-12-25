using WhisparrSync.Whisparr;

namespace WhisparrSync.Tests.TestSupport;

// Every member of the outbound seam and the class of work each does, transcribed by hand. Only the
// classifications a name does not give away are annotated.
internal static class OutboundSeam
{
    public static IReadOnlyDictionary<string, WhisparrVerbClass> VerbClassByMember { get; } =
        new Dictionary<string, WhisparrVerbClass>(StringComparer.Ordinal)
        {
            [nameof(IWhisparrClient.ReadNotificationSchemaAsync)] = WhisparrVerbClass.Read,
            [nameof(IWhisparrClient.ListNotificationsAsync)] = WhisparrVerbClass.Read,
            [nameof(IWhisparrClient.ReadRootFoldersAsync)] = WhisparrVerbClass.Read,
            [nameof(IWhisparrClient.ReadMetadataSourceAsync)] = WhisparrVerbClass.Read,
            [nameof(IWhisparrClient.ReadQualityProfilesAsync)] = WhisparrVerbClass.Read,
            [nameof(IWhisparrClient.ReadHistoryAsync)] = WhisparrVerbClass.Read,
            [nameof(IWhisparrClient.ReadCommandAsync)] = WhisparrVerbClass.Read,
            [nameof(IWhisparrClient.IsCatalogueReadPendingAsync)] = WhisparrVerbClass.Read,
            [nameof(IWhisparrClient.CreateNotificationAsync)] = WhisparrVerbClass.Configure,
            [nameof(IWhisparrClient.UpdateNotificationAsync)] = WhisparrVerbClass.Configure,
            [nameof(IWhisparrClient.TestNotificationAsync)] = WhisparrVerbClass.Configure,
            [nameof(IWhisparrClient.ReadStudioAsync)] = WhisparrVerbClass.Read,
            [nameof(IWhisparrClient.AddMonitoredStudioAsync)] = WhisparrVerbClass.Act,
            [nameof(IWhisparrClient.SetStudioMonitoredAsync)] = WhisparrVerbClass.Act,
            [nameof(IWhisparrClient.MonitorStudioAtAsync)] = WhisparrVerbClass.Act,
            [nameof(IWhisparrClient.SetStudioScopeAsync)] = WhisparrVerbClass.Act,
            [nameof(IWhisparrClient.ReadPerformerAsync)] = WhisparrVerbClass.Read,
            [nameof(IWhisparrClient.AddMonitoredPerformerAsync)] = WhisparrVerbClass.Act,
            [nameof(IWhisparrClient.SetPerformerMonitoredAsync)] = WhisparrVerbClass.Act,
            [nameof(IWhisparrClient.AddSceneAsync)] = WhisparrVerbClass.Act,
            [nameof(IWhisparrClient.RefreshCatalogueAsync)] = WhisparrVerbClass.Act,
            // The request names no transfer parameter, which leaves the library's own files where
            // they are.
            [nameof(IWhisparrClient.MoveEntityFolderAsync)] = WhisparrVerbClass.Act,
            [nameof(IWhisparrClient.ReadFileAsync)] = WhisparrVerbClass.Read,
            [nameof(IWhisparrClient.ReadRecordedFilesAsync)] = WhisparrVerbClass.Read,
            [nameof(IWhisparrClient.ReadMediaManagementAsync)] = WhisparrVerbClass.Read,
            [nameof(IWhisparrClient.ReadNamingSettingsAsync)] = WhisparrVerbClass.Read,
            [nameof(IWhisparrClient.SetRenamingAsync)] = WhisparrVerbClass.Configure,
            [nameof(IWhisparrClient.SetMediaManagementAsync)] = WhisparrVerbClass.Configure,
            [nameof(IWhisparrClient.ReadHostSettingsAsync)] = WhisparrVerbClass.Read,
            [nameof(IWhisparrClient.AttachOwnedFilesAsync)] = WhisparrVerbClass.Act,
            [nameof(IWhisparrClient.SearchMonitoredAsync)] = WhisparrVerbClass.Grab,
            [nameof(IWhisparrClient.SearchScenesAsync)] = WhisparrVerbClass.Grab,
            [nameof(IWhisparrClient.ReadSceneByRemoteIdAsync)] = WhisparrVerbClass.Read,
            // Lists what the instance already holds under one entity. It is the missing surface's
            // own source of scenes and registers nothing.
            [nameof(IWhisparrClient.ReadEntityCatalogueAsync)] = WhisparrVerbClass.Read,
            [nameof(IWhisparrClient.ReadHeldEntitiesAsync)] = WhisparrVerbClass.Read,
            [nameof(IWhisparrClient.ReadHeldSceneCardsAsync)] = WhisparrVerbClass.Read,
            [nameof(IWhisparrClient.ReadDownloadsAsync)] = WhisparrVerbClass.Read,
            [nameof(IWhisparrClient.ReadHealthAsync)] = WhisparrVerbClass.Read,
            [nameof(IWhisparrClient.ReadQueueStatusAsync)] = WhisparrVerbClass.Read,
            [nameof(IWhisparrClient.ReduceExclusionsAsync)] = WhisparrVerbClass.Read,
            [nameof(IWhisparrClient.FindSceneExclusionAsync)] = WhisparrVerbClass.Read,
            [nameof(IWhisparrClient.SetSceneMonitoredAsync)] = WhisparrVerbClass.Act,
            [nameof(IWhisparrClient.AddSceneExclusionAsync)] = WhisparrVerbClass.Act,
            [nameof(IWhisparrClient.TakeOverSceneExclusionAsync)] = WhisparrVerbClass.Act,
            [nameof(IWhisparrClient.RemoveSceneExclusionAsync)] = WhisparrVerbClass.Act,
            // Adds the entity with searching off. Its body is asserted in NonGrabbingBodyTests.
            [nameof(IWhisparrClient.TrackStudioCatalogueAsync)] = WhisparrVerbClass.Act,
            [nameof(IWhisparrClient.TrackPerformerCatalogueAsync)] = WhisparrVerbClass.Act,
            [nameof(IWhisparrClient.TrackHeldStudioAsync)] = WhisparrVerbClass.Act,
            [nameof(IWhisparrClient.TrackHeldPerformerAsync)] = WhisparrVerbClass.Act,
            // Sends the visibility alone, so a listed performer stays unmonitored.
            [nameof(IWhisparrClient.ListPerformersAsync)] = WhisparrVerbClass.Act,
            // Reads a performer's details. An unmonitored performer's scene list is not read.
            [nameof(IWhisparrClient.RefreshPerformersAsync)] = WhisparrVerbClass.Act,
            [nameof(IWhisparrClient.ReadInstanceFolderAsync)] = WhisparrVerbClass.Read,
        };
}
