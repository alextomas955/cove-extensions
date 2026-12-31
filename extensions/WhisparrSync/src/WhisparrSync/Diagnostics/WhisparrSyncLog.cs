using Microsoft.Extensions.Logging;
using WhisparrSync.Contracts;

namespace WhisparrSync.Diagnostics;

// No template here takes an API key or an address, because an address may carry credentials. A host
// name is enough to diagnose a failed request.
internal static partial class WhisparrSyncLog
{
    [LoggerMessage(
        EventId = 2100, Level = LogLevel.Warning,
        Message = "[WhisparrSync] a connection test to {Host} produced no response ({Failure})")]
    internal static partial void ConnectionTestProducedNoResponse(
        ILogger logger,
        string failure,
        string host);

    [LoggerMessage(
        EventId = 2101, Level = LogLevel.Information,
        Message = "[WhisparrSync] a concurrent mint had already stored the callback secret; the stored one is in use")]
    internal static partial void ConcurrentMintLostToAnExistingRow(ILogger logger);

    [LoggerMessage(
        EventId = 2102, Level = LogLevel.Warning,
        Message = "[WhisparrSync] a callback registration on Whisparr answered {WriteStatus} and was not confirmed")]
    internal static partial void CallbackRegistrationDidNotTake(
        ILogger logger,
        int writeStatus);

    // The address is one this extension composed for Whisparr to call. It carries no secret.
    [LoggerMessage(
        EventId = 2153, Level = LogLevel.Information,
        Message = "[WhisparrSync] Whisparr's test of the import webhook at {Address} did not reach Cove: {Reason}")]
    internal static partial void CallbackAddressNotReached(
        ILogger logger,
        string address,
        string reason);

    // The root, not the refused path, which the caller supplied.
    [LoggerMessage(
        EventId = 2103, Level = LogLevel.Information,
        Message = "[WhisparrSync] an import from Whisparr under {Root} registered nothing ({Cause})")]
    internal static partial void ImportRefused(
        ILogger logger,
        ImportRefusalCause cause,
        string root);

    [LoggerMessage(
        EventId = 2162, Level = LogLevel.Information,
        Message = "[WhisparrSync] an import from Whisparr named no path that could be read, so nothing was registered")]
    internal static partial void ImportUnreadable(ILogger logger);

    [LoggerMessage(
        EventId = 2104, Level = LogLevel.Information,
        Message = "[WhisparrSync] Whisparr sent the event type {EventType}, which this product does not act on")]
    internal static partial void ImportEventTypeIgnored(
        ILogger logger,
        string eventType);

    [LoggerMessage(
        EventId = 2151, Level = LogLevel.Information,
        Message = "[WhisparrSync] a backstop pass over Whisparr at {Host} read its history again after refused or held passes")]
    internal static partial void BackstopPassReadAgain(ILogger logger, string host);

    [LoggerMessage(
        EventId = 2150,
        Message = "[WhisparrSync] a backstop pass over Whisparr at {Host} imported nothing and kept its place: Cove has no metadata server for the source Whisparr uses")]
    internal static partial void BackstopPassHeld(ILogger logger, LogLevel level, string host);

    [LoggerMessage(
        EventId = 2108, Level = LogLevel.Warning,
        Message = "[WhisparrSync] a backstop pass ended in an unexpected failure; the next wake tries again")]
    internal static partial void BackstopPassFaulted(ILogger logger, Exception failure);

    [LoggerMessage(
        EventId = 2113, Level = LogLevel.Warning,
        Message = "[WhisparrSync] what an import left to do could not be started; the next wake tries again")]
    internal static partial void FollowUpFaulted(ILogger logger, Exception failure);

    // The count only: a path list grows with the batch.
    [LoggerMessage(
        EventId = 2109, Level = LogLevel.Information,
        Message = "[WhisparrSync] a follow-up scan over {Count} imported files was dropped at shutdown, and the next start takes the files up again")]
    internal static partial void FollowUpBatchDropped(ILogger logger, int count);

