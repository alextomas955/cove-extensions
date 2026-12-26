using System.Text.Json;
using WhisparrSync.Contracts;
using WhisparrSync.Whisparr;

namespace WhisparrSync.Missing;

/// <summary>What one instance row says about one scene, read once.</summary>
/// <remarks>
/// Every answer comes off the same row, so the state a card shows, the identifier a per-scene verb
/// names, the folder a relocation compares against and the quality the detail view names cannot
/// disagree about which scene they describe. Every member but the state is null where the answer
/// carried no row or the row carried nothing usable. <c>HasFile</c> is the row's own
/// <c>hasFile</c> flag. <c>FileName</c> is where the file it holds sits under <c>Path</c>.
/// </remarks>
internal sealed record SceneOnInstance(
    MissingSceneState State,
    int? InstanceId,
    string? Path = null,
    int? QualityProfileId = null,
    string? QualityName = null,
    bool? HasFile = null,
    string? FileName = null);

internal static class SceneRowProjector
{
    // No row is an absence rather than a failure, which is the one distinction a reader acts on
    // differently.
    internal static SceneOnInstance ReadRow(WhisparrResponse answered)
    {
        ArgumentNullException.ThrowIfNull(answered);

        // The per-scene route answers a held scene and an unheld one alike with a list, so a
        // not-found here is the instance stating an absence rather than declining to answer.
        if (answered.StatusCode == 404)
        {
            return Absent;
        }

        if (answered.Outcome() is not MonitorRefusalKind.None)
        {
            return Unknown;
        }

        JsonDocument parsed;
        try
        {
            parsed = JsonDocument.Parse(answered.Body);
        }
        catch (JsonException)
        {
            return Unknown;
        }

        using (parsed)
        {
            if (parsed.RootElement.ValueKind != JsonValueKind.Array)
            {
                return Unknown;
            }

            if (parsed.RootElement.GetArrayLength() == 0)
            {
                return Absent;
            }

            var row = parsed.RootElement[0];
            if (!row.TryGetProperty("monitored", out var monitored)
                || monitored.ValueKind is not (JsonValueKind.True or JsonValueKind.False))
            {
                return Unknown;
            }

            return new SceneOnInstance(
                monitored.GetBoolean()
                    ? MissingSceneState.Monitored
                    : MissingSceneState.Unmonitored,
                PositiveIn(row, "id"),
                TextIn(row, "path"),
                PositiveIn(row, "qualityProfileId"),
                QualityNameOn(row),
                FlagIn(row, "hasFile"),
                ObjectIn(row, "movieFile") is { } file ? TextIn(file, "relativePath") : null);
        }
    }

    // The quality name is nested three deep on the file: the file carries a quality model, which
    // carries the quality, which carries the name. A scene the instance holds no file for carries
    // no file member at all.
    private static string? QualityNameOn(JsonElement row)
        => ObjectIn(row, "movieFile") is { } file
            && ObjectIn(file, "quality") is { } model
            && ObjectIn(model, "quality") is { } quality
                ? TextIn(quality, "name")
                : null;

    internal static string? TextIn(JsonElement holder, string member)
        => holder.TryGetProperty(member, out var named)
            && named.ValueKind == JsonValueKind.String
            && named.GetString() is { } held
            && !string.IsNullOrWhiteSpace(held)
                ? held
                : null;

    private static bool? FlagIn(JsonElement holder, string member)
        => holder.TryGetProperty(member, out var named)
            && named.ValueKind is JsonValueKind.True or JsonValueKind.False
                ? named.GetBoolean()
                : null;

    private static int? PositiveIn(JsonElement holder, string member)
        => holder.TryGetProperty(member, out var named)
            && named.ValueKind == JsonValueKind.Number
            && named.TryGetInt32(out var held)
            && held > 0
                ? held
                : null;

    private static JsonElement? ObjectIn(JsonElement holder, string member)
        => holder.TryGetProperty(member, out var named) && named.ValueKind == JsonValueKind.Object
            ? named
            : null;

    private static SceneOnInstance Absent { get; } = new(MissingSceneState.NotAdded, null);

    private static SceneOnInstance Unknown { get; } = new(MissingSceneState.StatusUnknown, null);
}
