using System.Text.Json.Nodes;

namespace WhisparrSync.Tests.TestSupport;

internal sealed partial class WhisparrDouble
{
    /// <summary>
    /// Puts a scene on the exclusion list. Whisparr gives the reason "manual" to an entry a person
    /// made, and names the release date in the ones it makes itself.
    /// </summary>
    public JsonObject Excludes(string foreignId, string reason = "manual")
        => Added(Exclusions, new JsonObject
        {
            ["foreignId"] = foreignId,
            ["movieTitle"] = _known.GetValueOrDefault(foreignId)?.Title ?? "Example Scene",
            ["type"] = "scene",
            ["reason"] = reason,
        });
}
