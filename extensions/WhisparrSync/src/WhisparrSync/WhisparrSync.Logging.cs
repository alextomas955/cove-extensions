using Microsoft.Extensions.Logging;
using WhisparrSync.Contracts;
using WhisparrSync.Import;

namespace WhisparrSync;

public sealed partial class WhisparrSync
{
    [LoggerMessage(
        EventId = 2000, Level = LogLevel.Warning,
        Message = "[WhisparrSync] the host supplied no Cove configuration; nothing measured from it can be resolved")]
    private partial void LogNoCoveConfiguration();

    // Information rather than Warning: the extension loads either way and reports the reading in its
    // own probe response.
    [LoggerMessage(
        EventId = 2001, Level = LogLevel.Information,
        Message = "[WhisparrSync] IScanService could not be obtained from this extension's container")]
    private partial void LogNoScanService();

    [LoggerMessage(
        EventId = 2002, Level = LogLevel.Information,
        Message = "[WhisparrSync] IMetadataServerService could not be obtained from this extension's container")]
    private partial void LogNoMetadataServerService();

}

// No template here takes an API key or an address: an address may carry credentials in its
// user-info, and a log sink is durable and readable. A host name carries none and is enough to
// diagnose an outbound failure.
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
        Message = "[WhisparrSync] a callback registration on Whisparr answered {WriteStatus} and the notification read back differently")]
    internal static partial void CallbackRegistrationDidNotTake(
        ILogger logger,
        int writeStatus);

    // The address is one this product composed for Whisparr to call. It carries no secret.
    [LoggerMessage(
        EventId = 2153, Level = LogLevel.Information,
        Message = "[WhisparrSync] Whisparr's test of the import webhook at {Address} did not reach Cove: {Reason}")]
    internal static partial void CallbackAddressNotReached(
        ILogger logger,
        string address,
        string reason);

    // The root, not the refused path: the path is caller-supplied, and the root comes from the
    // configured instance's own answer.
    [LoggerMessage(
        EventId = 2103, Level = LogLevel.Information,
        Message = "[WhisparrSync] an import from Whisparr under {Root} registered nothing ({Outcome})")]
    internal static partial void ImportRefused(
        ILogger logger,
        ImportOutcome outcome,
        string root);

    [LoggerMessage(
        EventId = 2104, Level = LogLevel.Information,
        Message = "[WhisparrSync] Whisparr sent the event type {EventType}, which this product does not act on")]
    internal static partial void ImportEventTypeIgnored(
        ILogger logger,
        string eventType);

    [LoggerMessage(
        EventId = 2105, Level = LogLevel.Warning,
        Message = "[WhisparrSync] reading Whisparr's declared root folders from {Host} produced no response")]
    internal static partial void ReportedRootReadFailed(
        ILogger logger,
        string host);

    [LoggerMessage(
        EventId = 2131, Level = LogLevel.Warning,
        Message = "[WhisparrSync] asking Whisparr at {Host} what it holds at a candidate path produced no response")]
    internal static partial void FolderProbeFailed(
        ILogger logger,
        string host);

    // Warning for the pass that starts a refusal, Debug for each pass that repeats it.
    [LoggerMessage(
        EventId = 2107,
        Message = "[WhisparrSync] a backstop pass over Whisparr at {Host} imported nothing and kept its place ({Outcome})")]
    internal static partial void BackstopPassRefused(
        ILogger logger,
        LogLevel level,
        BackstopPassOutcome outcome,
        string host);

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

    [LoggerMessage(
        EventId = 2114, Level = LogLevel.Warning,
        Message = "[WhisparrSync] the stored backstop interval could not be read; this wake worked to the default")]
    internal static partial void BackstopIntervalUnreadable(ILogger logger, Exception failure);

    // The count only: a path list grows with the batch.
    [LoggerMessage(
        EventId = 2109, Level = LogLevel.Information,
        Message = "[WhisparrSync] a follow-up scan over {Count} imported files was dropped at shutdown")]
    internal static partial void FollowUpBatchDropped(ILogger logger, int count);

    [LoggerMessage(
        EventId = 2110, Level = LogLevel.Warning,
        Message = "[WhisparrSync] no follow-up scan could be started over {Count} imported files")]
    internal static partial void FollowUpScanUnavailable(ILogger logger, int count);

    // The source's registrable domain, never its address: a domain carries no credential.
    [LoggerMessage(
        EventId = 2106, Level = LogLevel.Information,
        Message = "[WhisparrSync] the metadata source at {Source} applied nothing to a newly imported scene ({Failure})")]
    internal static partial void EnrichmentContained(ILogger logger, string source, string failure);

    [LoggerMessage(
        EventId = 2115, Level = LogLevel.Warning,
        Message = "[WhisparrSync] the record the metadata source at {Source} supplied for a newly imported scene could not be written")]
    internal static partial void EnrichmentNotCommitted(ILogger logger, string source, Exception failure);

    // The failure's classification only: the path is caller-supplied and the failure's own message
    // quotes it.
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

    [LoggerMessage(
        EventId = 2117, Level = LogLevel.Warning,
        Message = "[WhisparrSync] a monitoring request to Whisparr at {Host} produced no response ({Failure})")]
    internal static partial void MonitoringRequestContained(
        ILogger logger,
        string failure,
        string host);

    // Never the body: the value that passed the bound is the one that must not travel.
    [LoggerMessage(
        EventId = 2120, Level = LogLevel.Warning,
        Message = "[WhisparrSync] an answer from {Host} was larger than the {Bound} bytes this extension reads at once and was refused")]
    internal static partial void ResponseBeyondReadBound(ILogger logger, string host, long bound);

    // The name of the set is not said, because whoever answered chose it.
    [LoggerMessage(
        EventId = 2126, Level = LogLevel.Warning,
        Message = "[WhisparrSync] an answer from {Host} is in a character set this extension does not know; its body was not read")]
    internal static partial void CharacterSetUnknown(ILogger logger, string host);

    [LoggerMessage(
        EventId = 2152, Level = LogLevel.Warning,
        Message = "[WhisparrSync] a studio or performer scene list from {Host} passed {Bound} bytes or {Scenes} scenes and was refused")]
    internal static partial void CatalogueBeyondReadBound(
        ILogger logger, string host, long bound, int scenes);

    // The audit trail for the one verb that makes an instance download. The entity kind only: which
    // entity, which instance and which key are either caller-supplied or credentials.
    [LoggerMessage(
        EventId = 2119, Level = LogLevel.Information,
        Message = "[WhisparrSync] a search was issued for a {Kind} the connected instance monitors")]
    internal static partial void SearchIssued(ILogger logger, WhisparrEntityKind kind);

    // The per-scene half of the search above, given no arguments: which scene a reader asked for is
    // theirs.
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

    // Never the body: a catalogue body carries titles and identifiers from someone's library scope.
    [LoggerMessage(
        EventId = 2121, Level = LogLevel.Warning,
        Message = "[WhisparrSync] an answer from {Provider} was larger than the {Bound} bytes this extension reads at once and was refused")]
    internal static partial void ProviderAnswerBeyondReadBound(
        ILogger logger, string provider, long bound);

    // The provider reports an unusable credential as a refusal inside a success status. Without this
    // line an expired key reads as an empty catalogue.
    [LoggerMessage(
        EventId = 2122, Level = LogLevel.Warning,
        Message = "[WhisparrSync] {Provider} refused the catalogue query; no catalogue was read")]
    internal static partial void ProviderRefusedTheQuery(ILogger logger, string provider);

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
        EventId = 2123, Level = LogLevel.Warning,
        Message = "[WhisparrSync] a catalogue read was contained ({Failure}); the page states it could not be read")]
    internal static partial void CatalogueReadContained(ILogger logger, string failure);

    [LoggerMessage(
        EventId = 2124, Level = LogLevel.Warning,
        Message = "[WhisparrSync] the scene list of a studio or performer was not read from Whisparr ({Failure}); none of its scenes is known")]
    internal static partial void WorksReadContained(ILogger logger, string failure);


    [LoggerMessage(
        EventId = 2135, Level = LogLevel.Warning,
        Message = "[WhisparrSync] a catalogue tracking add to Whisparr at {Host} was contained ({Failure}); nothing was started")]
    internal static partial void TrackRequestContained(
        ILogger logger,
        string failure,
        string host);

    // Warning when an instance first stops answering, Debug while it stays down.
    [LoggerMessage(
        EventId = 2137,
        Message = "[WhisparrSync] the metadata source read from Whisparr at {Host} was contained ({Failure}); no scene was identified")]
    internal static partial void MetadataSourceReadContained(
        ILogger logger,
        LogLevel level,
        string failure,
        string host);

    [LoggerMessage(
        EventId = 2138, Level = LogLevel.Warning,
        Message = "[WhisparrSync] the exclusion list read from Whisparr at {Host} was contained ({Failure}); no exclusion was found")]
    internal static partial void ExclusionsReadContained(
        ILogger logger,
        string failure,
        string host);

    [LoggerMessage(
        EventId = 2139, Level = LogLevel.Warning,
        Message = "[WhisparrSync] a notification answer from Whisparr with status {Status} was not JSON")]
    internal static partial void NotificationAnswerUnreadable(ILogger logger, int status);

    [LoggerMessage(
        EventId = 2142, Level = LogLevel.Warning,
        Message = "[WhisparrSync] the command list read from Whisparr at {Host} was contained ({Failure}); the run did not wait for a catalogue read")]
    internal static partial void CommandListReadContained(
        ILogger logger,
        string failure,
        string host);

    [LoggerMessage(
        EventId = 2144, Level = LogLevel.Warning,
        Message = "[WhisparrSync] a setup check read from Whisparr at {Host} was contained ({Failure}); the check fails")]
    internal static partial void SetupReadContained(
        ILogger logger,
        string failure,
        string host);

    [LoggerMessage(
        EventId = 2149, Level = LogLevel.Warning,
        Message = "[WhisparrSync] the queue read from Whisparr at {Host} was contained ({Failure}); no download stage is shown")]
    internal static partial void QueueReadContained(
        ILogger logger,
        string failure,
        string host);

    [LoggerMessage(
        EventId = 2146, Level = LogLevel.Warning,
        Message = "[WhisparrSync] the health read from Whisparr at {Host} was contained ({Failure}); no health message is shown")]
    internal static partial void HealthReadContained(
        ILogger logger,
        string failure,
        string host);

    [LoggerMessage(
        EventId = 2147, Level = LogLevel.Warning,
        Message = "[WhisparrSync] the queue status read from Whisparr at {Host} was contained ({Failure}); no queue count is shown")]
    internal static partial void QueueStatusReadContained(
        ILogger logger,
        string failure,
        string host);

    [LoggerMessage(
        EventId = 2143, Level = LogLevel.Information,
        Message = "[WhisparrSync] Reflect owned for one {Kind} ended: {Linked} linked, {FilesAttached} recorded by Whisparr, {FilesRefused} not recorded, {ScenesWithoutAnEntry} scenes with no Whisparr entry")]
    internal static partial void ReflectOwnedEnded(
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
        Message = "[WhisparrSync] reading Whisparr's quality profiles from {Host} produced no response")]
    internal static partial void QualityProfileReadFailed(ILogger logger, string host);

    // Type names rather than Exception.Message, which can quote a filesystem path or a configured
    // address. A type name is chosen by whoever wrote the throw, so no part of it comes from a
    // caller or from a remote instance.
    internal static string Classify(Exception failure)
        => failure.InnerException is { } cause
            ? $"{failure.GetType().Name} caused by {cause.GetType().Name}"
            : failure.GetType().Name;
}
