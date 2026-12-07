using System.Text.Json;
using System.Text.Json.Nodes;
using WhisparrSync.Contracts;
using WhisparrSync.Identity;

namespace WhisparrSync.Whisparr;

// What the instance sends, read where it sends it: which member of a payload names the imported
// file, which names the entity a file was matched to, and which names the scene's catalogue
// identifier.
internal static class WhisparrPayloadReader
{
    // The item type a scene row carries. The instance's catalogue also holds movie and jav items,
    // which share the scene resource and its routes.
    internal const string SceneItemType = "scene";

    // The webhook body member carrying the imported file.
    internal const string WebhookFileMember = "movieFile";

    // The importable row's member naming the entity a file was matched to.
    internal const string MatchedMember = "movie";

    // The naming resource's members renaming is read under, one per kind of entry this product
    // attaches files to. Any of them on renames the file, so a caller takes them together and refuses
    // where it could not read one of them. The jav member is not read: this product attaches no file
    // to a jav item.
    internal static IReadOnlyList<string> RenamingMembers { get; } = ["renameMovies", "renameScenes"];

    // A row naming no item type is kept: a studio or performer row carries none.
    internal static bool IsSceneItemType(string? itemType)
        => itemType is null || itemType.Equals(SceneItemType, StringComparison.OrdinalIgnoreCase);

    internal static bool IsSceneOrUntyped(JsonObject row)
    {
        ArgumentNullException.ThrowIfNull(row);
        return row["itemType"] is not JsonValue typed
            || !typed.TryGetValue<string>(out var itemType)
            || IsSceneItemType(itemType);
    }

    // The scene source a metadata source answer names, and whether the instance has locked it.
    // Null where the answer is not one, or names a source this product does not read.
    internal static (MetadataSource Source, bool Locked)? MetadataSourceIn(WhisparrResponse answered)
    {
        ArgumentNullException.ThrowIfNull(answered);
        if (WhisparrTransport.Refused(answered))
        {
            return null;
        }

        JsonObject? body;
        try
        {
            body = JsonNode.Parse(answered.Body) as JsonObject;
        }
        catch (JsonException)
        {
            return null;
        }

        var locked = body?["locked"] is JsonValue flag && flag.TryGetValue<bool>(out var held) && held;
        return SourceNamed(body?["sceneMetadataSource"]) is { } source ? (source, locked) : null;
    }

    private static MetadataSource? SourceNamed(JsonNode? member)
    {
        if (member is not JsonValue value || !value.TryGetValue<string>(out var named))
        {
            return null;
        }

        if (string.Equals(named, "stashDb", StringComparison.OrdinalIgnoreCase))
        {
            return MetadataSource.StashDb;
        }

        return string.Equals(named, "tpdb", StringComparison.OrdinalIgnoreCase)
            ? MetadataSource.ThePornDb
            : null;
    }

    // The webhook's movie carries no foreign id. It names the scene under the member of the source
    // the instance reads, and only that member identifies it. Null where the body names no
    // identifying value.
    internal static string? WebhookRemoteId(JsonObject body, MetadataSource source)
    {
        ArgumentNullException.ThrowIfNull(body);
        var member = source == MetadataSource.ThePornDb ? "tpdbId" : "stashId";
        return PayloadMember.Identifier(body["movie"] as JsonObject, member);
    }

    // The embedded movie's foreign id, which is the identifier in whichever source the instance
    // reads. Null where the record embeds no entity, which is imported without an identifier rather
    // than refused.
    internal static string? HistoryRemoteId(JsonObject record)
    {
        ArgumentNullException.ThrowIfNull(record);
        return PayloadMember.Identifier(record["movie"] as JsonObject, "foreignId");
    }

    // The instance addresses a scene by its own movie id and needs nothing else, so the entry the
    // library identified is complete without anything the instance matched.
    internal static JsonObject IdentifiedEntry(JsonObject entry, int row)
    {
        ArgumentNullException.ThrowIfNull(entry);
        ArgumentOutOfRangeException.ThrowIfLessThan(row, 1);

        entry["movieId"] = row;
        return entry;
    }

    // The submit entry for one matched row, or null where the row names nothing a file can be
    // attached to.
    internal static JsonObject? MatchedEntry(JsonObject row, JsonObject entry)
    {
        ArgumentNullException.ThrowIfNull(row);
        ArgumentNullException.ThrowIfNull(entry);

        if (PayloadMember.MatchedId(row, MatchedMember) is not { } movieId)
        {
            return null;
        }

        entry["movieId"] = movieId;
        entry["movieFileId"] = row["movieFileId"]?.DeepClone();
        return entry;
    }

    // Which monitor scope a studio's answer puts in force. This product sets no date gate on a
    // performer, so a performer answers null.
    //
    // Its presence is the whole reading. The value is never read and never compared against a
    // clock: what a scope covers on either side of that date is the instance's to decide. An
    // absent gate is the wider scope.
    internal static MonitorScope? ScopeIn(WhisparrEntityKind kind, JsonObject entity)
    {
        ArgumentNullException.ThrowIfNull(entity);

        if (kind != WhisparrEntityKind.Studio)
        {
            return null;
        }

        return entity["afterDate"] is null ? MonitorScope.AllScenes : MonitorScope.FutureScenes;
    }

    // Whether the quality the instance answered for a file it was asked to read is a reading of that
    // file. The submit that attaches the file requires a quality, and the instance is handed the
    // unknown quality when it is asked to read one. It answers that one back unchanged where it read
    // none, so the value it was given is the one answer that states nothing.
    internal static bool StatesAQuality(JsonObject quality)
    {
        ArgumentNullException.ThrowIfNull(quality);
        return QualityIdIn(quality) is not (null or WhisparrBodyProjector.UnknownQualityId);
    }

    private static int? QualityIdIn(JsonObject quality)
        => quality["quality"] is JsonObject named && named["id"] is JsonValue id
            && id.TryGetValue<int>(out var value)
                ? value
                : null;
}
