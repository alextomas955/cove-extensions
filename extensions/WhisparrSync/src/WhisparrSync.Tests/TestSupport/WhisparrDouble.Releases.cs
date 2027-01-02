using System.Net;
using System.Text.Json.Nodes;

namespace WhisparrSync.Tests.TestSupport;

internal sealed partial class WhisparrDouble
{
    // What the last searches found, which a download has to name.
    private readonly Dictionary<(int Indexer, string Guid), JsonObject> _foundReleases = [];

    /// <summary>What the indexers offer, whichever scene is searched for.</summary>
    public List<JsonObject> Releases { get; } = [];

    /// <summary>Every release given to the download client, with the scene it was given for.</summary>
    public List<(string Title, int SceneId)> Downloaded { get; } = [];

    /// <summary>Whisparr forgets what it found after half an hour.</summary>
    public void ForgetsItsReleases() => _foundReleases.Clear();

    public JsonObject Offers(string title, int? matches = null, params string[] refusedFor)
    {
        var release = new JsonObject
        {
            ["guid"] = $"https://indexer.example/download/{Releases.Count + 1}?apikey={IndexerKey}",
            ["quality"] = new JsonObject
            {
                ["quality"] = new JsonObject
                {
                    ["id"] = 3,
                    ["name"] = "WEBDL-1080p",
                    ["source"] = "webdl",
                    ["resolution"] = 1080,
                    ["modifier"] = "none",
                },
                ["revision"] = new JsonObject { ["version"] = 1, ["real"] = 0, ["isRepack"] = false },
            },
            ["size"] = 1_500_000_000,
            ["indexerId"] = 7,
            ["indexer"] = "Example indexer",
            ["title"] = title,
            ["languages"] = new JsonArray(new JsonObject { ["id"] = 1, ["name"] = "English" }),
            ["approved"] = refusedFor.Length == 0,
            ["rejected"] = refusedFor.Length > 0,
            ["rejections"] = new JsonArray([.. refusedFor.Select(reason => (JsonNode)reason)]),
            ["publishDate"] = "2024-03-13T08:00:00Z",
            ["downloadUrl"] = $"https://indexer.example/download/{Releases.Count + 1}?apikey={IndexerKey}",
            ["downloadAllowed"] = matches is not null,
            ["seeders"] = 12,
            ["leechers"] = 3,
            ["protocol"] = "torrent",
        };
        if (matches is { } sceneId)
        {
            release["mappedMovieId"] = sceneId;
        }

        Releases.Add(release);
        return release;
    }

    private HttpResponseMessage? ReleaseRoutes(SentRequest sent)
        => sent.ToString() switch
        {
            "GET release" when sent.Query("movieId") is not null => Finds(),
            "POST release" => DownloadsRelease(sent.Json!.AsObject()),
            _ => null,
        };

    private HttpResponseMessage Finds()
    {
        foreach (var release in Releases)
        {
            _foundReleases[(Number(release, "indexerId"), Text(release, "guid")!)] = release;
        }

        return Ok(ListOf(Releases));
    }

    // Without the override, Whisparr downloads a release for the scene that it matched by itself.
    private HttpResponseMessage DownloadsRelease(JsonObject body)
    {
        if (!_foundReleases.TryGetValue((Number(body, "indexerId"), Text(body, "guid")!), out var found))
        {
            return Said(HttpStatusCode.NotFound, "Couldn't find requested release in cache, try searching again");
        }

        var overrides = body["shouldOverride"]?.GetValue<bool>() is true;
        if (overrides && (body["movieId"] is null || body["quality"] is null || body["languages"] is null))
        {
            return Said(HttpStatusCode.InternalServerError, "Value cannot be null.");
        }

        var scene = overrides ? Number(body, "movieId") : Number(found, "mappedMovieId");
        Downloaded.Add((Text(found, "title")!, scene));
        return Ok(body);
    }

    /// <summary>An answer with a sentence of Whisparr's own.</summary>
    public static HttpResponseMessage Said(HttpStatusCode status, string message)
        => Json(status, new JsonObject { ["message"] = message }.ToJsonString());
}
