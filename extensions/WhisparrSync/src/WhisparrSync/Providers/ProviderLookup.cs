using System.Text.Json;

namespace WhisparrSync.Providers;

// What both catalogues read an answer with: the walk over the names a lookup tries, and a row's
// text and number members.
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
