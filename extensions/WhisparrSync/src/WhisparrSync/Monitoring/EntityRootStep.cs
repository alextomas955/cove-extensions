using WhisparrSync.Addressing;
using WhisparrSync.Contracts;
using WhisparrSync.Whisparr;

namespace WhisparrSync.Monitoring;

// The one place a studio or performer add body's root is composed. The quality profile stays the
// run-wide value, but the root does not: registering an entity where none of its files sit leaves
// the instance holding an entry that can never link anything. An entity owning no file keeps the
// run-wide root, since it has nothing to derive one from. No folder is composed: folders are built
// for scenes.
//
// Cove stores no path on a studio, so the root is counted from the entity's files and only then
// resolved to an instance root.
internal static class EntityRootStep
{
    // The root holding most of the entity's files, with no threshold. A tie takes the root the
    // supplied list names first, which is the host's configured order, so two runs over one
    // configuration choose the same root. No file is moved and nothing is imported into it.
    internal static async Task<AddDefaultsResolution> ComposeAsync(
        AddDefaults runWide,
        IReadOnlyList<string> coveRoots,
        Func<string, CancellationToken, Task<int>> countUnder,
        Func<string, CancellationToken, Task<AddressedFolder>> agreedRoot,
        CancellationToken ct)
    {
        ArgumentNullException.ThrowIfNull(runWide);
        ArgumentNullException.ThrowIfNull(coveRoots);
        ArgumentNullException.ThrowIfNull(countUnder);
        ArgumentNullException.ThrowIfNull(agreedRoot);

        string? chosen = null;
        var atChosen = 0;
        foreach (var coveRoot in coveRoots)
        {
            var count = await countUnder(coveRoot, ct).ConfigureAwait(false);

            // Strictly greater, so the first root of a tie keeps the choice.
            if (count > atChosen)
            {
                chosen = coveRoot;
                atChosen = count;
            }
        }

        if (chosen is null)
        {
            return AddDefaultsResolution.At(runWide);
        }

        var addressed = await agreedRoot(chosen, ct).ConfigureAwait(false);

        return addressed.InstancePath is { } agreed
            ? AddDefaultsResolution.At(runWide with { RootFolderPath = agreed })
            : AddDefaultsResolution.Refused(MonitorRefusalKind.NoAgreedRootForThisEntity);
    }
}
