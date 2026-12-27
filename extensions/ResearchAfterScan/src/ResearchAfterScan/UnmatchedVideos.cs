using Cove.Core.Entities;
using Microsoft.EntityFrameworkCore;

namespace ResearchAfterScan;

internal static class UnmatchedVideos
{
    /// <summary>The videos a run takes.</summary>
    /// <remarks>
    /// A clip has no file of its own. A stored result other than a failure waits for a person, and asking
    /// the servers again would give the same answer.
    /// </remarks>
    public static IQueryable<Video> In(DbContext db)
        => db.Set<Video>().AsNoTracking().Where(video =>
            video.ParentVideoId == null
            && !video.Organized
            && video.Files.Any()
            && !video.RemoteIds.Any()
            && !db.Set<VideoMatchResult>().Any(result =>
                result.VideoId == video.Id && result.Outcome != VideoMatchOutcomes.Failed));
}
