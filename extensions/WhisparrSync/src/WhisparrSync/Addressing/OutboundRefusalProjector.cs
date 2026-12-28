using WhisparrSync.Options;
using WhisparrSync.Paths;

namespace WhisparrSync.Addressing;

internal static class OutboundRefusalProjector
{
    // A root's entry is replaced, because the old reason may no longer hold.
    internal static List<OutboundRootRefusal> Fold(
        IReadOnlyList<OutboundRootRefusal> current, IReadOnlyList<FolderAddressRefusal> refused, bool byARun)
    {
        var neededByARun = current.Where(entry => entry.NeededByARun).Select(entry => entry.Root).ToHashSet();
        var replacing = refused
            .Select(refusal => new OutboundRootRefusal
            {
                Root = refusal.CoveRoot,
                Refusal = refusal.Refusal,
                PathsTried = [.. refusal.Tried],
            })
            .Select(entry => entry with { NeededByARun = byARun || neededByARun.Contains(entry.Root) })
            .ToList();

        return [.. current.ExceptBy(replacing.Select(entry => entry.Root), entry => entry.Root), .. replacing];
    }

    // A blank instanceRoot removes the mapping.
    internal static List<OutboundRootMapping> WithMapping(
        IReadOnlyList<OutboundRootMapping> current, string coveRoot, string? instanceRoot)
    {
        var key = PathText.NormaliseRoot(coveRoot);
        var without = current.Where(entry => entry.CoveRoot != key);

        return string.IsNullOrWhiteSpace(instanceRoot)
            ? [.. without]
            : [.. without, new OutboundRootMapping { CoveRoot = key, InstanceRoot = instanceRoot }];
    }

    internal static string? MappingFor(
        IReadOnlyList<OutboundRootMapping> mappings, string coveRoot)
    {
        var key = PathText.NormaliseRoot(coveRoot);
        return mappings.FirstOrDefault(entry => entry.CoveRoot == key)?.InstanceRoot;
    }
}
