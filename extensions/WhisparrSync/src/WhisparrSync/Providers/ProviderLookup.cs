using System.Text.Json;

namespace WhisparrSync.Providers;

// What both catalogues read an answer with: the names a lookup tries, and a row's text members.
internal static class ProviderLookup
{
    // The name first, then each alias, skipping blanks.
    internal static IEnumerable<string> Candidates(string name, IReadOnlyList<string> aliases)
    {
        if (!string.IsNullOrWhiteSpace(name))
        {
            yield return name;
        }

        foreach (var alias in aliases)
        {
            if (!string.IsNullOrWhiteSpace(alias))
            {
                yield return alias;
            }
        }
    }

    // A member of any other JSON kind reads as absent.
    internal static string? Text(JsonElement row, string property)
        => row.ValueKind == JsonValueKind.Object
            && row.TryGetProperty(property, out var value)
            && value.ValueKind == JsonValueKind.String
                ? value.GetString()
                : null;
}
