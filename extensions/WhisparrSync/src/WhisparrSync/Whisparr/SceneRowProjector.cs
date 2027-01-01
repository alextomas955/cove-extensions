using System.Text.Json.Nodes;
using WhisparrSync.Contracts;
using static WhisparrSync.Whisparr.WhisparrPayloadReader;

namespace WhisparrSync.Whisparr;

/// <summary>
/// What one Whisparr row says about one scene. Every member but the state is null where Whisparr
/// holds no row or the row carried nothing usable. <c>FileName</c> is where the file it holds is
/// under <c>Path</c>. <c>QualityCutoffNotMet</c> says that its quality is below the one the profile
/// stops at. Whisparr compares with another quality where the profile allows no upgrades.
/// <c>StudioId</c> and <c>PerformerIds</c> are the ids that the metadata source issued.
/// </summary>
internal sealed record SceneOnInstance(
    WhisparrEntityState State,
    int? InstanceId,
    string? Path = null,
    int? QualityProfileId = null,
    string? QualityName = null,
    bool? HasFile = null,
    string? FileName = null,
    bool? FileFitsScene = null,
    bool? QualityCutoffNotMet = null,
    string? StudioId = null,
    IReadOnlyList<string>? PerformerIds = null)
{
    internal WhisparrItemType ItemType { get; init; }

    internal static SceneOnInstance NotAdded { get; } = new(WhisparrEntityState.NotAdded, null);

    /// <summary>Whether the row names the studio or performer. False where it names none.</summary>
    internal bool IsOf(WhisparrEntityKind kind, string foreignId) => kind switch
    {
        WhisparrEntityKind.Studio => StudioId == foreignId,
        WhisparrEntityKind.Performer => PerformerIds?.Contains(foreignId) is true,
        _ => throw new ArgumentOutOfRangeException(
            nameof(kind), kind, "This is not an entity kind this product expresses."),
    };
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
            QualityNameIn(file),
            Flag(row, "hasFile"),
            NonBlankText(file, "relativePath"),
            NonBlankText(file, "matchTier") switch
            {
                "confirmed" or "hash" => true,
                "conflict" => false,
                _ => null,
            },
            file is null ? null : Flag(file, "qualityCutoffNotMet"),
            NonBlankText(row, "studioForeignId"),
            Strings(row["performerForeignIds"]))
        {
            ItemType = ItemTypeOf(row),
        };
    }

    internal static string? QualityNameIn(JsonObject? file)
        => NonBlankText((file?["quality"] as JsonObject)?["quality"] as JsonObject, "name");
}
