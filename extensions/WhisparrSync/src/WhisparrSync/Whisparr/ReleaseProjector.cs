using System.Text.Json.Nodes;
using static WhisparrSync.Whisparr.WhisparrPayloadReader;

namespace WhisparrSync.Whisparr;

/// <summary>What the releases of one scene are compared with.</summary>
internal sealed record SceneToFind(
    int SceneId,
    string? Title,
    DateOnly? ReleasedOn,
    string? Studio,
    IReadOnlyList<string> Performers,
    bool HasFile);

/// <summary>One release as an interactive search of Whisparr answers it.</summary>
/// <remarks>
/// Whisparr finds the release again by <c>Guid</c> and <c>IndexerId</c>. The guid can be a download address
/// with the key of the user in it, so neither leaves this extension. <c>MatchedSceneId</c> is Whisparr's own
/// id of the scene that it took the release for. <c>QualityAsGiven</c> and <c>LanguagesAsGiven</c> go back to
/// Whisparr with a download.
/// </remarks>
internal sealed record ReleaseOnInstance(
    string Guid,
    int IndexerId,
    string Title,
    string? Indexer,
    long? Size,
    DateTimeOffset? PublishedAt,
    string? Quality,
    int? Seeders,
    int? Leechers,
    bool FromUsenet,
    int? MatchedSceneId,
    IReadOnlyList<string> Rejections,
    JsonObject QualityAsGiven,
    JsonArray LanguagesAsGiven);

internal static class ReleaseProjector
{
    // Empty where Whisparr has no such scene, and null where the answer is no list.
    internal static IReadOnlyList<SceneToFind>? ScenesIn(string body)
        => ArrayIn(body) is { } rows
            ? [.. rows.OfType<JsonObject>().Select(Scene).OfType<SceneToFind>()]
            : null;

    private static SceneToFind? Scene(JsonObject row)
        => PositiveId(row) is { } id
            ? new SceneToFind(
                id,
                NonBlankText(row, "title"),
                Day(row, "releaseDate"),
                NonBlankText(row, "studioTitle"),
                Strings(row["performerNames"]),
                Flag(row, "hasFile") is true)
            : null;

    // Null where the answer is no list. A row that Whisparr could not be asked for again is left out.
    internal static IReadOnlyList<ReleaseOnInstance>? ListIn(string body)
        => ArrayIn(body) is { } rows
            ? [.. rows.OfType<JsonObject>().Select(Release).OfType<ReleaseOnInstance>()]
            : null;

    private static ReleaseOnInstance? Release(JsonObject row)
        => NonBlankText(row, "guid") is { } guid
            && PositiveId(row, "indexerId") is { } indexerId
            && NonBlankText(row, "title") is { } title
            && row["quality"] is JsonObject quality
                ? new ReleaseOnInstance(
                    guid,
                    indexerId,
                    title,
                    NonBlankText(row, "indexer"),
                    WholeNumber(row, "size"),
                    Instant(row, "publishDate"),
                    NonBlankText(quality["quality"] as JsonObject, "name"),
                    Count(row, "seeders"),
                    Count(row, "leechers"),
                    Text(row, "protocol") is "usenet",
                    PositiveId(row, "mappedMovieId"),
                    Strings(row["rejections"]),
                    quality,
                    row["languages"] as JsonArray ?? [])
                : null;

    private static DateOnly? Day(JsonObject row, string member)
        => Instant(row, member) is { } instant ? DateOnly.FromDateTime(instant.UtcDateTime) : null;

    private static int? Count(JsonObject row, string member)
        => WholeNumber(row, member) is { } count and <= int.MaxValue ? (int)count : null;
}
