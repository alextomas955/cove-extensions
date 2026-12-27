using Microsoft.Extensions.Logging;
using Renamer.Planner;

namespace Renamer;

// The renamer slice's log messages, generated against the partial class's _log field. Renames and
// moves change files on disk, so a batch, an undo and an auto-rename each record the old and new
// path, skip reasons and a summary.
public sealed partial class Renamer
{
    [LoggerMessage(
        EventId = 1053, Level = LogLevel.Warning,
        Message = "[Renamer] could not delete a value that an older version stored; the settings page may stay unreadable")]
    private partial void LogObsoleteValuePurgeFailed(Exception ex);

    [LoggerMessage(
        EventId = 1066, Level = LogLevel.Warning,
        Message = "[Renamer] could not convert the stored options to stable entity ids; the settings page may stay unreadable until the next load retries")]
    private partial void LogOptionsMigrationFailed(Exception ex);

    [LoggerMessage(
        EventId = 1067, Level = LogLevel.Information,
        Message = "[Renamer] options conversion deferred: {Tags} tag and {Performers} performer name(s) are still stored, but their table holds no rows yet; retrying on the next load")]
    private partial void LogOptionsMigrationDeferred(int tags, int performers);

    // A dropped rule is configuration the user wrote and will not get back, so the name is logged even
    // though it is user data: without it they cannot tell which rule stopped applying.
    [LoggerMessage(
        EventId = 1068, Level = LogLevel.Warning,
        Message = "[Renamer] options conversion: the rule for '{Name}' was dropped because no entity of that name exists any more")]
    private partial void LogOptionsRuleDropped(string name);

    [LoggerMessage(
        EventId = 1069, Level = LogLevel.Warning,
        Message = "[Renamer] options conversion: '{Name}' matched {AlsoMatched} further entit(ies) differing only by case; the rule now applies to id {MatchedId} alone")]
    private partial void LogOptionsRuleCaseCollapsed(string name, int matchedId, int alsoMatched);

    [LoggerMessage(
        EventId = 1070, Level = LogLevel.Warning,
        Message = "[Renamer] options conversion: the destination for '{Key}' was discarded because it resolves to id {Id}, already routed by '{ClaimedBy}'")]
    private partial void LogOptionsDestinationDiscarded(string key, int id, string claimedBy);

    [LoggerMessage(
        EventId = 1071, Level = LogLevel.Information,
        Message = "[Renamer] options conversion deferred: the stored destination rules must be placed under Cove's library paths and the host supplied none; retrying on the next load")]
    private partial void LogOptionsDestinationMigrationDeferred();

    [LoggerMessage(
        EventId = 1072, Level = LogLevel.Information,
        Message = "[Renamer] options conversion: {Rule} moved from '{From}' to library path '{ToRoot}' plus template '{ToTemplate}'")]
    private partial void LogOptionsDestinationRewritten(string rule, string from, string toRoot, string toTemplate);

    [LoggerMessage(
        EventId = 1073, Level = LogLevel.Warning,
        Message = "[Renamer] options conversion: {Rule} was dropped because its destination '{Stored}' lies under no Cove library path; its items follow the default destination from now on")]
    private partial void LogOptionsDestinationDropped(string rule, string stored);

    // The library anchor is unavailable for the whole load, so every destination measured from a file's
    // own library path plans as SkipUnanchored until the host supplies its configuration.
    [LoggerMessage(
        EventId = 1074, Level = LogLevel.Warning,
        Message = "[Renamer] the host supplied no Cove configuration; destinations measured from a file's own library path cannot be resolved")]
    private partial void LogNoCoveConfiguration();

    // Written before the throw that refuses the load, because the host reports that throw as a
    // disable with no table named.
    [LoggerMessage(
        EventId = 1063, Level = LogLevel.Error,
        Message = "[Renamer] the undo journal table '{Table}' cannot be read; refusing to load rather than rename unjournalled")]
    private partial void LogJournalUnreachable(Exception ex, string table);

    [LoggerMessage(
        EventId = 1020, Level = LogLevel.Information,
        Message = "[Renamer] auto-renamer: {Kind} id={EntityId} {Status} '{Old}' -> '{New}'")]
    private partial void LogAutoRenamed(
        RenamerFileKind kind, int entityId, RenamerStatus status, string old, string @new);

    [LoggerMessage(
        EventId = 1023, Level = LogLevel.Warning,
        Message = "[Renamer] auto-renamer: {Kind} id={EntityId} renamed WITH a warning: {Reason}")]
    private partial void LogAutoRenamedWithWarning(RenamerFileKind kind, int entityId, string reason);

    [LoggerMessage(
        EventId = 1021, Level = LogLevel.Warning,
        Message = "[Renamer] auto-renamer: {Kind} id={EntityId} FAILED '{Old}' -> '{New}': {Reason}")]
    private partial void LogAutoRenamerFailed(
        RenamerFileKind kind, int entityId, string old, string @new, string reason);

    [LoggerMessage(
        EventId = 1022, Level = LogLevel.Error,
        Message = "[Renamer] auto-renamer failed for {Kind} id={EntityId}")]
    private partial void LogAutoRenamerError(Exception ex, RenamerFileKind kind, int entityId);

    [LoggerMessage(
        EventId = 1076, Level = LogLevel.Information,
        Message = "[Renamer] options conversion: the {Group} sort is no longer offered; it now orders by name")]
    private partial void LogOptionsSortReset(string group);
}
