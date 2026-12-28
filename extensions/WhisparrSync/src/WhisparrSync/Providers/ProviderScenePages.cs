using System.Text.Json;

namespace WhisparrSync.Providers;

// Each page is a request that is counted against the user's key, and the tab waits for all of them.
internal static class ProviderScenePages
{
    internal const int Most = 5;

    internal const int PerPage = 100;

    // Null as soon as one page is, because the scenes on it are then not known.
    internal static async Task<IReadOnlyList<string>?> ReadAsync(
        int size, Func<int, Task<JsonElement?>> rowsOf)
    {
        var pages = (size + PerPage - 1) / PerPage;
        if (pages > Most)
        {
            return null;
        }

        var ids = new List<string>(size);
        foreach (var rows in await Task.WhenAll(Enumerable.Range(1, pages).Select(rowsOf)).ConfigureAwait(false))
        {
            if (rows is not { ValueKind: JsonValueKind.Array } read)
            {
                return null;
            }

            ids.AddRange(read.EnumerateArray().Select(row => ProviderLookup.Text(row, "id")).OfType<string>());
        }

        return ids;
    }
}