    // The source's registrable domain, never its address, which can carry credentials.
    [LoggerMessage(
        EventId = 2106, Level = LogLevel.Information,
        Message = "[WhisparrSync] the metadata source at {Source} applied nothing to a newly imported scene ({Failure})")]
    internal static partial void EnrichmentContained(ILogger logger, string source, string failure);

    [LoggerMessage(
        EventId = 2174, Level = LogLevel.Warning,
        Message = "[WhisparrSync] the details of a downloaded movie could not be written to its video ({Failure})")]
    internal static partial void MovieDetailsContained(ILogger logger, string failure);

    [LoggerMessage(
        EventId = 2115, Level = LogLevel.Warning,
        Message = "[WhisparrSync] the record the metadata source at {Source} supplied for a newly imported scene could not be written")]
    internal static partial void EnrichmentNotCommitted(ILogger logger, string source, Exception failure);

    // The failure's classification only: its message quotes the path, which the caller supplied.
    [LoggerMessage(
        EventId = 2111, Level = LogLevel.Warning,
        Message = "[WhisparrSync] the host's own import would not take a verified file ({Failure})")]
    internal static partial void HostImportContained(ILogger logger, string failure);

    [LoggerMessage(
        EventId = 2112, Level = LogLevel.Warning,
        Message = "[WhisparrSync] a backstop record from Whisparr could not be ingested ({Failure}); the walk went on")]
    internal static partial void BackstopRecordContained(
        ILogger logger,
        string failure);

    // Subject is what the request was about, in words that name no scene and no path. The level is
    // Debug where a Whisparr that is down is asked again.
    [LoggerMessage(
        EventId = 2117,
        Message = "[WhisparrSync] Whisparr at {Host} gave no usable answer about {Subject} ({Failure})")]
    internal static partial void NoUsableAnswer(
        ILogger logger, LogLevel level, string subject, string host, string failure);

    // Never the body.
    [LoggerMessage(
        EventId = 2120, Level = LogLevel.Warning,
        Message = "[WhisparrSync] an answer from {Host} was larger than the {Bound} bytes this extension reads at once and was refused")]
    internal static partial void ResponseBeyondReadBound(ILogger logger, string host, long bound);

    // The name of the character set is not logged, because whoever answered chose it.
    [LoggerMessage(
        EventId = 2126, Level = LogLevel.Warning,
        Message = "[WhisparrSync] an answer from {Host} is in a character set this extension does not know; its body was not read")]
    internal static partial void CharacterSetUnknown(ILogger logger, string? host);

    [LoggerMessage(
        EventId = 2152, Level = LogLevel.Warning,
        Message = "[WhisparrSync] a studio or performer scene list from {Host} passed {Bound} bytes or {Scenes} scenes and was refused")]
    internal static partial void CatalogueBeyondReadBound(
        ILogger logger, string host, long bound, int scenes);

    // The record of a request that makes Whisparr download. Only the entity kind is logged.
    [LoggerMessage(
        EventId = 2119, Level = LogLevel.Information,
        Message = "[WhisparrSync] a search was issued for a {Kind} the connected instance monitors")]
    internal static partial void SearchIssued(ILogger logger, WhisparrEntityKind kind);

    // Which scene the user asked for is not logged.
    [LoggerMessage(
        EventId = 2125, Level = LogLevel.Information,
        Message = "[WhisparrSync] a search was issued for one scene the connected instance holds")]
    internal static partial void SceneSearchIssued(ILogger logger);

    [LoggerMessage(
        EventId = 2145, Level = LogLevel.Warning,
        Message = "[WhisparrSync] the count after a library sync could not be finished ({Failure}); the sync itself finished")]
    internal static partial void CountAfterSyncDidNotFinish(ILogger logger, string failure);

    [LoggerMessage(
        EventId = 2116, Level = LogLevel.Warning,
        Message = "[WhisparrSync] the stored options blob could not be read, so a change was NOT written over it; the stored configuration stands and the change was lost")]
    internal static partial void OptionsMutationRefusedOverUnreadableBlob(ILogger logger);

