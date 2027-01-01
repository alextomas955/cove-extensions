using System.Net;
using System.Net.Http.Json;
using System.Text.Json.Nodes;

namespace WhisparrSync.Tests.TestSupport;

internal sealed partial class WhisparrDouble
{
    public JsonObject SystemStatus { get; } = Supported(Parsed("system-status").AsObject());

    public JsonObject MetadataSource { get; } = Captured("PUT config/metadatasource").AsObject();

    public JsonObject Naming { get; private set; } = SharingFolders(Captured("GET config/naming").AsObject());

    public JsonObject MediaManagement { get; private set; } = Captured("GET config/mediamanagement").AsObject();

    public JsonObject HostSettings { get; private set; } = Captured("GET config/host").AsObject();

    public JsonObject IndexerSettings { get; private set; } = Captured("GET config/indexer").AsObject();

    public JsonObject DownloadClientSettings { get; } = Captured("GET config/downloadclient").AsObject();

    public JsonArray RootFolders { get; } = Captured("GET rootfolder").AsArray();

    public JsonArray QualityProfiles { get; } = Captured("GET qualityprofile").AsArray();

    public JsonArray Health { get; } = [];

    public JsonArray Indexers { get; } = [];

    public List<JsonObject> Notifications { get; } = [];

    /// <summary>The oldest version Whisparr Sync works with.</summary>
    public const string SupportedVersion = "5.0.0.609";

    public const string TooOldVersion = "5.0.0.608";

    // The answers were recorded from a build that Whisparr Sync refuses.
    private static JsonObject Supported(JsonObject status)
    {
        status["version"] = SupportedVersion;
        return status;
    }

    // The answers were recorded from a Whisparr that gives each scene a folder of its own.
    private static JsonObject SharingFolders(JsonObject naming)
    {
        naming["sceneFolderFormat"] = SharedSceneFolders;
        return naming;
    }

    public const string SharedSceneFolders = "scenes/{Studio CleanTitle}";

    public const string FolderForEachScene = "scenes/{Studio CleanTitle}/{Release Date} - {Scene CleanTitle}";

    /// <summary>
    /// Has Whisparr take its scenes from ThePornDB. Call it before Cove first asks, because Cove
    /// holds a source that Whisparr has locked.
    /// </summary>
    public void TakesScenesFromThePornDb() => MetadataSource["sceneMetadataSource"] = "tpdb";

    /// <summary>
    /// Has Whisparr add a scene older than a start date unmonitored. It starts with no tag name, and
    /// then puts such a scene on its exclusion list.
    /// </summary>
    public void NamesStartDateTags(string studios, string? performers = null)
    {
        HostSettings["whisparrAlwaysExcludeStudiosAfterTag"] = studios;
        HostSettings["whisparrAlwaysExcludePerformersAfterTag"] = performers ?? studios;
    }

    /// <summary>Adds a root folder, listed last. Whisparr spells each with no slash at its end.</summary>
    public JsonObject HoldsRootFolder(string path, bool accessible = true)
    {
        var row = Captured("GET rootfolder")[0]!.DeepClone().AsObject();
        row["path"] = path;
        row["accessible"] = accessible;
        if (!accessible)
        {
            row.Remove("freeSpace");
            row.Remove("importFiles");
        }

        return Listed(RootFolders, row);
    }

    public JsonObject HoldsQualityProfile(string name)
    {
        var row = Captured("GET qualityprofile")[0]!.DeepClone().AsObject();
        row["name"] = name;
        return Listed(QualityProfiles, row);
    }

    /// <summary>Has every quality profile take a better file. The recorded ones take none.</summary>
    public void TakesBetterFiles()
    {
        foreach (var profile in QualityProfiles.OfType<JsonObject>())
        {
            profile["upgradeAllowed"] = true;
        }
    }

    /// <summary>
    /// The members that Whisparr's own resource of an indexer has. Its fields hold the key of the
    /// indexer.
    /// </summary>
    public JsonObject HoldsIndexer(string name, bool searchesByItself = true)
        => Listed(Indexers, new JsonObject
        {
            ["name"] = name,
            ["implementation"] = "Torznab",
            ["protocol"] = "torrent",
            ["priority"] = 25,
            ["enableRss"] = true,
            ["enableAutomaticSearch"] = searchesByItself,
            ["enableInteractiveSearch"] = true,
            ["fields"] = new JsonArray(new JsonObject { ["name"] = "apiKey", ["value"] = IndexerKey }),
        });

