using System.Text.Json;

namespace WhisparrSync.Providers;

// What both catalogues read an answer with: the walk over the names a lookup tries, the exact match
// among the rows found, and a row's text and number members.
internal static class ProviderLookup
{
    // Asks under each candidate until one decides. A candidate that did not reach the provider ends
    // the walk: asking under the next alias would send again into the same failure and could answer
    // an absence for it.
    internal static async Task<ProviderIdentityLookup> FirstDecidedAsync(
        string name, IReadOnlyList<string> aliases, Func<string, Task<ProviderIdentityLookup>> ask)
    {
        foreach (var candidate in Candidates(name, aliases))
        {
            var found = await ask(candidate).ConfigureAwait(false);
            if (found.Outcome is not ProviderLookupOutcome.Unmatched)
            {
                return found;
            }
        }

        return new ProviderIdentityLookup(ProviderLookupOutcome.Unmatched);
    }

    // The name first, then each alias, skipping blanks.
    private static IEnumerable<string> Candidates(string name, IReadOnlyList<string> aliases)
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

    // Null where no row has the name, so a caller can read the next page. Two rows with the name are
    // ambiguous rather than a pick: the provider names both.
    internal static ProviderIdentityLookup? ExactMatch(
        JsonElement rows, string name, Func<JsonElement, string?> idOf)
    {
        var matched = new List<string>();
        foreach (var row in rows.EnumerateArray())
        {
            if (string.Equals(Text(row, "name"), name, StringComparison.OrdinalIgnoreCase)
                && idOf(row) is { Length: > 0 } id)
            {
                matched.Add(id);
            }
        }

        return matched.Count switch
        {
            0 => null,
            1 => ProviderIdentityLookup.Matched(matched[0]),
            _ => new ProviderIdentityLookup(ProviderLookupOutcome.Ambiguous),
        };
    }

    // A member of any other JSON kind reads as absent.
    internal static string? Text(JsonElement row, string property)
        => row.ValueKind == JsonValueKind.Object
            && row.TryGetProperty(property, out var value)
            && value.ValueKind == JsonValueKind.String
                ? value.GetString()
                : null;

    // Null also where the number is not a 32-bit whole number.
    internal static int? Number(JsonElement row, string property)
        => row.ValueKind == JsonValueKind.Object
            && row.TryGetProperty(property, out var value)
            && value.ValueKind == JsonValueKind.Number
            && value.TryGetInt32(out var number)
                ? number
                : null;
}
