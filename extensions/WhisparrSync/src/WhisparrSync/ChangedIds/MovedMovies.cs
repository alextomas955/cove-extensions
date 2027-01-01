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
/// Whisparr takes every video in the folder of a movie for that movie, and deletes the whole folder with it. So a
/// movie only goes to a folder that has the name of its folder in Whisparr. Any other folder, such as one for a
/// studio, can get other videos later.
/// </remarks>
internal sealed class MovedMovies(
    DbContext db,
    DownloadedMoviePort movies,
    DownloadedScenePort downloads,
    ScenePlaces places,
    SceneGiving giving)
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

    /// <summary>
    /// Whether <see cref="CanLoseItsFileAsync"/> is true of a movie that Whisparr is still to be told of.
    /// </summary>
    internal async Task<bool> CanOneLoseItsFileAsync(LinkPass pass, CancellationToken ct)
    {
        var last = string.Empty;
        while (await movies.MovedAfterAsync(last, ct).ConfigureAwait(false) is { } key)
        {
            if (await CanLoseItsFileAsync(pass, key, ct).ConfigureAwait(false))
            {
                return true;
            }

            last = key;
        }

        return false;
    }

    /// <summary>Whether Whisparr drops the file of the movie once it reads the folder of that movie.</summary>
    /// <remarks>True also where Whisparr gave no answer.</remarks>
    internal async Task<bool> CanLoseItsFileAsync(LinkPass pass, string key, CancellationToken ct)
    {
        if (await movies.ReadHeldAsync([key], pass.Whisparr, ct).ConfigureAwait(false) is not { } read)
        {
            return true;
        }

        if (read.GetValueOrDefault(key) is not { Card: { HasFile: not false } card })
        {
            return false;
        }

        // Whisparr can have imported the file since it was told, and only the next run finds that out.
        if (await movies.VideoOfAsync(key, ct).ConfigureAwait(false) is not { } video)
        {
            return true;
        }

        var files = await FilesOfAsync(video, ct).ConfigureAwait(false);
        var place = await places
            .PlaceAsync(pass, [.. files.Select(file => new LibrarySceneFile(file.Path, video))], ct)
            .ConfigureAwait(false);
        return !SceneGiving.IsOneRecorded(place.Files, card);
    }

    private Task<List<MovieFile>> FilesOfAsync(int video, CancellationToken ct)
        => db.Set<VideoFile>()
            .Where(file => file.VideoId == video)
            .OrderByDescending(file => file.Id)
            .Select(file => new MovieFile(file.Path, file.Size))
            .ToListAsync(ct);

    private async Task<SceneLeft> MoveAsync(LinkPass pass, string key, CancellationToken ct)
    {
        if (await movies.VideoOfAsync(key, ct).ConfigureAwait(false) is not { } video)
        {
            return SceneLeft.Done;
        }

        var files = await FilesOfAsync(video, ct).ConfigureAwait(false);
        string[] onDisk = [.. files.Select(file => file.Path).Where(MovedScenes.IsOnDisk)];
        if (await movies.ReadHeldAsync([key], pass.Whisparr, ct).ConfigureAwait(false) is not { } read)
        {
            return NotConfirmed(pass);
        }

        var end = SceneLeft.Done;
        if (read.GetValueOrDefault(key) is { } held)
        {
            // Renamer can move the file during this run, and a later run then finds it.
            end = await GiveAsync(pass, key, held, video, files, ct).ConfigureAwait(false)
                ?? (onDisk.All(MovedScenes.IsOnDisk)
                    ? await GiveUpAsync(pass, key, held, files, ct).ConfigureAwait(false)
                    : SceneLeft.Later);
        }

        if (end is SceneLeft.Done)
        {
            await downloads.ToldAsync(video, [.. files.Select(file => file.Path)], ct, key).ConfigureAwait(false);
        }

        return end;
    }

    // Null where Whisparr can use no file of the movie. A video can have files that are not the movie, for example
    // after a merge with the video of a scene. Only the size of the file that Whisparr uses
    // tells them apart.
    private async Task<SceneLeft?> GiveAsync(
        LinkPass pass,
        string key,
        WhisparrHeldMovie held,
        int video,
        IReadOnlyList<MovieFile> files,
        CancellationToken ct)
    {
        var card = held.Card;
        if (files.Count > 1 && card.HasFile is false)
        {
            // Nothing tells which of them is the movie. An import that has not ended still can.
            return SceneLeft.Later;
        }

        LibrarySceneFile[] own = [.. files
            .Where(file => (files.Count == 1 || file.Size == held.FileSize)
                && IsInAFolderNamedAs(card.Path, file.Path))
            .Select(file => new LibrarySceneFile(file.Path, video))];
        if (own.Length == 0 || card.InstanceId is not { } entityId)
        {
            return null;
        }

        var place = await places.PlaceAsync(pass, own, ct).ConfigureAwait(false);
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

        if (place.Files.Count == 0 || IsOldNameTakenInNewFolder(card, place.Files))
        {
            return null;
        }

        // Without the name that Whisparr has, so that the movie does not get that empty folder.
        var given = await giving
            .GiveAsync(
                pass,
                key,
                new GivenTo(entityId, card.Path, FileName: null, card.HasFile is not false),
                place.Files,
                ct)
            .ConfigureAwait(false);
        if (given.IsTaken)
        {
            pass.Tally.Add(given.Counted);

            // The next run finds out how an import ended.
            return given.End is GivenEnd.Attached ? SceneLeft.Later : SceneLeft.Done;
        }

        return given.End is GivenEnd.NotCompared || given.Answer is { NotAnswered: true } ? NotConfirmed(pass) : null;
    }

    // Whisparr downloads a monitored movie again once it finds that its file is gone.
    private async Task<SceneLeft> GiveUpAsync(
        LinkPass pass, string key, WhisparrHeldMovie held, IReadOnlyList<MovieFile> files, CancellationToken ct)
    {
        if (!files.Any(file => file.Size == held.FileSize)
            && await HasAFileAsync(pass, key, held, ct).ConfigureAwait(false) is not false and var has)
        {
            return has is true ? SceneLeft.Done : NotConfirmed(pass);
        }

        var movie = new SceneVerbTarget(pass.Whisparr, held.Movie.ForeignId) { ItemType = WhisparrItemType.Movie };
        return await MovedScenes
            .UnmonitorAsync(pass, movie, new LinkRun { MoviesOutOfReach = 1 }, ct).ConfigureAwait(false)
            is var left and not SceneLeft.Unanswered ? left : NotConfirmed(pass);
    }

    // Whisparr goes on naming a file that is gone until it reads the folder again. Null where it gave no answer.
    private async Task<bool?> HasAFileAsync(
        LinkPass pass, string key, WhisparrHeldMovie held, CancellationToken ct)
    {
        if (held.Card is not { InstanceId: { } entityId, HasFile: not false })
        {
            return false;
        }

        var instance = pass.Whisparr.Instance;
        if (pass.Whisparr.Counted(await instance.RescanSceneAsync(entityId, ct).ConfigureAwait(false))
                .Value is not { } commandId
            || (await instance.IsCommandPendingAsync(commandId, ct).ConfigureAwait(false)).Value is not false
            || await movies.ReadHeldAsync([key], pass.Whisparr, ct).ConfigureAwait(false) is not { } read)
        {
            return null;
        }

        return read.GetValueOrDefault(key)?.Card.HasFile is not false;
    }

    // Whisparr would take the other file for the movie, and delete it for a better one. A scene first gets an empty
    // folder there, but the folder of a movie is known by its name. Some disks answer for the movie's own file
    // where only the letter case of its name changed.
    private static bool IsOldNameTakenInNewFolder(WhisparrHeldCard card, IReadOnlyList<PlacedFile> files)
        => !files.Any(file => PathText.IsSame(file.Folder, card.Path)
                || (PathText.IsSame(file.Folder, files[0].Folder)
                    && string.Equals(file.Name, card.FileName, StringComparison.OrdinalIgnoreCase)))
            && SceneGiving.IsNameOfAnotherFile(files, files[0], card.FileName);

    private static bool IsInAFolderNamedAs(string? folder, string path)
        => folder is not null
            && PathText.FolderOf(path) is { } own
            && PathText.IsSame(PathText.LeafOf(folder), PathText.LeafOf(own));

    private static SceneLeft NotConfirmed(LinkPass pass)
    {
        pass.Tally.Add(new LinkRun { MoviesNotConfirmed = 1 });
        return SceneLeft.Unanswered;
    }

    private sealed record MovieFile(string Path, long Size);
}
