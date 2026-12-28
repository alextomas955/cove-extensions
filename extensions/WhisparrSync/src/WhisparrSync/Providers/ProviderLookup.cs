using System.Text.Json;

namespace WhisparrSync.Providers;

internal static class ProviderLookup
{
    // Asks under each candidate until one decides. A candidate that did not reach the provider ends
    // the walk, because the next alias would meet the same failure.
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

    // Null where no row has the name, so a caller can read the next page.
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

    // The two providers list a scene's hashes alike but for the member that names the algorithm. A
    // hash of any other algorithm is left out.
    internal static IEnumerable<SceneFingerprint> Fingerprints(
        string providerSceneId, JsonElement scene, string list, string algorithm)
    {
        if (scene.ValueKind != JsonValueKind.Object
            || !scene.TryGetProperty(list, out var rows)
            || rows.ValueKind != JsonValueKind.Array)
        {
            yield break;
        }

        foreach (var row in rows.EnumerateArray())
        {
            if (Text(row, "hash") is { Length: > 0 } hash
                && Enum.TryParse<SceneHashAlgorithm>(Text(row, algorithm), ignoreCase: true, out var named))
            {
                yield return new SceneFingerprint(providerSceneId, named, hash, Number(row, "duration"));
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

    // The identifiers of the rows under one member, or null where it holds no list.
    internal static IReadOnlyList<string>? Ids(JsonElement answer, string property)
        => answer.ValueKind == JsonValueKind.Object
            && answer.TryGetProperty(property, out var rows)
            && rows.ValueKind == JsonValueKind.Array
                ? [.. rows.EnumerateArray().Select(row => Text(row, "id")).OfType<string>()]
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
