using System.Text.Json.Nodes;
using Cove.Core.Entities;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;

namespace WhisparrSync.Tests.TestSupport;

internal sealed partial class WhisparrSyncHost
{
    /// <summary>
    /// Has Whisparr download a file of the movie and report it, and answers the video Cove has it on.
    /// </summary>
    public async Task<int> TakeMovieAsync(JsonObject movie, string below = "/film/kite.mp4")
    {
        await DeliverTakenAsync(DownloadsMovie(movie, below));
        return Assert.Single(await FilesAsync(), file => file.Path == LibraryFolder + below).VideoId!.Value;
    }

    /// <summary>As Whisparr's history says it. The answer is what its webhook would send.</summary>
    public JsonObject DownloadsMovie(JsonObject movie, string below = "/film/kite.mp4")
        => Whisparr.Downloads(
            movie["foreignId"]!.GetValue<string>(), WhisparrDouble.RootFolder + below, Services.GetRequiredService<TimeProvider>().GetUtcNow());

    /// <summary>As the user does in the Edit dialog, or Cove's own Identify.</summary>
    public async Task GiveSceneIdAsync(int video, string remoteId = ExampleLibrary.OwnedScene)
    {
        await using var db = NewContext();
        db.Add(new VideoRemoteId { VideoId = video, Endpoint = LibrarySeed.StashDb, RemoteId = remoteId });
        await db.SaveChangesAsync(Ct);
    }

    /// <summary>A video with what a movie can fill in.</summary>
    public async Task<Video> MovieVideoAsync(int id)
    {
        await using var db = NewContext();
        return await db.Set<Video>().AsNoTracking()
            .Include(video => video.RemoteIds)
            .Include(video => video.Urls)
            .Include(video => video.VideoPerformers)
            .SingleAsync(video => video.Id == id, Ct);
    }
}
