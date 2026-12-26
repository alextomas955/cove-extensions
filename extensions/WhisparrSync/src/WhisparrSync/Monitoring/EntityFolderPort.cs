using System.Diagnostics.CodeAnalysis;
using System.Linq.Expressions;
using Cove.Core.Entities;
using Microsoft.EntityFrameworkCore;
using WhisparrSync.Contracts;
using WhisparrSync.Import;

namespace WhisparrSync.Monitoring;

/// <summary>How many of one entity's or one video's own files sit under a library root.</summary>
/// <remarks>
/// Answered as counts by the database, never as a collection: a library reaches millions of files,
/// so a materialized answer would grow with the library.
/// </remarks>
// Binds the base DbContext because this extension compiles against the host's entity assembly but
// not against the assembly its context lives in, and the host registers that context resolvable as
// the base type.
internal sealed class EntityFolderPort(DbContext db)
{
    /// <summary>
    /// How many files the <paramref name="kind"/> entity <paramref name="coveId"/> names holds under
    /// <paramref name="coveRoot"/>.
    /// </summary>
    /// <remarks>
    /// One scalar, answered by the database, so the cost does not grow with the number of files under
    /// the root. The root's trailing separator is part of the prefix, so a sibling directory whose
    /// name begins with the root's own name is not under it. An id below one answers zero.
    /// <paramref name="ignoreCase"/> is for a folder the instance spelled: a root folder is kept as
    /// it was typed, which can differ in case from the name the library read off the disk.
    /// </remarks>
    /// <exception cref="ArgumentOutOfRangeException">
    /// <paramref name="kind"/> is not a kind this product expresses.
    /// </exception>
    /// <exception cref="ArgumentException"><paramref name="coveRoot"/> is blank.</exception>
    public async Task<int> FilesUnderAsync(
        WhisparrEntityKind kind, int coveId, string coveRoot, bool ignoreCase, CancellationToken ct)
    {
        var files = FilesOf(kind, coveId);
        ArgumentException.ThrowIfNullOrWhiteSpace(coveRoot);
        if (coveId < 1)
        {
            return 0;
        }

        return await files
            .AsNoTracking()
            .Where(IsUnder(coveRoot, ignoreCase))
            .CountAsync(ct)
            .ConfigureAwait(false);
    }

    /// <summary>
    /// How many files the video <paramref name="videoId"/> names holds under
    /// <paramref name="coveRoot"/>.
    /// </summary>
    /// <remarks>
    /// The same scalar read, narrowed to one video. A caller adding a single scene has no owning
    /// entity in hand, and a studio split across roots would place the scene where most of the
    /// studio's other files sit rather than where this scene's file sits. An id below one answers
    /// zero.
    /// </remarks>
    /// <exception cref="ArgumentException"><paramref name="coveRoot"/> is blank.</exception>
    public async Task<int> VideoFilesUnderAsync(
        int videoId, string coveRoot, bool ignoreCase, CancellationToken ct)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(coveRoot);
        if (videoId < 1)
        {
            return 0;
        }

        return await db.Set<VideoFile>()
            .AsNoTracking()
            .Where(file => file.VideoId == videoId)
            .Where(IsUnder(coveRoot, ignoreCase))
            .CountAsync(ct)
            .ConfigureAwait(false);
    }

    // The database folds both sides, because its upper() can leave letters outside ASCII as they are,
    // where .NET changes them. EF.Parameter keeps EF from folding the prefix in .NET.
    [SuppressMessage("Globalization", "CA1304:Specify CultureInfo",
        Justification = "Translated to the provider's upper(), never run by the CLR.")]
    [SuppressMessage("Globalization", "CA1311:Specify a culture",
        Justification = "Translated to the provider's upper(), never run by the CLR.")]
    [SuppressMessage("Performance", "CA1862:Use the 'StringComparison' method overloads",
        Justification = "No provider translates the StringComparison overloads.")]
    private static Expression<Func<VideoFile, bool>> IsUnder(string coveRoot, bool ignoreCase)
    {
        // Stored paths are the forward-slash form, so a root configured with the other separator
        // matches nothing without this.
        var prefix = PathCandidateGuard.PrefixOf(coveRoot);

        return ignoreCase
            ? file => file.Path.ToUpper().StartsWith(EF.Parameter(prefix).ToUpper())
            : file => file.Path.StartsWith(prefix);
    }

    // A studio's videos are reached through the column they carry; a performer's through the join
    // table, which holds no studio row. Neither query reaches the other's entity.
    internal static IQueryable<int> VideoIdsOf(DbContext db, WhisparrEntityKind kind, int coveId)
        => kind switch
        {
            WhisparrEntityKind.Studio => db.Set<Video>()
                .Where(video => video.StudioId == coveId)
                .Select(video => video.Id),
            WhisparrEntityKind.Performer => db.Set<VideoPerformer>()
                .Where(linked => linked.PerformerId == coveId)
                .Select(linked => linked.VideoId),
            _ => throw new ArgumentOutOfRangeException(
                nameof(kind), kind, "This is not an entity kind this product expresses."),
        };

    private IQueryable<VideoFile> FilesOf(WhisparrEntityKind kind, int coveId)
    {
        var videos = VideoIdsOf(db, kind, coveId);
        return db.Set<VideoFile>().Where(file => videos.Any(id => id == file.VideoId));
    }
}
