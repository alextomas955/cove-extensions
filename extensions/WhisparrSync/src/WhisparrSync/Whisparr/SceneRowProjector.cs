using System.Text.Json.Nodes;
using WhisparrSync.Contracts;
using static WhisparrSync.Whisparr.WhisparrPayloadReader;

namespace WhisparrSync.Whisparr;

/// <summary>What one instance row says about one scene, read once.</summary>
/// <remarks>
/// Every answer comes off the same row, so the state a card shows, the identifier a per-scene verb
/// names, the folder a relocation compares against and the quality the detail view names cannot
/// disagree about which scene they describe. Every member but the state is null where the instance
/// holds no row or the row carried nothing usable. <c>HasFile</c> is the row's own <c>hasFile</c> flag.
/// <c>FileName</c> is where the file it holds sits under <c>Path</c>.
/// </remarks>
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
    // An empty list is an absence. Null where the answer is no list, or where its row states no
    // monitored flag, which establishes nothing about the scene.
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

    // The file carries a quality model, which carries the quality, which carries the name.
    private static JsonObject? QualityOf(JsonObject? file)
        => (file?["quality"] as JsonObject)?["quality"] as JsonObject;
}
