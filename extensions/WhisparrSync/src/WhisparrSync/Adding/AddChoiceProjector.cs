using System.Text.Json.Nodes;
using WhisparrSync.Contracts;
using WhisparrSync.Whisparr;

namespace WhisparrSync.Adding;

// The two lists an add chooses from, read out of what Whisparr answered. Null where the answer is
// no list, which is not the same as a list holding nothing.
internal static class AddChoiceProjector
{
    // The instance accepts an id below one and echoes it back. An entity stored with it can never
    // acquire anything, so such a row is no choice.
    internal static IReadOnlyList<QualityProfileChoice>? QualityProfilesIn(string? body)
        => WhisparrPayloadReader.ArrayIn(body) is { } offered
            ? [.. offered.OfType<JsonObject>().Select(ProfileIn).OfType<QualityProfileChoice>()]
            : null;

    internal static IReadOnlyList<RootFolderChoice>? RootFoldersIn(string? body)
        => WhisparrPayloadReader.ArrayIn(body) is { } offered
            ? [.. offered.OfType<JsonObject>().Select(RootFolderIn).OfType<RootFolderChoice>()]
            : null;

    // What an add names where nothing is chosen: the first row, in the order the instance offered
    // them. A sort would make the choice depend on this code rather than on the instance.
    internal static QualityProfileChoice? DefaultQualityProfileIn(string? body)
        => FirstRowIn(body) is { } row ? ProfileIn(row) : null;

    internal static string? DefaultRootFolderIn(string? body)
        => FirstRowIn(body) is { } row ? RootFolderIn(row)?.Path : null;

    private static JsonObject? FirstRowIn(string? body)
        => WhisparrPayloadReader.ArrayIn(body) is { Count: > 0 } offered ? offered[0] as JsonObject : null;

    private static QualityProfileChoice? ProfileIn(JsonObject row)
        => row["id"] is JsonValue value && value.TryGetValue<int>(out var id) && id >= 1
            ? new QualityProfileChoice(id, WhisparrPayloadReader.Text(row, "name") ?? "")
            : null;

    private static RootFolderChoice? RootFolderIn(JsonObject row)
        => WhisparrPayloadReader.Text(row, "path") is { } path && !string.IsNullOrWhiteSpace(path)
            ? new RootFolderChoice(
                path,
                WhisparrPayloadReader.Flag(row, "accessible") is not false,
                WhisparrPayloadReader.WholeNumber(row, "freeSpace"))
            : null;
}
