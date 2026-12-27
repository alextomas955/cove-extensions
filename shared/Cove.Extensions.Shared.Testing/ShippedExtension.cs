using System.Text.Json;
using Cove.Plugins;

namespace Cove.Extensions.Shared.Testing;

/// <summary>
/// Builds an extension the way Cove does: the instance first, then the shipped <c>extension.json</c>.
/// </summary>
/// <remarks>
/// An extension declares no metadata in code. An instance without its manifest has a null id and mounts
/// its routes under the wrong prefix.
/// </remarks>
public static class ShippedExtension
{
    private const string ManifestFileName = "extension.json";

    // As Cove binds it: camelCase in the file, PascalCase on the properties.
    private static readonly JsonSerializerOptions ManifestJsonOptions = new()
    {
        PropertyNameCaseInsensitive = true,
    };

    private static readonly Lazy<ExtensionManifestFile> SharedManifest = new(LoadManifest);

    /// <summary>The manifest beside the test assembly, which is the one the extension ships.</summary>
    public static ExtensionManifestFile Manifest => SharedManifest.Value;

    public static TExtension Create<TExtension>()
        where TExtension : IManifestAware, new()
    {
        var extension = new TExtension();
        extension.ApplyManifest(Manifest);
        return extension;
    }

    private static ExtensionManifestFile LoadManifest()
    {
        var path = Path.Combine(AppContext.BaseDirectory, ManifestFileName);
        if (!File.Exists(path))
        {
            throw new InvalidOperationException(
                $"{ManifestFileName} is not next to the test assembly ({path}). It reaches the test "
                    + "output through the reference to the extension's project, so that copy has been dropped.");
        }

        var manifest = JsonSerializer.Deserialize<ExtensionManifestFile>(File.ReadAllText(path), ManifestJsonOptions)
            ?? throw new InvalidOperationException($"{path} deserialized to null.");

        if (string.IsNullOrWhiteSpace(manifest.Id))
        {
            throw new InvalidOperationException(
                $"{path} declares no id. Every identity assertion downstream would agree with it vacuously.");
        }

        return manifest;
    }
}
