using WhisparrSync.Addressing;
using WhisparrSync.Contracts;
using WhisparrSync.Import;
using WhisparrSync.Whisparr;

namespace WhisparrSync.Monitoring;

/// <summary>Builds one scene's folder in the tree and attaches the names in it.</summary>
/// <remarks>
/// The library run and an entity's own reflect-owned run both place scenes this way, so a scene
/// linked by either has the same folder, the same names and the same entry. Every figure goes into
/// the one tally the run carries.
/// </remarks>
internal sealed class SceneTreeLinking(
    ReflectOwnedAiming aim,
    IReadOnlyList<string> instanceRoots,
    bool acts,
    TreeAiming tree,
    LinkTally tally,
    Func<OwnedFilePlacement, CancellationToken, Task<WhisparrResponse?>> readFile)
{
    // Where one scene is to be registered: its own folder in the tree, or the declared root
    // reaching its library folder where no folder could be built. In its own folder the instance's
    // renames, upgrades and deletes reach the second name, never the library's file.
    //
    // The folder is built before the scene is registered at it, because an entry written to a
    // path nothing holds is an entry the instance reports a file for that is not there.
    internal async Task<SceneInTree> PlaceAsync(
        string? folder, string remoteId, CancellationToken ct)
    {
        if (!acts || folder is null)
        {
            return SceneInTree.Nowhere;
        }

        if (await InTreeAsync(folder, remoteId, ct).ConfigureAwait(false) is { } placed)
        {
            return placed;
        }

        return new SceneInTree(
            new EntityPlacement(await RootReachingAsync(folder, ct).ConfigureAwait(false), null),
            null);
    }

    // Null where the folder sits under no library root, where the build produced no folder, or
    // where the instance cannot be told which path that folder is. Each leaves the caller
    // registering under the root that reaches the library folder, rather than at a path one of
    // the two systems does not hold. A folder under no library root, and a folder built and then
    // not addressed, are tallied here: an entity's own run has no folder pass after it to say so.
    private async Task<SceneInTree?> InTreeAsync(
        string folder, string remoteId, CancellationToken ct)
    {
        // The most specific root: a shallower one would put the entity's tree on a drive its
        // files are not on, where no link can reach them.
        if (PathCandidateGuard.MostSpecificRoot(folder, tree.CoveRoots) is not { } coveRoot)
        {
            tally.Add(ReflectOwnedJob.Untaken with
            {
                FoldersNotAddressed = 1,
                AddressRefusals =
                [
                    new FolderAddressRefusal(
                        string.Empty, FolderAgreementRefusal.FolderUnderNoLibraryRoot, []),
                ],
            });
            return null;
        }

        var built = await tree.Build.BuildAsync(
            coveRoot,
            remoteId,
            tree.FilesOfScene(remoteId, coveRoot, ct),
            ct).ConfigureAwait(false);

        // Folded in as the walk leaves this entity, so a run stopped part way still reports
        // what it did for the entities it reached.
        tally.Add(SyncLibraryJob.ReportedBuild(built, coveRoot));

        if (built.EntityFolder is not { } entityFolder)
        {
            return null;
        }

        var addressed = await aim.Address(entityFolder, ct).ConfigureAwait(false);
        if (addressed.InstancePath is not { } onInstance)
        {
            tally.Add(ReflectOwnedJob.Untaken with
            {
                FoldersNotAddressed = 1,
                AddressRefusals = addressed.Refusal is { } refusal
                    ? [new FolderAddressRefusal(addressed.CoveRoot, refusal, addressed.Tried)]
                    : null,
            });
            return null;
        }

        if (AddDefaultsProjector.RootReachingFrom(onInstance, instanceRoots) is not { } root)
        {
            tally.Add(ReflectOwnedJob.Untaken with { FoldersNotAddressed = 1 });
            return null;
        }

        return new SceneInTree(
            new EntityPlacement(root, onInstance),
            new AddressedTree(addressed.CoveRoot, entityFolder, onInstance));
    }

    // The declared root on the same filesystem as this folder, or null where none is. Addressed
    // through the same held reading every folder under that root uses, so it costs no request
    // beyond the first folder under each.
    private async Task<string?> RootReachingAsync(string folder, CancellationToken ct)
    {
        var addressed = await aim.Address(folder, ct).ConfigureAwait(false);
        return addressed.InstancePath is { } onInstance
            ? AddDefaultsProjector.RootReachingFrom(onInstance, instanceRoots)
            : null;
    }

    // The entity's own folder holds links to that entity's files and to nothing else, so every
    // name in it attaches to the one entry named. The names are read from the folder rather than
    // carried out of the build: the build holds nothing per file, and this folder's contents are
    // one entity's, not the library's.
    //
    // heldFile is the name the instance already records a file under in this folder. Handing that
    // file over again makes the instance delete its record of it and import it anew, with a history
    // entry and a notification for each, so a folder holding nothing else is counted and not sent.
    internal async Task AttachInTreeAsync(
        AddressedTree addressed, int entityId, string? heldFile, CancellationToken ct)
    {
        ArgumentNullException.ThrowIfNull(addressed);

        var scene = new RegisteredScene(entityId, addressed.OnInstance);
        var identified = new Dictionary<string, RegisteredScene>(StringComparer.Ordinal);
        foreach (var name in tree.Links.NamesIn(addressed.EntityFolder))
        {
            identified[name] = scene;
        }

        if (heldFile is not null && identified.Count == 1 && identified.ContainsKey(heldFile))
        {
            tally.Add(ReflectOwnedJob.Untaken with { FilesAttached = 1 });
            return;
        }

        tally.Add(
            await AttachAsync(addressed.OnInstance, identified, ct)
                .ConfigureAwait(false));
    }

    // The files of one folder the instance can open, each already paired with the entry it belongs
    // to. What decides which entry a file reaches is settled by the caller: the instance reads a
    // studio and a date out of a file name, so a library whose names it cannot parse gets nothing
    // attached however certainly the library knows which entry the file is.
    internal async Task<ReflectOwnedRun> AttachAsync(
        string onInstance,
        IReadOnlyDictionary<string, RegisteredScene> identified,
        CancellationToken ct)
    {
        var filesAttached = 0;
        var filesRefused = 0;
        var leftUnderAnotherRoot = 0;
        var anyAttached = false;
        var anyRefused = false;

        // Each batch is sent as it is composed. The whole folder held back until the last file was
        // read would show nothing for as long as the reads took and lose all of it on a stop.
        await foreach (var planned in ReflectOwnedPlanner
            .ComposedFilesAsync(onInstance, identified, instanceRoots, readFile, ct)
            .ConfigureAwait(false))
        {
            leftUnderAnotherRoot += planned.LeftUnderAnotherRoot;
            if (planned.Entries is not { } files)
            {
                continue;
            }

            if (await aim.Attach(files, ct).ConfigureAwait(false))
            {
                anyAttached = true;
                filesAttached += files.Count;
            }
            else
            {
                anyRefused = true;
                filesRefused += files.Count;
            }
        }

        return new ReflectOwnedRun(
            ReflectOwnedRunOutcome.Completed,
            anyAttached ? 1 : 0,
            anyAttached || !anyRefused ? 0 : 1,
            EntriesLeftUnderAnotherRoot: leftUnderAnotherRoot,
            FilesAttached: filesAttached,
            FilesRefused: filesRefused);
    }
}
