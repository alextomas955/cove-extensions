using System.Runtime.CompilerServices;
using WhisparrSync.Contracts;
using WhisparrSync.Library;
using WhisparrSync.Providers;

namespace WhisparrSync.Missing;

// Copies holds the scenes of the batch that the library may hold. NotAnsweredBy names the source
// where it sent no fingerprints for the batch, so Copies says nothing about its scenes.
internal sealed record CheckedBatch(
    IReadOnlyList<string> Scenes, IReadOnlySet<string> Copies, string? NotAnsweredBy);

// Named is the first video that the caller may see, and null where there is none.
internal sealed record OwnedCopy(HashedFile? Named);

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

    private const int VideosPerCheck = 100;

    // The user waits for the press, and it goes on without this answer.
    private static readonly TimeSpan LongestWaitForAPress = TimeSpan.FromSeconds(10);

    /// <summary>Null where no video matches the scene.</summary>
    /// <param name="visible">Which of the videos the caller may see.</param>
    internal async Task<OwnedCopy?> OfAsync(
        MetadataSource source,
        string providerSceneId,
        Func<IReadOnlyList<int>, CancellationToken, Task<IReadOnlyList<int>>> visible,
        CancellationToken ct)
    {
        OwnedCopy? found = null;
        using var limit = new CancellationTokenSource(LongestWaitForAPress, clock);
        using var wait = CancellationTokenSource.CreateLinkedTokenSource(ct, limit.Token);
        try
        {
            if (await PrintsAsync(catalogues(source), [providerSceneId], wait.Token).ConfigureAwait(false)
                is not { } prints)
            {
                return null;
            }

            await foreach (var matches in MatchesAsync(source, prints, wait.Token)
                .Chunk(VideosPerCheck).WithCancellation(wait.Token).ConfigureAwait(false))
            {
                found = new OwnedCopy(null);
                var seen = await visible(
                    [.. matches.Select(match => match.File.VideoId).Distinct()], wait.Token).ConfigureAwait(false);
                if (matches.FirstOrDefault(match => seen.Contains(match.File.VideoId)).File is { } named)
                {
                    return new OwnedCopy(named);
                }
            }
        }
        catch (OperationCanceledException) when (!ct.IsCancellationRequested)
        {
            // What was found until then still stops the press.
        }

        return found;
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
                var prints = await PrintsAsync(catalogue, toAsk, ct).ConfigureAwait(false);
                answers = prints is not null;
                await foreach (var (scene, _) in MatchesAsync(source, prints ?? [], ct).ConfigureAwait(false))
                {
                    copies.Add(scene);
                }
            }

            yield return new CheckedBatch(batch, copies, answers ? null : catalogue.ProviderName);
        }
    }

    // Null where the source did not answer.
    private static async Task<IReadOnlyList<ScenePrint>?> PrintsAsync(
        IProviderCatalogue catalogue, IReadOnlyList<string> providerSceneIds, CancellationToken ct)
    {
        if (await catalogue.ReadFingerprintsAsync(providerSceneIds, ct).ConfigureAwait(false) is not { } stated)
        {
            return null;
        }

        List<ScenePrint> prints = [];
        foreach (var print in stated)
        {
            if (FileHash.Of(
                print.Algorithm is SceneHashAlgorithm.Oshash ? FileHash.Oshash : FileHash.Phash, print.Hash)
                is { } hash)
            {
                prints.Add(new ScenePrint(print.ProviderSceneId, hash, print.DurationSeconds));
            }
        }

        return prints;
    }

    // In the order of the videos. A scene can match one video more than once.
    private async IAsyncEnumerable<(string Scene, HashedFile File)> MatchesAsync(
        MetadataSource source, IReadOnlyList<ScenePrint> prints, [EnumeratorCancellation] CancellationToken ct)
    {
        var byHash = prints.ToLookup(print => print.Hash);
        FileHash[] hashes = [.. byHash.Select(same => same.Key)];
        await foreach (var file in library.FilesWithoutSourceIdAsync(source, hashes, ct).ConfigureAwait(false))
        {
            foreach (var print in byHash[file.Hash])
            {
                if (print.Hash.Type == FileHash.Oshash || SameLength(print.Duration, file.Duration))
                {
                    yield return (print.Scene, file);
                }
            }
        }
    }

    private readonly record struct ScenePrint(string Scene, FileHash Hash, int? Duration);

    private static bool SameLength(int? stated, double seconds)
        => stated is > 0 && seconds > 0 && Math.Abs(seconds - stated.Value) <= SameLengthSeconds;
}
