using System.Linq.Expressions;
using Cove.Core.Entities;
using Cove.Extensions.Shared;
using Cove.Plugins;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using WhisparrSync.Deleting;

namespace WhisparrSync.Research;

/// <summary>
/// One downloaded file that waits for its link or for Cove's Research. Stored, because the scan before
/// the Research can be waiting or running when Cove stops, and Cove forgets a scan then.
/// </summary>
internal sealed class FileToResearchEntity
{
    /// <summary>Cove's row of the file, which a rename keeps. The primary key.</summary>
    public int FileId { get; set; }

    /// <summary>
    /// The scene that Whisparr has under the library's own file name. Null once the file is linked, and
    /// where no link is needed.
    /// </summary>
    public string? SceneToLink { get; set; }
}

internal static class FileToResearchSchema
{
    public const string TableName = "whisparrsync_files_to_research";

    /// <summary>
    /// Cove records a migration by name and skips a name it has applied. A schema change is a new
    /// migration with a new name.
    /// </summary>
    public const string Migration007Name = "007_create_whisparrsync_files_to_research";

    /// <summary>The same string runs on Postgres and on the database the tests use.</summary>
    public const string Migration007UpSql =
        """
        CREATE TABLE IF NOT EXISTS whisparrsync_files_to_research (
            file_id       INTEGER NOT NULL,
            scene_to_link TEXT,
            PRIMARY KEY (file_id)
        );
        """;
}

internal sealed record FileToResearch(
    int FileId, int VideoId, string? SceneToLink, bool HasTags, bool HasPerformers, bool IsMovie);

/// <summary>
/// The downloads that wait for their link or for Cove's Research. A row goes when the Research of its
/// file is started and the file waits for no link, so the table holds only what is not finished.
/// </summary>
/// <remarks>Each call has a scope of its own, because those that wait for a batch outlive a request.</remarks>
internal sealed class FilesToResearch(IExtensionServiceScopeFactory scopes)
{
    public Task NoteAsync(int fileId, string? sceneToLink, CancellationToken ct)
        => InLibraryAsync(async db =>
        {
            var rows = db.Set<FileToResearchEntity>();
            if (await rows.FindAsync([fileId], ct).ConfigureAwait(false) is { } row)
            {
                row.SceneToLink = sceneToLink;
            }
            else
            {
                rows.Add(new FileToResearchEntity { FileId = fileId, SceneToLink = sceneToLink });
            }

            return await db.SaveChangesAsync(ct).ConfigureAwait(false);
        });

    /// <summary>Those of the files that wait and belong to a video.</summary>
    public Task<List<FileToResearch>> ReadAsync(IReadOnlyCollection<int> fileIds, CancellationToken ct)
        => InLibraryAsync(db => WithAVideo(db, row => fileIds.Contains(row.FileId)).ToListAsync(ct));

    /// <summary>The next files after <paramref name="after"/>, by row.</summary>
    public Task<List<FileToResearch>> NextAsync(int after, int atMost, CancellationToken ct)
        => InLibraryAsync(db => WithAVideo(db, row => row.FileId > after).Take(atMost).ToListAsync(ct));

    public Task ForgetAsync(IReadOnlyCollection<int> fileIds, CancellationToken ct)
        => InLibraryAsync(db => db.Set<FileToResearchEntity>()
            .Where(row => fileIds.Contains(row.FileId))
            .ExecuteDeleteAsync(ct));

    /// <summary>Forgets the files that Cove or their video has no more.</summary>
    public Task ForgetGoneAsync(CancellationToken ct)
        => InLibraryAsync(db => db.Set<FileToResearchEntity>()
            .Where(row => !db.Set<VideoFile>().Any(file => file.Id == row.FileId && file.VideoId != null))
            .ExecuteDeleteAsync(ct));

    private static IQueryable<FileToResearch> WithAVideo(
        DbContext db, Expression<Func<FileToResearchEntity, bool>> which)
    {
        var movies = new DownloadedMoviePort(db).VideoIds;
        return from row in db.Set<FileToResearchEntity>().Where(which)
               join file in db.Set<VideoFile>() on row.FileId equals file.Id
               where file.VideoId != null
               orderby row.FileId
               select new FileToResearch(
                   file.Id,
                   file.VideoId!.Value,
                   row.SceneToLink,
                   file.Video!.VideoTags.Any(),
                   file.Video.VideoPerformers.Any(),
                   movies.Any(movie => movie == file.VideoId));
    }

    private Task<T> InLibraryAsync<T>(Func<DbContext, Task<T>> work)
        => RunAsSystem.RunInSystemScopeAsync(scopes, services => work(services.GetRequiredService<DbContext>()));
}
