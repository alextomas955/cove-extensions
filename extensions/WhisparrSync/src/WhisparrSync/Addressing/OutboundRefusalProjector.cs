using WhisparrSync.Options;
using WhisparrSync.Paths;

namespace WhisparrSync.Addressing;

// The output is one entry per Cove library root, each holding a reason and at most
// OutboundRootRefusal.PathsTriedKept paths. The folders under a root are never counted here.
// Entries are keyed through PathText.NormaliseRoot, so two spellings of one root that
// differ only by a trailing separator are one entry.
internal static class OutboundRefusalProjector
{
    // A root's entry is replaced, never added to: the reason and the paths are what the last run
    // established, and an accumulated entry would report a reason that no longer holds.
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

    // A blank instanceRoot removes the mapping. One entry per root: a second save replaces the
    // first, because a root has one place on the instance.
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
