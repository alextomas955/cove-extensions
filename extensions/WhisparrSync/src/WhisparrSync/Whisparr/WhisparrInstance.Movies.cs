using System.Text.Json.Nodes;
using WhisparrApi = Whisparr5.Net.Api;

namespace WhisparrSync.Whisparr;

/// <summary>
/// A movie to look for. <c>InstanceId</c> is the id this Whisparr gave its entry, or null where it is
/// not known.
/// </summary>
internal readonly record struct AskedMovie(string ForeignId, int? TmdbId = null, int? InstanceId = null)
{
    internal bool Names(WhisparrMovie movie)
        => movie.ForeignId.Equals(ForeignId, StringComparison.OrdinalIgnoreCase)
            || (TmdbId is { } tmdbId && movie.TmdbId == tmdbId);
}

/// <summary><c>TitleSlug</c> is what Whisparr's own page of the movie is addressed by. <c>FileSize</c> is
/// the size of the file that Whisparr uses, and not the sum that the entry states for all its files.</summary>
internal sealed record WhisparrHeldMovie(
    WhisparrMovie Movie, WhisparrHeldCard Card, string? QualityName, string? TitleSlug, long? FileSize);

internal sealed partial class WhisparrInstance
{
    private const string Movies = "a movie";

    /// <summary>
    /// Which of these movies Whisparr has. One without an entry in the answer is not in Whisparr.
    /// </summary>
    /// <remarks>
    /// A refresh in Whisparr can give a movie another foreign id. One that is not found by its foreign id is
    /// asked for by the id of its entry. That entry counts only where it names the movie, because a
    /// Whisparr that is installed again gives the same ids to other movies.
    /// </remarks>
    public async Task<WhisparrAnswer<IReadOnlyDictionary<AskedMovie, WhisparrHeldMovie>>> ReadMoviesAsync(
        IReadOnlyCollection<AskedMovie> asked, CancellationToken ct)
    {
        var found = new Dictionary<AskedMovie, WhisparrHeldMovie>();
        if (asked.Count == 0)
        {
            return new(WhisparrOutcome.Accepted, null, found);
        }

        List<string> foreignIds = [.. asked.Select(movie => movie.ForeignId).Distinct(StringComparer.Ordinal)];
        var listed = MoviesIn(await GeneratedReadAsync(
                (WhisparrApi.MovieApi api) => api.PostMovieListAsync(foreignIds, ct), ct, about: Movies)
            .ConfigureAwait(false));
        if (listed.Value is not { } byForeignId)
        {
            return new(listed.Outcome, listed.StatusCode, null);
        }

        Take(byForeignId);
        List<int> entries = [.. asked
            .Where(movie => !found.ContainsKey(movie))
            .Select(movie => movie.InstanceId)
            .OfType<int>()
            .Distinct()];
        if (entries.Count == 0)
        {
            return new(listed.Outcome, listed.StatusCode, found);
        }

        var read = MoviesIn(await GeneratedReadAsync(
                (WhisparrApi.MovieApi api) => api.PostMovieBulkAsync(entries, ct), ct, about: Movies)
            .ConfigureAwait(false));
        if (read.Value is not { } byEntry)
        {
            return new(read.Outcome, read.StatusCode, null);
        }

        Take(byEntry);
        return new(read.Outcome, read.StatusCode, found);

        void Take(IReadOnlyList<WhisparrHeldMovie> rows)
        {
            foreach (var movie in asked.Where(movie => !found.ContainsKey(movie)))
            {
                if (rows.FirstOrDefault(held => movie.Names(held.Movie)) is { } named)
                {
                    found.Add(movie, named);
                }
            }
        }
    }

    // Both routes answer for every item type.
    private WhisparrAnswer<IReadOnlyList<WhisparrHeldMovie>> MoviesIn(WhisparrAnswer<string> answered)
    {
        var read = answered.Read<IReadOnlyList<WhisparrHeldMovie>>(body =>
            WhisparrPayloadReader.ArrayIn(body) is { } rows
                ? [.. rows.OfType<JsonObject>().Select(HeldMovieIn).OfType<WhisparrHeldMovie>()]
                : null);
        if (read is { StatusCode: { } status, Value: null })
        {
            RequestLost(Movies)($"answered {status} with no list it could read");
        }

        return read;
    }

    private static WhisparrHeldMovie? HeldMovieIn(JsonObject row)
        => WhisparrPayloadReader.ItemTypeOf(row) is WhisparrItemType.Movie
            && WhisparrMovie.FromResource(row) is { } movie
                ? new WhisparrHeldMovie(
                    movie,
                    HeldCardProjector.CardOf(row),
                    SceneRowProjector.QualityNameIn(row["movieFile"] as JsonObject),
                    WhisparrPayloadReader.NonBlankText(row, "titleSlug"),
                    WhisparrPayloadReader.WholeNumber(row["movieFile"] as JsonObject ?? [], "size"))
                : null;
}
