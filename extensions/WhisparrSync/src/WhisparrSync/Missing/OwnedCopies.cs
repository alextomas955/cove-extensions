using System.Runtime.CompilerServices;
using WhisparrSync.Contracts;
using WhisparrSync.Library;
using WhisparrSync.Providers;

namespace WhisparrSync.Missing;

// Copies holds the scenes of the batch that the library may hold. NotAnsweredBy names the source
// where it sent no fingerprints for the batch, so Copies says nothing about its scenes.
internal sealed record CheckedBatch(
    IReadOnlyList<string> Scenes, IReadOnlySet<string> Copies, string? NotAnsweredBy);

/// <summary>
/// Finds the missing scenes whose file is in the library under a video with no identifier from the
/// source. The source's fingerprints are looked up in Cove's own, so the cost follows the scenes
/// asked about and not the library.
/// </summary>
/// <remarks>
/// A fingerprint can be on the wrong scene, so a match says only that the user may have it. Works as
/// System: a caller who may not see the video would otherwise download the scene again.
/// </remarks>
internal sealed class OwnedCopies(
    ProviderCatalogueSource catalogues, FileHashPort library, TimeProvider clock)
{
    // The same picture hash in a file of another length is another cut or another scene.
    private const double SameLengthSeconds = 60;

    // The user waits for the press, and it goes on without this answer.
    private static readonly TimeSpan LongestWaitForAPress = TimeSpan.FromSeconds(10);

    /// <summary>The videos that match one scene, in the order of their identifiers.</summary>
    internal async Task<IReadOnlyList<HashedFile>> OfAsync(
        MetadataSource source, string providerSceneId, CancellationToken ct)
    {
        using var limit = new CancellationTokenSource(LongestWaitForAPress, clock);
        using var wait = CancellationTokenSource.CreateLinkedTokenSource(ct, limit.Token);
        try
        {
            var found = await ReadAsync(catalogues(source), source, [providerSceneId], wait.Token)
                .ConfigureAwait(false);
            return [.. found?[providerSceneId].DistinctBy(file => file.VideoId) ?? []];
        }
        catch (OperationCanceledException) when (!ct.IsCancellationRequested)
        {
            return [];
        }
    }

    /// <summary>
    /// Every scene given, in its order and in batches. A source that stops answering is not asked
    /// again.
    /// </summary>
    /// <param name="asked">False for a scene the source is not to be asked about.</param>
    internal async IAsyncEnumerable<CheckedBatch> InBatchesAsync(
        MetadataSource source,
        IReadOnlyList<string> providerSceneIds,
        Func<string, bool> asked,
        [EnumeratorCancellation] CancellationToken ct)
    {
        var catalogue = catalogues(source);
        var answers = true;
        foreach (var batch in providerSceneIds.Chunk(catalogue.ScenesPerFingerprintRead))
        {
            var copies = new HashSet<string>(StringComparer.Ordinal);
            string[] toAsk = answers ? [.. batch.Where(asked)] : [];
            if (toAsk.Length > 0)
            {
                var found = await ReadAsync(catalogue, source, toAsk, ct).ConfigureAwait(false);
                answers = found is not null;
                copies.UnionWith(found?.Select(scene => scene.Key) ?? []);
            }

            yield return new CheckedBatch(batch, copies, answers ? null : catalogue.ProviderName);
        }
    }

    // Null where the source did not answer.
    private async Task<ILookup<string, HashedFile>?> ReadAsync(
        IProviderCatalogue catalogue,
        MetadataSource source,
        IReadOnlyList<string> providerSceneIds,
        CancellationToken ct)
    {
        if (await catalogue.ReadFingerprintsAsync(providerSceneIds, ct).ConfigureAwait(false) is not { } stated)
        {
            return null;
        }

        List<(string Scene, FileHash Hash, int? Duration)> prints = [];
        foreach (var print in stated)
        {
            if (FileHash.Of(
                print.Algorithm is SceneHashAlgorithm.Oshash ? FileHash.Oshash : FileHash.Phash, print.Hash)
                is { } hash)
            {
                prints.Add((print.ProviderSceneId, hash, print.DurationSeconds));
            }
        }

        var files = (await library
                .FilesWithoutSourceIdAsync(source, [.. prints.Select(print => print.Hash).Distinct()], ct)
                .ConfigureAwait(false))
            .ToLookup(file => file.Hash);

        return prints
            .SelectMany(print => files[print.Hash]
                .Where(file => print.Hash.Type == FileHash.Oshash || SameLength(print.Duration, file.Duration))
                .Select(file => (print.Scene, File: file)))
            .OrderBy(match => match.File.VideoId)
            .ToLookup(match => match.Scene, match => match.File, StringComparer.Ordinal);
    }

    private static bool SameLength(int? stated, double seconds)
        => stated is > 0 && seconds > 0 && Math.Abs(seconds - stated.Value) <= SameLengthSeconds;
}
