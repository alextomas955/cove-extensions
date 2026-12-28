using System.Globalization;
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

    /// <summary>
    /// The files with one of <paramref name="hashes"/> whose video has no identifier from
    /// <paramref name="source"/>.
    /// </summary>
    public async Task<IReadOnlyList<HashedFile>> FilesWithoutSourceIdAsync(
        MetadataSource source, IReadOnlyCollection<FileHash> hashes, CancellationToken ct)
    {
        if (hashes.Count == 0)
        {
            return [];
        }

        // One parameter for all of them, because a well-known scene has hundreds of hashes and a
        // statement takes a limited number of parameters.
        string[] spellings = [.. hashes.SelectMany(hash => hash.StoredSpellings).Distinct(StringComparer.Ordinal)];
        var found = await db.Set<FileFingerprint>()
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
                (file, video) => new { file.Type, file.Value, VideoId = video.Id, video.Title, file.Basename, file.Duration })
            .OrderBy(file => file.VideoId)
            .ToListAsync(ct)
            .ConfigureAwait(false);
        if (found.Count == 0)
        {
            return [];
        }

        int[] videoIds = [.. found.Select(file => file.VideoId).Distinct()];
        var carried = await db.Set<VideoRemoteId>()
            .AsNoTracking()
            .Where(row => EF.Parameter(videoIds).Contains(row.VideoId))
            .Select(row => new { row.VideoId, row.Endpoint, row.RemoteId })
            .ToListAsync(ct)
            .ConfigureAwait(false);

        var namespaced = IdentityEndpoint.StandardFor(source);
        var identified = carried
            .Where(row => IdentityEndpoint.Offers(row.Endpoint, row.RemoteId, namespaced))
            .Select(row => row.VideoId)
            .ToHashSet();

        List<HashedFile> files = [];
        foreach (var file in found)
        {
            if (!identified.Contains(file.VideoId) && FileHash.Of(file.Type, file.Value) is { } hash)
            {
                files.Add(new HashedFile(
                    hash,
                    file.VideoId,
                    string.IsNullOrWhiteSpace(file.Title) ? file.Basename : file.Title,
                    file.Duration));
            }
        }

        return files;
    }
}
