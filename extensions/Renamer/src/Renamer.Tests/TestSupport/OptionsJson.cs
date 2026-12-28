using System.Text.Json;
using System.Text.Json.Nodes;
using Renamer.Options;

namespace Renamer.Tests.TestSupport;

// Compares options by the document they are stored as. Members are sorted, because a Dictionary has no fixed
// order.
internal static class OptionsJson
{
    public static string Canonical(RenamerOptions? options)
    {
        Assert.NotNull(options);
        return Sorted(JsonSerializer.SerializeToNode(options, RenamerOptions.JsonOptions))
            ?.ToJsonString(new JsonSerializerOptions { WriteIndented = true }) ?? "null";
    }

    private static JsonNode? Sorted(JsonNode? node)
    {
        switch (node)
        {
            case JsonObject o:
                var sorted = new JsonObject();
                foreach (var member in o.OrderBy(m => m.Key, StringComparer.Ordinal))
                {
                    sorted[member.Key] = Sorted(member.Value?.DeepClone());
                }

                return sorted;
            case JsonArray a:
                return new JsonArray(a.Select(e => Sorted(e?.DeepClone())).ToArray());
            default:
                return node?.DeepClone();
        }
    }
}