    public const string IndexerKey = "an-indexer-key";

    private static JsonObject Listed(JsonArray rows, JsonObject row)
    {
        row["id"] = rows.OfType<JsonObject>().Select(Id).DefaultIfEmpty().Max() + 1;
        rows.Add(row);
        return row;
    }

    private HttpResponseMessage? Settings(SentRequest sent)
    {
        switch (sent.ToString())
        {
            case "GET system/status":
                return Ok(SystemStatus);
            case "GET config/metadatasource":
                return Ok(MetadataSource);
            case "GET config/host":
                return Ok(HostSettings);
            case "PUT config/host":
                HostSettings = sent.Json!.AsObject();
                return Accepted(HostSettings);
            case "GET config/indexer":
                return Ok(IndexerSettings);
            case "PUT config/indexer":
                IndexerSettings = sent.Json!.AsObject();
                return Accepted(IndexerSettings);
            case "GET config/downloadclient":
                return Ok(DownloadClientSettings);
            case "GET indexer":
                return Ok(Indexers);
            case "PUT indexer/bulk":
                return ChangesIndexers(sent.Json!.AsObject());
            case "GET config/naming":
                return Ok(Naming);
            case "PUT config/naming":
                Naming = sent.Json!.AsObject();
                return Accepted(Naming);
            case "GET config/mediamanagement":
                return Ok(MediaManagement);
            case "PUT config/mediamanagement":
                MediaManagement = sent.Json!.AsObject();
                return Accepted(MediaManagement);
            case "GET rootfolder":
                return Ok(RootFolders);
            case "GET qualityprofile":
                return Ok(QualityProfiles);
            case "GET health":
                return Ok(Health);
            case "GET queue/status":
                return Ok(QueueStatus());
            case "GET notification/schema":
                return Ok(new JsonArray(Parsed("notification-schema-webhook")));
            case "GET notification":
                return Ok(ListOf(Notifications));
            case "POST notification/test":
                return Json(HttpStatusCode.OK, "null");
            case "POST notification":
                return Created(Added(Notifications, sent.Json!.AsObject()));
            default:
                return sent.Method == HttpMethod.Put && IdUnder(sent, "notification") is { } id
                    ? Accepted(Replaced(Notifications, id, sent.Json!.AsObject()))
                    : null;
        }
    }

    private static HttpRequestMessage TestEventFor(JsonNode webhook)
    {
        var fields = webhook["fields"]!.AsArray().OfType<JsonObject>()
            .ToDictionary(field => Text(field, "name")!, field => field["value"]);
        var call = new HttpRequestMessage(HttpMethod.Post, fields["url"]!.GetValue<string>())
        {
            Content = JsonContent.Create(new { eventType = "Test" }),
        };
        foreach (var header in fields["headers"]!.AsArray().OfType<JsonObject>())
        {
            call.Headers.Add(Text(header, "key")!, Text(header, "value"));
        }

        return call;
    }

    // Whisparr refuses a list that names nothing, and fails on an id that it does not have.
    private HttpResponseMessage ChangesIndexers(JsonObject body)
    {
        var ids = body["ids"]?.AsArray().Select(id => id!.GetValue<int>()).ToList() ?? [];
        if (ids.Count == 0)
        {
            return Json(HttpStatusCode.BadRequest, """{"message":"ids must be provided"}""");
        }

        var named = Indexers.OfType<JsonObject>().Where(row => ids.Contains(Id(row))).ToList();
        if (named.Count != ids.Count)
        {
            return Error();
        }

        foreach (var row in named)
        {
            Apply(row, body);
        }

        return Accepted(ListOf(named));
    }

    private JsonObject QueueStatus()
    {
        var status = Captured("GET queue/status").AsObject();
        status["totalCount"] = Queue.Count;
        status["count"] = Queue.Count(row => row!["movieId"] is not null);
        status["unknownCount"] = Queue.Count(row => row!["movieId"] is null);
        return status;
    }
}