    // Never the body: it carries titles and identifiers from the user's library.
    [LoggerMessage(
        EventId = 2121, Level = LogLevel.Warning,
        Message = "[WhisparrSync] an answer from {Provider} was larger than the {Bound} bytes this extension reads at once and was refused")]
    internal static partial void ProviderAnswerBeyondReadBound(
        ILogger logger, string provider, long bound);

    // The provider reports a refused key inside a success status. Without this line an expired key
    // reads as an empty catalogue.
    [LoggerMessage(
        EventId = 2122, Level = LogLevel.Warning,
        Message = "[WhisparrSync] {Provider} refused the catalogue query; no catalogue was read")]
    internal static partial void ProviderRefusedTheQuery(ILogger logger, string provider);

    [LoggerMessage(
        EventId = 2123,
        Message = "[WhisparrSync] {Provider} answered {Status}; no catalogue was read")]
    internal static partial void ProviderAnsweredWith(
        ILogger logger, LogLevel level, string provider, int status);

    // Without these two lines a provider that cannot be reached reads as an empty catalogue.
    [LoggerMessage(
        EventId = 2140, Level = LogLevel.Warning,
        Message = "[WhisparrSync] a read from {Provider} was contained ({Failure}); no catalogue was read")]
    internal static partial void ProviderReadContained(
        ILogger logger, string provider, string failure);

    [LoggerMessage(
        EventId = 2141, Level = LogLevel.Warning,
        Message = "[WhisparrSync] an answer from {Provider} was not JSON; no catalogue was read")]
    internal static partial void ProviderAnswerNotJson(ILogger logger, string provider);

    [LoggerMessage(
        EventId = 2139, Level = LogLevel.Warning,
        Message = "[WhisparrSync] a notification answer from Whisparr with status {Status} was not JSON")]
    internal static partial void NotificationAnswerUnreadable(ILogger logger, int? status);

    [LoggerMessage(
        EventId = 2143, Level = LogLevel.Information,
        Message = "[WhisparrSync] Link my files for one {Kind} ended: {Linked} linked, {FilesAttached} recorded by Whisparr, {FilesRefused} not recorded, {ScenesWithoutAnEntry} scenes with no Whisparr entry")]
    internal static partial void LinkingEnded(
        ILogger logger,
        WhisparrEntityKind kind,
        int linked,
        int filesAttached,
        int filesRefused,
        int scenesWithoutAnEntry);

    [LoggerMessage(
        EventId = 2148, Level = LogLevel.Warning,
        Message = "[WhisparrSync] the file of video {VideoId} was not linked: Whisparr's answer about scene {RemoteId} could not be read in the jobs after {FailedRuns} Cove scans, so the job moved past it")]
    internal static partial void AddedFileSteppedPast(
        ILogger logger,
        int videoId,
        string remoteId,
        int failedRuns);

    [LoggerMessage(
        EventId = 2154, Level = LogLevel.Warning,
        Message = "[WhisparrSync] Whisparr at {Host} refused a request to list performers; the next Link my files run tries again")]
    internal static partial void PerformersRefused(ILogger logger, string host);

    [LoggerMessage(
        EventId = 2155, Level = LogLevel.Information,
        Message = "[WhisparrSync] which performers Whisparr lists was not recorded ({Failure})")]
    internal static partial void ListedPerformersNotRecorded(ILogger logger, string failure);

    [LoggerMessage(
        EventId = 2156, Level = LogLevel.Error,
        Message = "[WhisparrSync] listing the performers of imported scenes in Whisparr failed; the imports are not affected")]
    internal static partial void ScenePerformersFaulted(ILogger logger, Exception failure);

    [LoggerMessage(
        EventId = 2157, Level = LogLevel.Information,
        Message = "[WhisparrSync] turned file renaming off in Whisparr at {Host}, because the Renamer extension is on")]
    internal static partial void RenamingTurnedOff(ILogger logger, string host);

