using System.Text.Json.Nodes;
using WhisparrSync.Contracts;
using static WhisparrSync.Whisparr.WhisparrPayloadReader;

namespace WhisparrSync.Whisparr;

/// <summary>
/// What one Whisparr row says about one scene. Every member but the state is null where Whisparr
/// holds no row or the row carried nothing usable. <c>FileName</c> is where the file it holds is
/// under <c>Path</c>.
/// </summary>
internal sealed record SceneOnInstance(
    WhisparrEntityState State,
    int? InstanceId,
    string? Path = null,
    int? QualityProfileId = null,
    string? QualityName = null,
    bool? HasFile = null,
    string? FileName = null)
{
    internal static SceneOnInstance NotAdded { get; } = new(WhisparrEntityState.NotAdded, null);
}

internal static class SceneRowProjector
{
    // An empty list is an absence. Null where the answer is no list, or its row states no monitored
    // flag, which establishes nothing about the scene.
    internal static SceneOnInstance? SceneIn(string body)
    {
        if (ArrayIn(body) is not { } rows)
        {
            return null;
        }

        if (rows.Count == 0)
        {
            return SceneOnInstance.NotAdded;
        }

        if (rows[0] is not JsonObject row || Flag(row, "monitored") is not { } monitored)
        {
            return null;
        }

        var file = row["movieFile"] as JsonObject;
        return new SceneOnInstance(
            monitored ? WhisparrEntityState.Monitored : WhisparrEntityState.Unmonitored,
            PositiveId(row),
            NonBlankText(row, "path"),
            PositiveId(row, "qualityProfileId"),
            NonBlankText(QualityOf(file), "name"),
            Flag(row, "hasFile"),
            NonBlankText(file, "relativePath"));
    }

    private static JsonObject? QualityOf(JsonObject? file)
        => (file?["quality"] as JsonObject)?["quality"] as JsonObject;
}
