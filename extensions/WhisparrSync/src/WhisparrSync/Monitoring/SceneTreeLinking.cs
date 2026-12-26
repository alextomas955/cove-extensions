using System.Text.Json.Nodes;
using WhisparrSync.Addressing;
using WhisparrSync.Contracts;
using WhisparrSync.Import;
using WhisparrSync.Linking;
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
    Func<string, CancellationToken, Task<WhisparrResponse?>> readFile)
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

        return await RootReachingAsync(folder, ct).ConfigureAwait(false);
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
            new AddressedTree(
                addressed.CoveRoot, entityFolder, onInstance, built.Linked + built.AlreadyThere > 0));
    }

    // The declared root on the same filesystem as this folder, or null where none is. Addressed
    // through the same held reading every folder under that root uses, so it costs no request
    // beyond the first folder under each. Unread where the instance gave no answer about it.
    private async Task<SceneInTree> RootReachingAsync(string folder, CancellationToken ct)
    {
        var addressed = await aim.Address(folder, ct).ConfigureAwait(false);
        var root = addressed.InstancePath is { } onInstance
            ? AddDefaultsProjector.RootReachingFrom(onInstance, instanceRoots)
            : null;
        return new SceneInTree(new EntityPlacement(root, null), null, addressed.Unanswered)
        {
            LibraryPathsWithNoRootFolder = root is null && addressed.LibraryPath is { } libraryPath
                ? [libraryPath]
                : null,
        };
    }

    // Every link this product made in the entity's own folder is one of that entity's files, so each
    // attaches to the one entry named. The names are read from the folder rather than carried out of
    // the build: the build holds nothing per file, and this folder's contents are one entity's, not
    // the library's. The instance keeps its own downloads, images and metadata files there too, and
    // none of those is handed over.
    //
    // heldFile is the name the instance already records a file under in this folder. It records one
    // file per entry, and handing over any file here makes it delete that record and import anew,
    // with a history entry and a notification for each. So a file still there is counted and nothing
    // is sent.
    //
    // A link with no other name is one whose file left the library, for example because the reader
    // replaced it. Where another link still has its library name, the links without one are left
    // out, held or not. Where none has, the count settles nothing: some network shares report one
    // name for every file.
    //
    // The instance goes on naming a replaced file as heldFile after it imports the new one, because
    // the old link is still on disk. So a held link that is left out settles nothing either, and
    // every file the instance records is read.
    //
    // onlyFile is the one library file to hand over, null for every link. The other links are then left
    // out, because each import replaces the file the instance records. Where it already records another
    // file that is on disk here, nothing is sent and nothing is counted.
    //
    // Answers whether the instance gave no answer for one of the files or for an import.
    internal async Task<bool> AttachInTreeAsync(
        AddressedTree addressed,
        int entityId,
        string? heldFile,
        string? onlyFile,
        CancellationToken ct)
    {
        ArgumentNullException.ThrowIfNull(addressed);

        var scene = new RegisteredScene(entityId, addressed.OnInstance);
        var linked = new Dictionary<string, RegisteredScene>(StringComparer.Ordinal);
        var inLibrary = new Dictionary<string, RegisteredScene>(StringComparer.Ordinal);
        var names = tree.Links.NamesIn(addressed.EntityFolder).ToList();
        var recorded = names.Contains(heldFile, StringComparer.Ordinal);
        foreach (var (name, file) in ComposedLinks(addressed.EntityFolder, names, onlyFile))
        {
            linked[name] = scene;
            if (file.Names > 1)
            {
                inLibrary[name] = scene;
            }
        }

        var files = inLibrary.Count > 0 ? inLibrary : linked;
        if (onlyFile is not null && recorded && !files.ContainsKey(heldFile!))
        {
            return false;
        }

        // The scene names one file, so the files of a scene with several are read to count them.
        var heldLinkIsLeftOut = recorded && linked.ContainsKey(heldFile!) && !files.ContainsKey(heldFile!);
        var alreadyThere = 1;
        if (heldLinkIsLeftOut || (recorded && files.Count > 1))
        {
            var answer = await aim.ReadRecordedFiles(entityId, ct).ConfigureAwait(false);
            if (NamesRecorded(answer) is not { } onRecord)
            {
                tally.Add(ReflectOwnedJob.Untaken with { FilesNotRead = 1 });
                return WhisparrResponse.NotAnswered(answer);
            }

            var onRecordHere = files.Keys.Count(onRecord.Contains);
            recorded = !heldLinkIsLeftOut || onRecordHere > 0;
            alreadyThere = Math.Max(1, onRecordHere);
        }

        if (recorded)
        {
            tally.Add(ReflectOwnedJob.Untaken with { FilesAttached = alreadyThere });
            return false;
        }

        var (run, unread) = await AttachAsync(addressed.OnInstance, files, ct)
            .ConfigureAwait(false);
        tally.Add(run);
        return unread;
    }

    private IEnumerable<(string Name, ProbedLink File)> ComposedLinks(
        string folder, IReadOnlyList<string> names, string? onlyFile)
    {
        var only = onlyFile is null ? null : tree.Links.Identify(onlyFile);
        foreach (var name in names)
        {
            if (PathCandidateGuard.CandidateUnder(folder, name) is { } path
                && tree.Links.Identify(path) is { } file
                && TreePathGuard.IsComposedName(name, file.Identity)
                && (onlyFile is null || file.Equals(only)))
            {
                yield return (name, file);
            }
        }
    }

    // Null where the answer is not a list of files.
    private static HashSet<string>? NamesRecorded(WhisparrResponse? answer)
        => answer?.Outcome() is MonitorRefusalKind.None
            && WhisparrPayloadReader.ArrayIn(answer.Body) is { } rows
                ? rows.OfType<JsonObject>()
                    .Select(row => WhisparrPayloadReader.Text(row, "relativePath"))
                    .OfType<string>()
                    .ToHashSet(StringComparer.Ordinal)
                : null;

    // The files of one folder the instance can open, each already paired with the entry it belongs
    // to. What decides which entry a file reaches is settled by the caller: the instance reads a
    // studio and a date out of a file name, so a library whose names it cannot parse gets nothing
    // attached however certainly the library knows which entry the file is.
    //
    // Unread where the instance gave no answer for a file or for an import.
    internal async Task<(ReflectOwnedRun Run, bool Unread)> AttachAsync(
        string onInstance,
        IReadOnlyDictionary<string, RegisteredScene> identified,
        CancellationToken ct)
    {
        var filesAttached = 0;
        var filesRefused = 0;
        var leftUnderAnotherRoot = 0;
        var notRead = 0;
        var anyAttached = false;
        var anyRefused = false;
        var unread = false;

        // Each batch is sent as it is composed. The whole folder held back until the last file was
        // read would show nothing for as long as the reads took and lose all of it on a stop.
        await foreach (var planned in ReflectOwnedPlanner
            .ComposedFilesAsync(onInstance, identified, instanceRoots, readFile, ct)
            .ConfigureAwait(false))
        {
            leftUnderAnotherRoot += planned.LeftUnderAnotherRoot;
            notRead += planned.NotRead;
            unread |= planned.Unread;
            if (planned.Entries is not { } files)
            {
                continue;
            }

            var answer = await aim.Attach(files, ct).ConfigureAwait(false);
            if (answer?.Outcome() is MonitorRefusalKind.None)
            {
                anyAttached = true;
                filesAttached += files.Count;
            }
            else
            {
                anyRefused = true;
                filesRefused += files.Count;
                unread |= WhisparrResponse.NotAnswered(answer);
            }
        }

        return (
            new ReflectOwnedRun(
                ReflectOwnedRunOutcome.Completed,
                anyAttached ? 1 : 0,
                anyAttached || !anyRefused ? 0 : 1,
                EntriesLeftUnderAnotherRoot: leftUnderAnotherRoot,
                FilesAttached: filesAttached,
                FilesRefused: filesRefused,
                FilesNotRead: notRead),
            unread);
    }
}
