using Cove.Plugins;
using Microsoft.Extensions.Logging;
using Renamer.Planner;

namespace Renamer.Options;

/// <summary>Converts the settings an older version saved, once, at load.</summary>
internal sealed partial class StoredOptionsConversion(
    IExtensionStore store, IRenamerDataPort port, ILogger<StoredOptionsConversion> log)
{
    // Which parts of the stored options still have a shape the conversion has not resolved.
    internal async Task<(bool Names, bool Destinations)> PendingAsync(CancellationToken ct)
    {
        var stored = await store.GetAsync(OptionsStore.Key, ct);
        return (OptionsMigration.Scan(stored).Any, OptionsMigration.HasLegacyDestinations(stored));
    }

    // Rewrites the stored options blob into the current model's shape exactly once: name-keyed
    // entity rules become stable ids, typed destination roots become a library path plus a
    // relative template, a sort naming a member the enum no longer declares becomes the default, and
    // settings for a kind the enum no longer declares are removed.
    //
    // Defers when a name still needing resolution belongs to an entity table holding no rows: that is
    // a library the extension cannot read yet, and converting against it resolves every name to
    // nothing and writes the user's whole rule set away. Deferring costs one pass on the next load;
    // converting early is unrecoverable, because the names are gone from the blob afterwards. The
    // stamp is written on the no-work path too, so an install with nothing to convert stops
    // re-scanning its blob every load.
    internal async Task RunAsync(CancellationToken ct)
    {
        if (await store.GetAsync(OptionsMigration.SchemaKey, ct) == OptionsMigration.CurrentSchema)
        {
            return;
        }

        var stored = await store.GetAsync(OptionsStore.Key, ct);
        if (string.IsNullOrWhiteSpace(stored))
        {
            // An install that never saved options has nothing to convert and nothing to stamp.
            return;
        }

        bool rewrote = false;

        var sorts = OptionsMigration.ConvertDroppedSorts(stored);
        if (sorts.Groups.Count > 0)
        {
            stored = sorts.Json;
            rewrote = true;
            foreach (string group in sorts.Groups)
            {
                LogOptionsSortReset(group);
            }
        }

        var withoutDroppedKind = OptionsMigration.RemoveDroppedKind(stored);
        if (withoutDroppedKind != stored)
        {
            stored = withoutDroppedKind;
            rewrote = true;
        }

        var legacy = OptionsMigration.Scan(stored);
        if (legacy.Any)
        {
            var tags = await port.ResolveNamesAsync(RenamerEntityKind.Tag, legacy.Tags, ct);
            var performers = await port.ResolveNamesAsync(RenamerEntityKind.Performer, legacy.Performers, ct);

            if ((legacy.Tags.Count > 0 && !tags.TableHasRows)
                || (legacy.Performers.Count > 0 && !performers.TableHasRows))
            {
                LogOptionsMigrationDeferred(legacy.Tags.Count, legacy.Performers.Count);
                return;
            }

            var conversion = OptionsMigration.Convert(stored, tags.Matches, performers.Matches);
            stored = conversion.Json;
            rewrote = true;
            LogRuleConversion(conversion);
        }

        var destinations = OptionsMigration.ConvertDestinationsToRoots(stored, port.LibraryRoots);
        if (destinations.Deferred)
        {
            // Unstamped for the reason the half above defers: a destination can only be placed under
            // a library path Cove supplies, and an empty list cannot be told from a host that has not
            // supplied one yet. Converting anyway drops every rule the user has.
            LogOptionsDestinationMigrationDeferred();
            return;
        }

        if (destinations.Changed)
        {
            stored = destinations.Json;
            rewrote = true;
            LogDestinationConversion(destinations);
        }

        if (rewrote)
        {
            await store.SetAsync(OptionsStore.Key, stored, ct);
        }

        await store.SetAsync(OptionsMigration.SchemaKey, OptionsMigration.CurrentSchema, ct);
    }

    private void LogRuleConversion(OptionsMigration.Conversion conversion)
    {
        foreach (var name in conversion.DroppedNames)
        {
            LogOptionsRuleDropped(name);
        }

        foreach (var collapse in conversion.CaseCollapses)
        {
            LogOptionsRuleCaseCollapsed(collapse.Name, collapse.MatchedId, collapse.AlsoMatchedIds.Count);
        }

        foreach (var discard in conversion.DiscardedDestinations)
        {
            LogOptionsDestinationDiscarded(discard.Key, discard.Id, discard.ClaimedBy);
        }
    }

    private void LogDestinationConversion(OptionsMigration.DestinationConversion destinations)
    {
        foreach (var rule in destinations.Rewritten)
        {
            LogOptionsDestinationRewritten(rule.Rule, rule.From, rule.ToRoot, rule.ToTemplate);
        }

        foreach (var rule in destinations.Dropped)
        {
            LogOptionsDestinationDropped(rule.Rule, rule.Stored);
        }
    }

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

    [LoggerMessage(
        EventId = 1076, Level = LogLevel.Information,
        Message = "[Renamer] options conversion: the {Group} sort is no longer offered; it now orders by name")]
    private partial void LogOptionsSortReset(string group);
}
