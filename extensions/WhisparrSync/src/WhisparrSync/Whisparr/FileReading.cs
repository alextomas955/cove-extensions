using System.Text.Json.Nodes;
using static WhisparrSync.Whisparr.WhisparrPayloadReader;

namespace WhisparrSync.Whisparr;

/// <summary>What the instance reads out of one file, in the shape an import sends back to it.</summary>
internal sealed record FileReading(JsonObject Quality, JsonArray Languages)
{
    // Null where the instance read no quality: it refuses an import without one.
    internal static FileReading? In(string body)
        => ArrayIn(body)?.OfType<JsonObject>().FirstOrDefault() is { } row
            && row["quality"] is JsonObject quality
            && StatesAQuality(quality)
                ? new FileReading(quality, row["languages"] as JsonArray ?? [])
                : null;

    // What the instance answers for a file it could read no quality from.
    private const int UnknownQualityId = 0;

    // The unknown quality states nothing.
    private static bool StatesAQuality(JsonObject quality)
        => quality["quality"] is JsonObject named
            && WholeNumber(named, "id") is { } id
            && id != UnknownQualityId;
}

/// <summary>One file to attach to an entry the instance holds.</summary>
internal sealed record FileToAttach(string Path, string FolderName, int EntityId, FileReading Reading);

/// <summary>One file the instance lists in a folder. Size is null where it states none.</summary>
internal sealed record InstanceFile(string Path, long? Size)
{
    internal static InstanceFile? In(JsonObject row)
        => Text(row, "path") is { } path ? new InstanceFile(path, WholeNumber(row, "size")) : null;
}
