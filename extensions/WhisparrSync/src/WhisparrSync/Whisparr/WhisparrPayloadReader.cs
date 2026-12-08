using System.Globalization;
using System.Text.Json;
using System.Text.Json.Nodes;
using WhisparrSync.Contracts;
using WhisparrSync.Identity;

namespace WhisparrSync.Whisparr;

// What the instance sends, read where it sends it: which member of a payload names the scene's
// catalogue identifier, and which item type a row is.
internal static class WhisparrPayloadReader
{
    // The item type a scene row carries. The instance's catalogue also holds movie and jav items,
    // which share the scene resource and its routes.
    internal const string SceneItemType = "scene";

    // The naming resource's members renaming is read under, one per kind of entry this product
    // attaches files to. Any of them on renames the file, so a caller takes them together and refuses
    // where it could not read one of them. The jav member is not read: this product attaches no file
    // to a jav item.
    internal static IReadOnlyList<string> RenamingMembers { get; } = ["renameMovies", "renameScenes"];

    // Null where the body is not a JSON array at all.
    internal static JsonArray? ArrayIn(string? body) => Parsed(body) as JsonArray;

    // Null where the body is not a JSON object at all.
    internal static JsonObject? ObjectIn(string? body) => Parsed(body) as JsonObject;

    private static JsonNode? Parsed(string? body)
    {
        if (string.IsNullOrWhiteSpace(body))
        {
            return null;
        }

        try
        {
            return JsonNode.Parse(body);
        }
        catch (JsonException)
        {
            return null;
        }
    }

    // A member of any other JSON kind reads as absent.
    internal static string? Text(JsonObject row, string field)
        => row[field] is JsonValue value && value.TryGetValue<string>(out var text) ? text : null;

    // Null where the member is absent or blank. A JSON number renders as its invariant text, so a
    // body spelling one as a number and another as a string reaches the caller in one form.
    internal static string? RenderedText(JsonObject? parent, string member)
    {
        if (parent?[member] is not JsonValue value)
        {
            return null;
        }

        var rendered = value.TryGetValue<string>(out var text) ? text : value.ToString();
        return string.IsNullOrWhiteSpace(rendered) ? null : rendered;
    }

    internal static bool? Flag(JsonObject row, string field)
        => row[field] is JsonValue value && value.TryGetValue<bool>(out var flag) ? flag : null;

    // Keyed without regard to case: an identifier is a hexadecimal uuid and each side stored its own
    // spelling. Each key maps to the caller's spelling, which is what is answered back.
    internal static Dictionary<string, string> CallerSpellings(IEnumerable<string> ids)
    {
        var spellings = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
        foreach (var id in ids)
        {
            if (!string.IsNullOrWhiteSpace(id))
            {
                spellings[id] = id;
            }
        }

        return spellings;
    }

    // A row naming no item type is kept: a studio or performer row carries none.
    internal static bool IsSceneOrUntyped(JsonObject row)
    {
        ArgumentNullException.ThrowIfNull(row);
        return row["itemType"] is not JsonValue typed
            || !typed.TryGetValue<string>(out var itemType)
            || itemType is null
            || itemType.Equals(SceneItemType, StringComparison.OrdinalIgnoreCase);
    }

    // The scene source a metadata source answer names, and whether the instance has locked it.
    // Null where the answer is not one, or names a source this product does not read.
    internal static (MetadataSource Source, bool Locked)? MetadataSourceIn(WhisparrResponse answered)
    {
        ArgumentNullException.ThrowIfNull(answered);
        if (answered.Outcome() is not MonitorRefusalKind.None)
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
        return Identifier(body["movie"] as JsonObject, member);
    }

    // The embedded movie's foreign id, which is the identifier in whichever source the instance
    // reads. Null where the record embeds no entity, which is imported without an identifier rather
    // than refused.
    internal static string? HistoryRemoteId(JsonObject record)
    {
        ArgumentNullException.ThrowIfNull(record);
        return Identifier(record["movie"] as JsonObject, "foreignId");
    }

    // An identifier rendered as the number zero is unset. Taken as an identifier it would make
    // every unmatched scene the same scene, and an arrival carrying it would then re-point onto
    // whichever item was stamped with it first.
    private static string? Identifier(JsonObject? owner, string member)
        => RenderedText(owner, member) is { } rendered && !IsZero(rendered) ? rendered : null;

    private static bool IsZero(string rendered)
        => long.TryParse(rendered, NumberStyles.None, CultureInfo.InvariantCulture, out var number)
            && number == 0;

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
