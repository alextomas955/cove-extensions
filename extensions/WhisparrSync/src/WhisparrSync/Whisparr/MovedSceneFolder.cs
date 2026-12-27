using System.Globalization;
using System.Text.Json.Nodes;

namespace WhisparrSync.Whisparr;

// Where a scene's registration is moved to, as Whisparr spells it.
//
// Whisparr derives the root from the path, so the path is what moves a scene. A root folder changed
// on its own is accepted and moves nothing.
//
// A folder this extension built is sent as it is, because its last segment names the scene. With no
// folder built, the last segment of the path Whisparr holds is carried under the new root.
internal static class MovedSceneFolder
{
    internal static (string Path, string Root) Composed(
        string heldPath, string instanceRoot, string? entityFolderPath)
    {
        var separator = SeparatorOf(heldPath);
        var root = Respelled(instanceRoot, separator);

        return (
            entityFolderPath is { } folder ? Respelled(folder, separator) : Under(root, heldPath, separator),
            root);
    }

    // The resource Whisparr answered, changed in place. The generated model has a fixed member set
    // and would drop the tags, the flags and whatever a later Whisparr adds. Whether files move is
    // a parameter of the request, not of this body.
    //
    // Null where the answer names no path as text, and the caller then sends nothing.
    internal static JsonObject? SceneAt(JsonObject held, string instanceRoot, string? entityFolderPath)
    {
        if (WhisparrPayloadReader.Text(held, "path") is not { Length: > 0 } heldPath)
        {
            return null;
        }

        var (path, root) = Composed(heldPath, instanceRoot, entityFolderPath);
        var body = (JsonObject)held.DeepClone();
        body["path"] = path;
        body["rootFolderPath"] = root;
        return body;
    }

    private static string Under(string root, string path, char separator)
    {
        var trimmedPath = path.TrimEnd('/', '\\');
        var lastSegment = trimmedPath[(trimmedPath.LastIndexOfAny(['/', '\\']) + 1)..];

        return lastSegment.Length == 0
            ? root
            : string.Create(CultureInfo.InvariantCulture, $"{root}{separator}{lastSegment}");
    }

    // Taken from the path Whisparr holds. A Windows path joined with a forward slash is one
    // Whisparr cannot resolve.
    private static char SeparatorOf(string path)
    {
        var trimmed = path.TrimEnd('/', '\\');
        return trimmed.Contains('\\', StringComparison.Ordinal)
            && !trimmed.Contains('/', StringComparison.Ordinal)
                ? '\\'
                : '/';
    }

    private static string Respelled(string root, char separator)
        => root.TrimEnd('/', '\\').Replace(separator == '\\' ? '/' : '\\', separator);
}
