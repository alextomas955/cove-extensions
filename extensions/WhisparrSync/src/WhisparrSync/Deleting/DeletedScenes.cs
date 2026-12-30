using WhisparrSync.Connection;
using WhisparrSync.Contracts;
using WhisparrSync.Linking;
using WhisparrSync.Options;
using WhisparrSync.Scene;
using WhisparrSync.Whisparr;

namespace WhisparrSync.Deleting;

/// <summary>
/// Tells Whisparr about the scenes whose files were deleted, as the user's setting says. A movie is told
/// of in the same way, under its <see cref="MovieKey"/>. Held for one run.
/// </summary>
internal sealed class DeletedScenes(
    WhisparrTarget target, DownloadedMoviePort movies, DeletedFileBehavior behavior, LinkTally tally)
{
    // What Whisparr has of the ones last asked about. Null once a request got no answer: nothing
    // more is asked in this run, and the links stay for the next one.
    private Dictionary<string, HeldItem>? _held = new(StringComparer.Ordinal);

    // ForeignId is what Whisparr calls the item now.
    private sealed record HeldItem(string ForeignId, WhisparrItemType Type, WhisparrHeldCard Card);

    /// <param name="ids">Scene ids and movie keys.</param>
    /// <param name="ct">Cancels the reading.</param>
    internal async Task ReadAsync(IReadOnlyList<string> ids, CancellationToken ct)
    {
        if (behavior is DeletedFileBehavior.KeepMonitored || _held is null)
        {
            return;
        }

        var scenes = await SceneReader
            .ReadHeldAsync([.. ids.Where(id => !MovieKey.Is(id))], target, ct).ConfigureAwait(false);
        _held = scenes?.ToDictionary(
            scene => scene.Key,
            scene => new HeldItem(scene.Key, WhisparrItemType.Scene, scene.Value),
            StringComparer.Ordinal);
        if (_held is null || await movies.ReadAsync([.. ids.Where(MovieKey.Is)], ct).ConfigureAwait(false)
            is not [_, ..] stored)
        {
            return;
        }

        var read = target.CountedWhereRead(
            await target.Instance
                .ReadMoviesAsync([.. stored.Select(movie => movie.AskedOf(target.Binding))], ct)
                .ConfigureAwait(false));
        if (read.Value is not { } found)
        {
            _held = null;
            return;
        }

        foreach (var movie in stored)
        {
            if (found.GetValueOrDefault(movie.AskedOf(target.Binding)) is { } held)
            {
                _held.Add(movie.Key, new HeldItem(held.Movie.ForeignId, WhisparrItemType.Movie, held.Card));
            }
        }
    }

    /// <summary>
    /// Null where Whisparr has no file for the scene, was not read, or is not to be told.
    /// </summary>
    internal string? FileInWhisparr(string id) => _held?.GetValueOrDefault(id)?.Card.FilePath;

    /// <summary>
    /// Whether the links of the scene may go: Whisparr took the change, needs none, or is not to be
    /// told.
    /// </summary>
    internal async Task<bool> TellAsync(string id, CancellationToken ct)
    {
        if (behavior is DeletedFileBehavior.KeepMonitored)
        {
            return true;
        }

        if (_held is null)
        {
            return false;
        }

        if (_held.GetValueOrDefault(id) is not { } held)
        {
            return true;
        }

        var scene = new SceneVerbTarget(target, held.ForeignId) { ItemType = held.Type };
        var excludes = behavior is DeletedFileBehavior.Exclude;
        var told = (excludes
            ? await scene.ExcludeAsync(title: null, ct).ConfigureAwait(false)
            : (await scene.UnmonitorAsync(ct).ConfigureAwait(false)).Refusal).Kind;
        if (told is RefusalKind.None)
        {
            tally.Add((excludes, held.Type) switch
            {
                (true, WhisparrItemType.Movie) => new LinkRun { MoviesExcluded = 1 },
                (false, WhisparrItemType.Movie) => new LinkRun { MoviesUnmonitored = 1 },
                (true, _) => new LinkRun { ScenesExcluded = 1 },
                (false, _) => new LinkRun { ScenesUnmonitored = 1 },
            });
        }
        else if (told is RefusalKind.DidNotReachWhisparr)
        {
            _held = null;
        }

        return told is RefusalKind.None or RefusalKind.SceneIsAlreadyInThatState
            or RefusalKind.SceneIsAlreadyExcluded;
    }
}
