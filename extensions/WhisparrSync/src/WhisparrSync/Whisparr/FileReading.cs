using System.Text.Json.Nodes;
using static WhisparrSync.Whisparr.WhisparrPayloadReader;

namespace WhisparrSync.Whisparr;

/// <summary>What Whisparr reads out of one file, in the shape an import sends back to it.</summary>
internal sealed record FileReading(JsonObject Quality, JsonArray Languages)
{
    // Null where Whisparr read no quality.
    internal static FileReading? In(string body)
        => ArrayIn(body)?.OfType<JsonObject>().FirstOrDefault() is { } row ? Of(row) : null;

    internal static FileReading? Of(JsonObject row)
        => row["quality"] is JsonObject quality
            && StatesAQuality(quality)
                ? new FileReading(quality, row["languages"] as JsonArray ?? [])
                : null;

    // Whisparr's answer for a file it could read no quality from.
    private const int UnknownQualityId = 0;

    private static bool StatesAQuality(JsonObject quality)
        => quality["quality"] is JsonObject named
            && WholeNumber(named, "id") is { } id
            && id != UnknownQualityId;
}

internal sealed record FileToAttach(string Path, string FolderName, int EntityId, FileReading Reading);

/// <summary><c>Size</c> is null where Whisparr states none.</summary>
internal sealed record InstanceFile(bool IsThere, long? Size);
