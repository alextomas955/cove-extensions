using System.Text.Json.Nodes;
using WhisparrSync.Contracts;
using WhisparrSync.Whisparr;

namespace WhisparrSync.Adding;

// The quality profiles an add chooses from, read out of what Whisparr answered.
internal static class QualityProfileProjector
{
    // Null where the answer is no list, which is not the same as a list holding nothing.
    //
    // The instance accepts an id below one and echoes it back. An entity stored with it can never
    // acquire anything, so such a row is no choice.
    internal static IReadOnlyList<QualityProfileChoice>? ProfilesIn(string? body)
        => WhisparrPayloadReader.ArrayIn(body) is { } offered
            ? [.. offered.OfType<JsonObject>().Select(ProfileIn).OfType<QualityProfileChoice>()]
            : null;

    // What an add names where nothing is chosen: the first row, in the order the instance offered
    // them. A sort would make the choice depend on this code rather than on the instance.
    internal static QualityProfileChoice? DefaultIn(string? body)
        => WhisparrPayloadReader.ArrayIn(body) is { Count: > 0 } offered && offered[0] is JsonObject row
            ? ProfileIn(row)
            : null;

    private static QualityProfileChoice? ProfileIn(JsonObject row)
        => row["id"] is JsonValue value && value.TryGetValue<int>(out var id) && id >= 1
            ? new QualityProfileChoice(id, WhisparrPayloadReader.Text(row, "name") ?? "")
            : null;
}
