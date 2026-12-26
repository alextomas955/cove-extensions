using System.Text.Json.Nodes;

namespace WhisparrSync.Tests.TestSupport;

// The disk as the instance sees it. It reads the folders of this machine that a case mounts.
internal sealed partial class WhisparrDouble
{
    private readonly Dictionary<string, string> _mounts = new(StringComparer.Ordinal);

    /// <summary>Lets this instance see a folder of this machine at <paramref name="instancePath"/>.</summary>
    public void Mount(string instancePath, string folder) => _mounts[instancePath] = folder;

    /// <summary>Every folder this instance was asked to list, in order.</summary>
    public IReadOnlyList<string?> FoldersListed
        => [.. Requests.Where(sent => sent.Is(HttpMethod.Get, "filesystem")).Select(sent => sent.Query("path"))];

    private HttpResponseMessage? Files(SentRequest sent)
        => sent.ToString() switch
        {
            "GET filesystem" => Ok(Listing(sent.Query("path")!)),
            "GET manualimport" => Ok(ReadFile(sent.Query("folder")!)),
            _ => null,
        };

    // An absent folder answers as an empty one, with its parent beside it.
    private JsonObject Listing(string directory)
    {
        var folder = directory.TrimEnd('/');
        var real = OnThisMachine(folder) is { } mounted && Directory.Exists(mounted)
            ? new DirectoryInfo(mounted)
            : null;
        return new JsonObject
        {
            ["parent"] = folder[..(folder.LastIndexOf('/') + 1)],
            ["directories"] = new JsonArray([.. (real?.GetDirectories() ?? []).OrderBy(held => held.Name)
                .Select(held => (JsonNode)new JsonObject
                {
                    ["type"] = "folder",
                    ["name"] = held.Name,
                    ["path"] = folder + "/" + held.Name + "/",
                    ["size"] = 0,
                    ["lastModified"] = held.LastWriteTimeUtc,
                })]),
            ["files"] = new JsonArray([.. (real?.GetFiles() ?? []).OrderBy(held => held.Name)
                .Select(held => (JsonNode)new JsonObject
                {
                    ["type"] = "file",
                    ["name"] = held.Name,
                    ["path"] = folder + "/" + held.Name,
                    ["extension"] = held.Extension,
                    ["size"] = held.Length,
                    ["lastModified"] = held.LastWriteTimeUtc,
                })]),
        };
    }

    private JsonArray ReadFile(string path)
    {
        if (OnThisMachine(path) is not { } real || !File.Exists(real))
        {
            return [];
        }

        var row = Captured("GET manualimport").AsArray()[0]!.DeepClone().AsObject();
        row["path"] = path;
        row["relativePath"] = Path.GetFileName(path);
        row["name"] = Path.GetFileNameWithoutExtension(path);
        row["size"] = new FileInfo(real).Length;
        row.Remove("movie");
        return [row];
    }

    private string? OnThisMachine(string instancePath)
        => _mounts
            .Where(mount => instancePath == mount.Key
                || instancePath.StartsWith(mount.Key + "/", StringComparison.Ordinal))
            .OrderByDescending(mount => mount.Key.Length)
            .Select(mount => mount.Value + instancePath[mount.Key.Length..])
            .FirstOrDefault();
}