    [LoggerMessage(
        EventId = 2158, Level = LogLevel.Warning,
        Message = "[WhisparrSync] a setting of Whisparr at {Host} was not changed ({Reason})")]
    internal static partial void SettingNotChanged(ILogger logger, string host, string reason);

    [LoggerMessage(
        EventId = 2159, Level = LogLevel.Error,
        Message = "[WhisparrSync] looking at Whisparr's file renaming settings failed; the next catch-up pass tries again")]
    internal static partial void RenamingFaulted(ILogger logger, Exception failure);

    [LoggerMessage(
        EventId = 2160, Level = LogLevel.Warning,
        Message = "[WhisparrSync] checking that Whisparr can still reach Cove failed; the next catch-up pass tries again")]
    internal static partial void CallbackRepairFaulted(ILogger logger, Exception failure);

    [LoggerMessage(
        EventId = 2161, Level = LogLevel.Warning,
        Message = "[WhisparrSync] starting Cove's Research for downloaded videos failed; the next wake tries again")]
    internal static partial void ResearchFaulted(ILogger logger, Exception failure);

    [LoggerMessage(
        EventId = 2163, Level = LogLevel.Warning,
        Message = "[WhisparrSync] looking for videos whose ID changed failed; the next catch-up pass tries again")]
    internal static partial void ChangedIdsFaulted(ILogger logger, Exception failure);

    [LoggerMessage(
        EventId = 2170, Level = LogLevel.Warning,
        Message = "[WhisparrSync] the file system refused {Act} in {Folder}: {Cause}")]
    internal static partial void FileSystemRefused(ILogger logger, string act, string? folder, string cause);

    // The log also has a line for each lost request. That one gives the technical cause and names no scene.
    // The reason is never the text of an answer as it came: it can name folders, studios and performers.
    [LoggerMessage(
        EventId = 2171, Level = LogLevel.Warning,
        Message = "[WhisparrSync] the library sync did not add or move scene {RemoteId} (Cove video {VideoId}), because Whisparr refused it: {Reason}")]
    internal static partial void SyncedSceneRefused(ILogger logger, string remoteId, int videoId, string reason);

    [LoggerMessage(
        EventId = 2172, Level = LogLevel.Warning,
        Message = "[WhisparrSync] Whisparr did not confirm scene {RemoteId} (Cove video {VideoId}) to the library sync: {Reason}")]
    internal static partial void SyncedSceneNotConfirmed(ILogger logger, string remoteId, int videoId, string reason);

    [LoggerMessage(
        EventId = 2173, Level = LogLevel.Warning,
        Message = "[WhisparrSync] this library sync named {Named} scenes that Whisparr refused or did not confirm; it counts further ones without naming them")]
    internal static partial void FurtherSyncedScenesOnlyCounted(ILogger logger, int named);

    [LoggerMessage(
        EventId = 2176, Level = LogLevel.Warning,
        Message = "[WhisparrSync] noting which file in Cove each download is failed; the next start tries again")]
    internal static partial void FilesInCoveNotNoted(ILogger logger, Exception failure);

    [LoggerMessage(
        EventId = 2177, Level = LogLevel.Warning,
        Message = "[WhisparrSync] Renamer was not told that Cove video {VideoId} is linked, so it can keep its old name")]
    internal static partial void RenamerNotTold(ILogger logger, int videoId, Exception failure);

    [LoggerMessage(
        EventId = 2178, Level = LogLevel.Warning,
        Message = "[WhisparrSync] the link of Cove video {VideoId} could not be noted for Cove's Research; the next start tries again")]
    internal static partial void LinkedFileNotNoted(ILogger logger, int videoId, Exception failure);

    // Type names, because Exception.Message can quote a path or an address.
    internal static string Classify(Exception failure)
        => failure.InnerException is { } cause
            ? $"{failure.GetType().Name} caused by {cause.GetType().Name}"
            : failure.GetType().Name;
}
