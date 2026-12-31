using Cove.Core.Entities;
using Microsoft.EntityFrameworkCore;
using WhisparrSync.Deleting;
using WhisparrSync.Library;
using WhisparrSync.Linking;
using WhisparrSync.Paths;
using WhisparrSync.Scene;
using WhisparrSync.Whisparr;

namespace WhisparrSync.ChangedIds;

/// <summary>
/// Has Whisparr use the file of a downloaded movie where it is now, after it was renamed or moved in Cove.
/// </summary>
/// <remarks>
/// Whisparr takes every video in the folder of a movie for that movie, and deletes the whole folder with it. So
/// a movie only goes to a folder that holds no other video.
/// </remarks>
internal sealed class MovedMovies(
    DbContext db, DownloadedMoviePort movies, DownloadedScenePort downloads, ScenePlaces places, SceneGiving giving)
{
    internal async Task<SceneLeft> MoveEachAsync(LinkPass pass, CancellationToken ct)
    {
        var end = SceneLeft.Done;
        var last = string.Empty;
        while (await movies.MovedAfterAsync(last, ct).ConfigureAwait(false) is { } key)
        {
            pass.Whisparr.Unanswered.ThrowIfStopped();
            var left = await MoveAsync(pass, key, ct).ConfigureAwait(false);
            end = left > end ? left : end;
            last = key;
        }

        return end;
    }

    private async Task<SceneLeft> MoveAsync(LinkPass pass, string key, CancellationToken ct)
    {
        if (await movies.VideoOfAsync(key, ct).ConfigureAwait(false) is not { } video)
        {
            return SceneLeft.Done;
        }

        var files = await db.Set<VideoFile>()
            .Where(file => file.VideoId == video)
            .OrderByDescending(file => file.Id)
            .Select(file => new { file.Path, file.Size })
            .ToListAsync(ct)
            .ConfigureAwait(false);
        if (await movies.ReadHeldAsync([key], pass.Whisparr, ct).ConfigureAwait(false) is not { } read)
        {
            return NotConfirmed(pass);
        }

        // A video can have files that are not the movie, for example after a merge with the video of a scene. So
        // Whisparr's file is found by its size, which a rename and a copy to another drive keep. A movie in
        // several files is left alone, because Whisparr states the size of all of them together.
        var held = read.GetValueOrDefault(key);
        var own = files.Find(file => file.Size == held?.SizeOnDisk)
            ?? (files.Count == 1 && held?.Card.HasFile is false ? files[0] : null);
        var end = held is null || own is null
            ? SceneLeft.Done
            : await GiveAsync(pass, key, held, new LibrarySceneFile(own.Path, video), ct).ConfigureAwait(false);
        if (end is SceneLeft.Done)
        {
            await downloads.ToldAsync(video, [.. files.Select(file => file.Path)], ct).ConfigureAwait(false);
        }

        return end;
    }

    private async Task<SceneLeft> GiveAsync(
        LinkPass pass, string key, WhisparrHeldMovie held, LibrarySceneFile file, CancellationToken ct)
    {
        var place = await places.PlaceAsync(pass, [file], ct).ConfigureAwait(false);
        pass.Tally.Add(place.Why);
        if (place.Unread is not null)
        {
            return SceneLeft.Unanswered;
        }

        // The drive of the file can be away.
        if (place.Why.FilesNotOnDisk > 0)
        {
            return SceneLeft.Later;
        }

        var card = held.Card;
        if (card.InstanceId is { } entityId
            && place.Files is [var placed]
            && (PathText.IsSame(card.Path, placed.Folder)
                || !await HoldsAnotherVideoAsync(file, ct).ConfigureAwait(false)))
        {
            var given = await giving
                .GiveAsync(
                    pass, key, new GivenTo(entityId, card.Path, card.FileName, card.HasFile is not false), [placed], ct)
                .ConfigureAwait(false);
            if (given.IsTaken)
            {
                pass.Tally.Add(given.Counted);
                return SceneLeft.Done;
            }

            if (given.End is GivenEnd.NotCompared || given.Answer is { NotAnswered: true })
            {
                return NotConfirmed(pass);
            }
        }

        var movie = new SceneVerbTarget(pass.Whisparr, held.Movie.ForeignId) { ItemType = WhisparrItemType.Movie };
        return await MovedScenes
            .UnmonitorAsync(pass, movie, new LinkRun { MoviesOutOfReach = 1 }, ct).ConfigureAwait(false)
            is var left and not SceneLeft.Unanswered ? left : NotConfirmed(pass);
    }

    private Task<bool> HoldsAnotherVideoAsync(LibrarySceneFile file, CancellationToken ct)
    {
        string[] folders = [PathText.FolderOf(file.Path)!];
        return db.Set<VideoFile>()
            .Where(StoredPath.IsUnder(folders[0], folders))
            .AnyAsync(other => other.VideoId != file.VideoId, ct);
    }

    private static SceneLeft NotConfirmed(LinkPass pass)
    {
        pass.Tally.Add(new LinkRun { MoviesNotConfirmed = 1 });
        return SceneLeft.Unanswered;
    }
}
