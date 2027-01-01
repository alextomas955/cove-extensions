using System.Globalization;
using System.Text.Json.Nodes;

namespace WhisparrSync.Tests.TestSupport;

internal sealed partial class WhisparrDouble
{
    /// <summary>
    /// Imports a download for a scene onto the disk, and answers what the webhook would send about
    /// it.
    /// </summary>
    /// <param name="foreignId">The scene. It is added here where Whisparr does not hold it.</param>
    /// <param name="path">Where Whisparr puts the file, below a folder a case has mounted.</param>
    /// <param name="at">When. The history names whole seconds only.</param>
    /// <param name="content">What the file holds. By default it names the path.</param>
    public JsonObject Downloads(string foreignId, string path, DateTimeOffset at, string? content = null)
    {
        var real = OnThisMachine(path)!;
        Directory.CreateDirectory(Path.GetDirectoryName(real)!);
        File.WriteAllText(real, content ?? "an invented download, first at " + path);
        var delivery = Reports(foreignId, path, new FileInfo(real).Length, at);
        delivery["downloadId"] = "of-" + foreignId;
        return delivery;
    }

    /// <summary>
    /// As <see cref="Downloads"/>, for a file that is not where Whisparr says it is.
    /// </summary>
    public JsonObject Reports(string foreignId, string path, long size, DateTimeOffset at)
    {
        var scene = Named(foreignId);
        MoveTo(scene, path[..path.LastIndexOf('/')]);
        var file = HoldsFile(scene, path, size);
        var data = Records(scene, at)["data"]!;
        data["fileId"] = Spelled(Id(file));
        data["importedPath"] = path;
        data["size"] = size.ToString(CultureInfo.InvariantCulture);

        var delivery = Parsed("download-delivery").AsObject();
        var movie = delivery["movie"]!;
        movie["id"] = Id(scene);
        movie["title"] = Text(scene, "title");
        movie["folderPath"] = Text(scene, "path");
        movie["stashId"] = foreignId;
        if (Text(MetadataSource, "sceneMetadataSource") == "tpdb")
        {
            movie.AsObject().Remove("stashId");
            movie["tpdbId"] = foreignId;
        }

        if (IsMovie(scene))
        {
            DescribeInWebhook(scene, movie);
        }

        var taken = delivery["movieFile"]!;
        taken["id"] = Id(file);
        taken["path"] = path;
        taken["relativePath"] = Text(file, "relativePath");
        taken["size"] = size;
        taken["dateAdded"] = at.UtcDateTime;
        return delivery;
    }

    /// <summary>
    /// Writes into the history that the file of a scene is gone. Whisparr gives the reason "ManualOverride" where
    /// it only makes a new record of the same file.
    /// </summary>
    public void Deletes(string foreignId, string path, DateTimeOffset at, string reason = "Upgrade")
    {
        var record = Records(Named(foreignId), at);
        record["eventType"] = "movieFileDeleted";
        record["sourceTitle"] = path;
        record["data"] = new JsonObject { ["reason"] = reason };
    }

    private JsonObject Named(string foreignId)
        => Find(Scenes, foreignId)
            ?? Holds(_known.TryGetValue(foreignId, out var known) ? known : Knows(foreignId));

    // The history comes newest first.
    private JsonObject Records(JsonObject scene, DateTimeOffset at)
    {
        var seconds = at.UtcDateTime.ToString("yyyy-MM-dd'T'HH:mm:ss'Z'", CultureInfo.InvariantCulture);
        var record = Captured("GET history")["records"]![0]!.DeepClone().AsObject();
        record["id"] = Next();
        record["movieId"] = Id(scene);
        record["date"] = seconds;
        record["movie"] = scene.DeepClone();
        var newer = History.TakeWhile(other => string.CompareOrdinal(other!["date"]!.GetValue<string>(), seconds) > 0);
        History.Insert(newer.Count(), record);
        return record;
    }
}
