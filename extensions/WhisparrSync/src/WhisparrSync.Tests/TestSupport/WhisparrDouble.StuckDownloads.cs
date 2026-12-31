using System.Text.Json.Nodes;

namespace WhisparrSync.Tests.TestSupport;

internal sealed partial class WhisparrDouble
{
    public const string MatchedById =
        "Found matching movie via grab history, but release was matched to movie by ID. Manual Import required.";

    /// <summary>What Whisparr answers about the files of each download, by its id.</summary>
    public Dictionary<string, JsonArray> DownloadedFiles { get; } = new(StringComparer.Ordinal);

    /// <summary>
    /// A finished download that Whisparr waits with, and its file, which Whisparr takes for the scene.
    /// The answer is the row of the queue. Null is a download no scene is known for. Whisparr goes on
    /// answering the scene as it is now, also after the scene got a file.
    /// </summary>
    public JsonObject WaitsWith(JsonObject? scene, string downloadId, string name, string reason = MatchedById)
    {
        var row = Blocked(scene is null ? 0 : Id(scene), reason);
        if (scene is null)
        {
            row.Remove("movieId");
        }
        else
        {
            row["movie"] = scene.DeepClone();
        }

        row["id"] = Next();
        row["title"] = name;
        row["downloadId"] = downloadId;
        row["indexer"] = "Example indexer";
        Queue.Add(row);

        var file = Captured("GET manualimport").AsArray()[0]!.DeepClone().AsObject();
        file["path"] = "/downloads/" + name;
        file["name"] = name;
        file["downloadId"] = downloadId;
        file["movie"] = scene?.DeepClone();
        file["rejections"] = scene is null ? new JsonArray(Rejection("Unknown Movie")) : new JsonArray();
        DownloadedFiles[downloadId] = [file];
        return row;
    }

    public static JsonObject Rejection(string reason) => new() { ["reason"] = reason, ["type"] = "permanent" };

    private JsonArray FilesOf(string downloadId)
        => DownloadedFiles.TryGetValue(downloadId, out var files) ? files.DeepClone().AsArray() : [];

    // Whisparr leaves out a download with no scene unless it is asked for.
    private JsonArray QueueFor(SentRequest sent)
    {
        var rows = ListOf(Queue.OfType<JsonObject>().Where(row =>
            (sent.Query("status") is not { } status || Text(row, "status") == status)
            && (sent.Query("includeUnknownMovieItems") == "true" || row["movieId"] is not null)));
        if (sent.Query("includeMovie") != "true")
        {
            foreach (var row in rows.OfType<JsonObject>())
            {
                row.Remove("movie");
            }
        }

        return rows;
    }

    // An import that names its download takes it off the queue.
    private void TakesOffTheQueue(string? downloadId)
    {
        if (downloadId is not null && Queue.OfType<JsonObject>().FirstOrDefault(row => Text(row, "downloadId") == downloadId) is { } row)
        {
            Queue.Remove(row);
        }
    }
}
