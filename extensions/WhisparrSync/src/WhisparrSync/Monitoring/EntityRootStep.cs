using WhisparrSync.Adding;
using WhisparrSync.Addressing;
using WhisparrSync.Contracts;
using WhisparrSync.Import;
using WhisparrSync.Refusals;

namespace WhisparrSync.Monitoring;

// The one place a studio or performer add body's root is composed. The quality profile stays the
// run-wide value, but the root does not: registering an entity where none of its files sit leaves
// the instance holding an entry that can never link anything. An entity owning no file takes the
// run-wide root, since it has nothing to derive one from, and is refused where that root was chosen
// and is gone. No folder is composed: folders are built for scenes.
//
// Cove stores no path on a studio, so the root is counted from the entity's files and only then
// resolved to an instance root.
//
// The instance refuses an add at a path that is not exactly one of its root folders, and a library
// root need not be one: a root folder can be inside it, or hold it. So the add names the root folder
// that holds the files. Where none does, it names the run-wide root if that one is inside the library
// root, and otherwise the first one that is. An add that would name the chosen root is refused where
// the instance no longer has it. The library root's own path is never named.
internal static class EntityRootStep
{
    // The root holding most of the entity's files, with no threshold. A tie takes the root the
    // supplied list names first, which is the host's configured order, so two runs over one
    // configuration choose the same root. No file is moved and nothing is imported into it.
    internal static async Task<AddDefaultsResolution> ComposeAsync(
        RunWideAdd runWide,
        IReadOnlyList<string> instanceRoots,
        IReadOnlyList<string> coveRoots,
        Func<string, bool, CancellationToken, Task<int>> countUnder,
        Func<string, CancellationToken, Task<AddressedFolder>> agreedRoot,
        CancellationToken ct)
    {
        ArgumentNullException.ThrowIfNull(runWide);
        ArgumentNullException.ThrowIfNull(instanceRoots);
        ArgumentNullException.ThrowIfNull(coveRoots);
        ArgumentNullException.ThrowIfNull(countUnder);
        ArgumentNullException.ThrowIfNull(agreedRoot);

        string? chosen = null;
        var atChosen = 0;
        foreach (var coveRoot in coveRoots)
        {
            var count = await countUnder(coveRoot, false, ct).ConfigureAwait(false);

            // Strictly greater, so the first root of a tie keeps the choice.
            if (count > atChosen)
            {
                chosen = coveRoot;
                atChosen = count;
            }
        }

        if (chosen is null)
        {
            return runWide.WhereNoFileDecides();
        }

        var addressed = await agreedRoot(chosen, ct).ConfigureAwait(false);

        if (addressed.InstancePath is not { } agreed)
        {
            return AddDefaultsResolution.Refused(MonitorRefusalKind.NoAgreedRootForThisEntity);
        }

        return await AtTheRootFolderHoldingMostAsync(
                chosen, atChosen, agreed, runWide, instanceRoots, countUnder, ct)
            .ConfigureAwait(false);
    }

    // Files can be in the library root and in none of its root folders: a download for a scene with no
    // file is placed at the top of the library root.
    //
    // One count per root folder inside the library root, and none where there is no such folder.
    private static async Task<AddDefaultsResolution> AtTheRootFolderHoldingMostAsync(
        string coveRoot,
        int atCoveRoot,
        string agreed,
        RunWideAdd runWide,
        IReadOnlyList<string> instanceRoots,
        Func<string, bool, CancellationToken, Task<int>> countUnder,
        CancellationToken ct)
    {
        var holdingAll = PathCandidateGuard.MostSpecificRoot(agreed, instanceRoots);
        var under = new List<(string RootFolder, int Files)>();
        foreach (var rootFolder in instanceRoots)
        {
            if (rootFolder == holdingAll)
            {
                under.Add((rootFolder, atCoveRoot));
            }
            else if (PathCandidateGuard.TailBelow(rootFolder, agreed) is { } tail
                && PathCandidateGuard.CandidateUnder(coveRoot, tail) is { } inLibrary)
            {
                // Two root folders that differ only in case are two folders, each with its own files.
                var ignoreCase = !instanceRoots.Any(other => other != rootFolder
                    && string.Equals(
                        PathCandidateGuard.PrefixOf(other),
                        PathCandidateGuard.PrefixOf(rootFolder),
                        StringComparison.OrdinalIgnoreCase));
                under.Add((
                    rootFolder, await countUnder(inLibrary, ignoreCase, ct).ConfigureAwait(false)));
            }
        }

        string? most = null;
        var atMost = 0;
        foreach (var (rootFolder, files) in under)
        {
            // Root folders nest, and a file belongs to the deepest one that holds it.
            var deeper = under
                .Where(other => rootFolder == PathCandidateGuard.MostSpecificRoot(
                    other.RootFolder,
                    [.. under.Select(one => one.RootFolder)
                        .Where(one => PathCandidateGuard.TailBelow(other.RootFolder, one) is not null)]))
                .Sum(other => other.Files);

            // Strictly greater, so the first root folder of a tie keeps the choice.
            if (files - deeper > atMost)
            {
                most = rootFolder;
                atMost = files - deeper;
            }
        }

        if (most is not null)
        {
            return AddDefaultsResolution.At(runWide.At(most));
        }

        if (under.Count == 0)
        {
            return AddDefaultsResolution.Refused(
                new Refusal(MonitorRefusalKind.NoRootFolderInThisLibraryPath, LibraryPath: agreed));
        }

        var takesTheRunWideOne = runWide.RootFolderIsGone
            ? PathCandidateGuard.IsAtOrBelow(runWide.RootFolder, agreed)
                || PathCandidateGuard.IsAtOrBelow(agreed, runWide.RootFolder)
            : under.Exists(one => one.RootFolder == runWide.RootFolder);
        return takesTheRunWideOne
            ? runWide.WhereNoFileDecides()
            : AddDefaultsResolution.At(runWide.At(under[0].RootFolder));
    }
}
