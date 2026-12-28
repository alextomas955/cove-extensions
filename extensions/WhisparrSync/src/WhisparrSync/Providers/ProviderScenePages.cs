namespace WhisparrSync.Providers;

// Each page is a request that is counted against the user's key, and the tab waits for all of them.
internal static class ProviderScenePages
{
    private const int MostPages = 5;

    internal static int MostScenes(IProviderCatalogue catalogue) => MostPages * catalogue.ScenesPerPage;

    // Null as soon as one page is, because the scenes on it are then not known.
    internal static async Task<IReadOnlyList<string>?> ReadAsync(
        IProviderCatalogue catalogue, ProviderCatalogueRequest request, int size, CancellationToken ct)
    {
        if (await catalogue.OpenScenesAsync(request, ct).ConfigureAwait(false) is not { } readPage)
        {
            return null;
        }

        var read = await Task.WhenAll(Enumerable.Range(1, (size + catalogue.ScenesPerPage - 1) / catalogue.ScenesPerPage)
            .Select(page => readPage(page, ct))).ConfigureAwait(false);
        return read.All(page => page is not null)
            ? [.. read.SelectMany(page => page!)]
            : null;
    }
}
