using System.Text.Json.Nodes;
using static WhisparrSync.Whisparr.WhisparrPayloadReader;

namespace WhisparrSync.Whisparr;

/// <summary>A root folder as the instance spells it, and whether the instance says it can reach it.</summary>
internal sealed record OfferedRootFolder(string Path, bool Available)
{
    // In the order the instance lists them. One it says nothing about counts as available. Null where
    // the answer is no list, which is not the same as an instance that has none.
    internal static IReadOnlyList<OfferedRootFolder>? ListIn(string body)
        => ArrayIn(body) is { } rows
            ? [.. rows
                .OfType<JsonObject>()
                .Select(row => new OfferedRootFolder(
                    Text(row, "path") ?? string.Empty, Flag(row, "accessible") is not false))
                .Where(offered => !string.IsNullOrWhiteSpace(offered.Path))]
            : null;
}
