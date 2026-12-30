using System.Globalization;
using System.Text.Json.Nodes;
using static WhisparrSync.Whisparr.WhisparrPayloadReader;

namespace WhisparrSync.Whisparr;

/// <summary>
/// A feature movie as Whisparr describes it. Its id names no scene, so it is never passed on as a
/// scene's remote id.
/// </summary>
/// <param name="ForeignId">Whisparr's own spelling: "tpdbid:" and the ThePornDB code, or the TMDb
/// number.</param>
/// <param name="TmdbId">Whisparr can give a movie another foreign id later, and this one
/// stays.</param>
/// <param name="InstanceId">Whisparr's own id for the entry.</param>
/// <param name="StudioId">In the source Whisparr reads scenes from, as are the performers.</param>
/// <param name="NamesCredits">False where the ids of the studio and the performers were not
/// sent.</param>
internal sealed record WhisparrMovie(
    string ForeignId,
    int? TmdbId,
    int? InstanceId,
    string? Title,
    DateOnly? Date,
    string? Description,
    string? WebPage,
    string? StudioId,
    IReadOnlyList<string> PerformerIds,
    bool NamesCredits)
{
    private const string ThePornDbPrefix = "tpdbid:";

    // The webhook sends no foreign id, so it is composed as Whisparr composes it. It names the studio
    // and the performers without an id.
    internal static WhisparrMovie? FromDelivery(JsonObject movie)
    {
        var tmdbId = PositiveId(movie, "tmdbId");
        var foreignId = RemoteId(movie, "tpdbId") is { } code
            ? ThePornDbPrefix + code
            : tmdbId?.ToString(CultureInfo.InvariantCulture);
        return foreignId is null ? null : Of(movie, foreignId, tmdbId, namesCredits: false);
    }

    internal static WhisparrMovie? FromResource(JsonObject movie)
        => RemoteId(movie, "foreignId") is { } foreignId
            ? Of(movie, foreignId, PositiveId(movie, "tmdbId"), namesCredits: true)
            : null;

    private static WhisparrMovie Of(JsonObject movie, string foreignId, int? tmdbId, bool namesCredits)
        => new(
            foreignId,
            tmdbId,
            PositiveId(movie),
            NonBlankText(movie, "title"),
            DayIn(NonBlankText(movie, "releaseDate")),
            NonBlankText(movie, "overview"),
            NonBlankText(movie, "website") is { } page
                && Uri.TryCreate(page, UriKind.Absolute, out var address)
                && WhisparrTransport.IsAddressable(address)
                    ? page
                    : null,
            namesCredits ? RemoteId(movie, "studioForeignId") : null,
            namesCredits && movie["performerForeignIds"] is JsonArray performers
                ? [.. performers.OfType<JsonValue>()
                    .Select(id => id.ToString())
                    .Where(id => !string.IsNullOrWhiteSpace(id))
                    .Distinct(StringComparer.Ordinal)]
                : [],
            namesCredits);

    // The webhook sends a day, and the API an instant at the start of one.
    private static DateOnly? DayIn(string? date)
        => date is { Length: >= 10 }
            && DateOnly.TryParseExact(
                date.AsSpan(0, 10), "yyyy-MM-dd", CultureInfo.InvariantCulture, DateTimeStyles.None, out var day)
                ? day
                : null;
}
