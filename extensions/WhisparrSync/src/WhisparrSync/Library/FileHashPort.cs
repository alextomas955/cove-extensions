using System.Globalization;
using System.Runtime.CompilerServices;
using Cove.Core.Entities;
using Microsoft.EntityFrameworkCore;
using WhisparrSync.Contracts;
using WhisparrSync.Identity;

namespace WhisparrSync.Library;

/// <summary>
/// A hash of a video file, under the type name Cove stores it with. Compare only what
/// <see cref="Of"/> made.
/// </summary>
internal readonly record struct FileHash(string Type, string Value)
{
    internal const string Oshash = "oshash";

    internal const string Phash = "phash";

    // Both hashes are one 64-bit number in hexadecimal. A library that came from Stash can hold it
    // without its leading zeros, so it is compared without them. Null for zero, which names no
    // content: every empty or black file has it.
    internal static FileHash? Of(string type, string value)
        => value.Trim().TrimStart('0').ToLower(CultureInfo.InvariantCulture) is { Length: > 0 } number
            ? new FileHash(type, number)
            : null;

    internal IEnumerable<string> StoredSpellings => [Value, Value.PadLeft(16, '0')];
}

/// <summary><c>Title</c> is what Cove's own card shows. <c>Duration</c> is in seconds, and zero
/// where Cove does not know it.</summary>
internal sealed record HashedFile(FileHash Hash, int VideoId, string Title, double Duration);

internal sealed class FileHashPort(DbContext db)
{
    private static readonly string[] ReadTypes = [FileHash.Oshash, FileHash.Phash];

    // Bounds what is held at once: nothing bounds how many files share a hash.
    private const int VideosPerPage = 100;

    /// <summary>
    /// The files with one of <paramref name="hashes"/> whose video has no identifier from
    /// <paramref name="source"/>, in the order of their videos.
    /// </summary>
    public async IAsyncEnumerable<HashedFile> FilesWithoutSourceIdAsync(
        MetadataSource source,
        IReadOnlyCollection<FileHash> hashes,
        [EnumeratorCancellation] CancellationToken ct)
    {
        if (hashes.Count == 0)
        {
            yield break;
        }

        // One parameter for all of them, because a well-known scene has hundreds of hashes and a
        // statement takes a limited number of parameters.
        string[] spellings = [.. hashes.SelectMany(hash => hash.StoredSpellings).Distinct(StringComparer.Ordinal)];
        var matching = db.Set<FileFingerprint>()
            .AsNoTracking()
            .Where(row => ReadTypes.Contains(row.Type) && EF.Parameter(spellings).Contains(row.Value))
            .Join(
                db.Set<VideoFile>(),
                row => row.FileId,
                file => file.Id,
                (row, file) => new { row.Type, row.Value, file.VideoId, file.Basename, file.Duration })
            .Join(
                db.Set<Video>(),
                file => file.VideoId,
                video => video.Id,
                (file, video) => new { file.Type, file.Value, VideoId = video.Id, video.Title, file.Basename, file.Duration });
        var after = 0;
        int[] page;
        do
        {
            page = await matching
                .Where(file => file.VideoId > after)
                .Select(file => file.VideoId)
                .Distinct()
                .OrderBy(id => id)
                .Take(VideosPerPage)
                .ToArrayAsync(ct)
                .ConfigureAwait(false);
            if (page.Length == 0)
            {
                yield break;
            }

            after = page[^1];
            var identified = await IdentifiedAsync(source, page, ct).ConfigureAwait(false);
            int[] without = [.. page.Where(id => !identified.Contains(id))];
            var files = await matching
                .Where(file => EF.Parameter(without).Contains(file.VideoId))
                .OrderBy(file => file.VideoId)
                .ToListAsync(ct)
                .ConfigureAwait(false);
            foreach (var file in files)
            {
                if (FileHash.Of(file.Type, file.Value) is { } hash)
                {
                    yield return new HashedFile(
                        hash,
                        file.VideoId,
                        string.IsNullOrWhiteSpace(file.Title) ? file.Basename : file.Title,
                        file.Duration);
                }
            }
        }
        while (page.Length == VideosPerPage);
    }

    private async Task<HashSet<int>> IdentifiedAsync(MetadataSource source, int[] videoIds, CancellationToken ct)
    {
        var carried = await db.Set<VideoRemoteId>()
            .AsNoTracking()
            .Where(row => EF.Parameter(videoIds).Contains(row.VideoId))
            .Select(row => new { row.VideoId, row.Endpoint, row.RemoteId })
            .ToListAsync(ct)
            .ConfigureAwait(false);

        var namespaced = IdentityEndpoint.StandardFor(source);
        return carried
            .Where(row => IdentityEndpoint.Offers(row.Endpoint, row.RemoteId, namespaced))
            .Select(row => row.VideoId)
            .ToHashSet();
    }
}
