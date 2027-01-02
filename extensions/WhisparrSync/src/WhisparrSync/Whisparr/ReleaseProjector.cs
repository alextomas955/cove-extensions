using System.Text.Json.Nodes;
using Microsoft.AspNetCore.WebUtilities;
using static WhisparrSync.Whisparr.WhisparrPayloadReader;

namespace WhisparrSync.Whisparr;

/// <summary>What the releases of one scene are compared with.</summary>
internal sealed record SceneToFind(
    int SceneId,
    string? Title,
    DateOnly? ReleasedOn,
    string? Studio,
    IReadOnlyList<string> Performers,
    bool HasFile)
{
    public string? CoverUrl { get; init; }

    public int? Minutes { get; init; }

    public string? FileQuality { get; init; }

    public long? FileSize { get; init; }
}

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
    JsonArray LanguagesAsGiven)
{
    /// <summary>The page of the release at its indexer. Null where the address can hold the key of the
    /// user.</summary>
    public string? PageUrl { get; init; }

    /// <summary>When Whisparr downloaded this release for the scene before.</summary>
    public DateTimeOffset? DownloadedAt { get; init; }

    public bool DownloadFailed { get; init; }
}

internal static class ReleaseProjector
{
    // What the name of a query member that holds a key or a password has in it. Usenet indexers also name
    // the key "r".
    private static readonly string[] SecretNames = ["key", "pass", "token", "auth", "secret"];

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
            {
                CoverUrl = CatalogueSceneProjector.CoverIn(row["images"]),
                Minutes = PositiveId(row, "runtime"),
                FileQuality = SceneRowProjector.QualityNameIn(row["movieFile"] as JsonObject),
                FileSize = WholeNumber(row["movieFile"] as JsonObject, "size"),
            }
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
                    Alone(quality),
                    Alone(row["languages"] as JsonArray ?? []))
                {
                    PageUrl = PageIn(row),
                    DownloadedAt = Instant(row["history"] as JsonObject, "grabbed"),
                    DownloadFailed = Instant(row["history"] as JsonObject, "failed") is not null,
                }
                : null;

    // A node of an answer keeps the whole answer in memory, and so does its clone.
    private static T Alone<T>(T node)
        where T : JsonNode
        => (T)JsonNode.Parse(node.ToJsonString())!;

    private static string? PageIn(JsonObject row)
        => NonBlankText(row, "infoUrl") is { } page
            && page != Text(row, "downloadUrl")
            && Uri.TryCreate(page, UriKind.Absolute, out var address)
            && WhisparrTransport.IsAddressable(address)
            && address.UserInfo.Length == 0
            && !QueryHelpers.ParseQuery(address.Query).Keys.Any(IsSecret)
                ? address.AbsoluteUri
                : null;

    private static bool IsSecret(string name)
        => name is "r" || SecretNames.Any(part => name.Contains(part, StringComparison.OrdinalIgnoreCase));

    private static DateOnly? Day(JsonObject row, string member)
        => Instant(row, member) is { } instant ? DateOnly.FromDateTime(instant.UtcDateTime) : null;

    private static int? Count(JsonObject row, string member)
        => WholeNumber(row, member) is { } count and <= int.MaxValue ? (int)count : null;
}
