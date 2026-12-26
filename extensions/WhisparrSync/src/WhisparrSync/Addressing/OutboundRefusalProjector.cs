using Cove.Plugins;
using Microsoft.Extensions.DependencyInjection;
using WhisparrSync.Options;

namespace WhisparrSync.Addressing;

// The output is one entry per Cove library root, each holding a reason and at most
// OutboundRootRefusal.PathsTriedKept paths. The folders under a root are never counted here.
// Entries are keyed through ImportRootRefusals.NormaliseRoot, so two spellings of one root that
// differ only by a trailing separator are one entry.
internal static class OutboundRefusalProjector
{
    // A root's entry is replaced, never added to: the reason and the paths are what the last run
    // established, and an accumulated entry would report a reason that no longer holds.
    internal static List<OutboundRootRefusal> Fold(
        IReadOnlyList<OutboundRootRefusal> current, IReadOnlyList<FolderAddressRefusal> refused)
    {
        var replacing = refused
            .Select(refusal => new OutboundRootRefusal
            {
                Root = refusal.CoveRoot,
                Refusal = refusal.Refusal,
                PathsTried = [.. refusal.Tried],
            })
            .ToList();

        return [.. current.ExceptBy(replacing.Select(entry => entry.Root), entry => entry.Root), .. replacing];
    }

    // refused is every library path that a root folder of the instance needs. One recorded before and
    // not among them is needed by nothing now. A run that still needs it records it again.
    internal static Task ReplaceAsync(
        OptionsWriter options, IReadOnlyList<FolderAddressRefusal> refused, CancellationToken ct)
        => options.MutateAsync(stored => WithRefusals(stored, Fold([], refused)), ct);

    internal static WhisparrSyncOptions WithRefusals(
        WhisparrSyncOptions stored, List<OutboundRootRefusal> refusals)
        => stored with { InstanceSettings = stored.InstanceSettings with { OutboundRefusals = refusals } };

    // Adds refusals only: what is no longer needed is cleared by the next setup reading. Written outside
    // the run's own cancellation and in a scope of its own, because what a run established about a root
    // holds whether or not the run finished.
    internal static async Task RecordAsync(
        IExtensionServiceScopeFactory scopes, IReadOnlyList<FolderAddressRefusal>? refused)
    {
        if (refused is not { Count: > 0 })
        {
            return;
        }

        using var scope = scopes.CreateScope();

        await scope.ServiceProvider.GetRequiredService<OptionsWriter>().MutateAsync(
            stored => WithRefusals(stored, Fold(stored.InstanceSettings.OutboundRefusals, refused)),
            CancellationToken.None).ConfigureAwait(false);
    }

    // A blank instanceRoot removes the mapping. One entry per root: a second save replaces the
    // first, because a root has one place on the instance.
    internal static List<OutboundRootMapping> WithMapping(
        IReadOnlyList<OutboundRootMapping> current, string coveRoot, string? instanceRoot)
    {
        var key = ImportRootRefusals.NormaliseRoot(coveRoot);
        var without = current.Where(entry => entry.CoveRoot != key);

        return string.IsNullOrWhiteSpace(instanceRoot)
            ? [.. without]
            : [.. without, new OutboundRootMapping { CoveRoot = key, InstanceRoot = instanceRoot }];
    }

    internal static string? MappingFor(
        IReadOnlyList<OutboundRootMapping> mappings, string coveRoot)
    {
        var key = ImportRootRefusals.NormaliseRoot(coveRoot);
        return mappings.FirstOrDefault(entry => entry.CoveRoot == key)?.InstanceRoot;
    }
}
