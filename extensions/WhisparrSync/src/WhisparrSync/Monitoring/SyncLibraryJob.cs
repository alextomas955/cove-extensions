using Cove.Core.Interfaces;
using Cove.Extensions.Shared;
using Microsoft.Extensions.DependencyInjection;
using WhisparrSync.Addressing;
using WhisparrSync.Identity;
using WhisparrSync.Import;
using WhisparrSync.Library;
using WhisparrSync.Linking;
using WhisparrSync.Whisparr;

namespace WhisparrSync.Monitoring;

// The scene pass's tree: the step that builds one entity's folder, the library roots a tree can sit
// at the top of, and the entity's own files under one of them.
internal sealed record TreeAiming(
    IReadOnlyList<string> CoveRoots,
    TreeReconcileStep Build,
    ITreeLinkPort Links,
    Func<string, string, CancellationToken, IAsyncEnumerable<string>> FilesOfScene);

/// <summary>One entity's folder in the tree, as both systems spell it.</summary>
internal sealed record AddressedTree(string CoveRoot, string EntityFolder, string OnInstance);

// A null Addressed is a scene registered the way it was before this product built folders. The
// placement still carries a root, so nothing about that path changes.
internal sealed record SceneInTree(EntityPlacement Placement, AddressedTree? Addressed)
{
    internal static SceneInTree Nowhere { get; } = new(EntityPlacement.Nowhere, null);
}

// Resolved when the run starts, not when it was enqueued: the instance can change the profile and
// the root at any time. Source is the metadata source the instance identifies scenes by, which the
// library's identifiers are read in. Link carries the same aim an entity's own reflect-owned run is
// given, or the reason the instance refused one; a null Link means the run links nothing. Relocate
// moves where the instance records one entity to the folder this run built for it. IdentifyFiles
// pairs the files of one folder with the instance ids the run registered for them, by file name.
internal sealed record SyncLibraryAiming(
    MetadataSource Source,
    Func<string, EntityPlacement, CancellationToken, Task<SyncRegistration>> RegisterScene,
    Func<string, SyncRegistration, CancellationToken, Task<SceneMonitorTally>>? Monitor,
    ReflectOwnedAim? Link,
    IReadOnlyList<string> RootOrder,
    IReadOnlyList<string> OutOfReach,
    TreeAiming Tree,
    TreeSweepStep Sweep,
    LinkTally Tally,
    Func<string, EntityPlacement, CancellationToken, Task<TreeRelocation>> Relocate,
    Func<string, IReadOnlyDictionary<string, RegisteredScene>, CancellationToken,
        Task<IReadOnlyDictionary<string, RegisteredScene>>> IdentifyFiles,
    Func<OwnedFilePlacement, CancellationToken, Task<WhisparrResponse?>> ReadFile);

/// <summary>The figures a run's linking half gathers, carried across the whole walk.</summary>
/// <remarks>
/// One holder per run, written by the folder builds, the attaches and the sweep alike, so no one of
/// them can compose the line alone.
/// </remarks>
internal sealed class LinkTally
{
    internal ReflectOwnedRun Total { get; private set; } = ReflectOwnedJob.Untaken;

    internal void Add(ReflectOwnedRun part) => Total = Total.Plus(part);
}

/// <summary>The library run's id and the elevation the streamed scene loop runs inside.</summary>
public static class SyncLibraryJob
{
    public const string JobId = "sync-library";

    // Its own sentence, not the planner's: a run that reached no instance is a different fact from
    // a library carrying no identifier.
    internal const string NoInstanceLine = "No Whisparr is connected, so no scene was offered.";

    // Runs as System: the job carries no principal, and Cove's filters answer an anonymous reader
    // zero rows and no error, so the library would read as empty. The identifier stream is a
    // factory, never a collection: the planner walks it twice and libraries reach millions of
    // files. The host's batching helper materializes its unit sequence before the first request, so
    // it is not used.
    internal static Task<SyncLibraryRun> RunAsync(
        IServiceScopeFactory scopes,
        Func<IServiceProvider, CancellationToken, Task<SyncLibraryAiming?>> aiming,
        IJobProgress progress,
        CancellationToken ct)
    {
        ArgumentNullException.ThrowIfNull(scopes);
        ArgumentNullException.ThrowIfNull(aiming);
        ArgumentNullException.ThrowIfNull(progress);

        return RunAsSystem.RunInSystemScopeAsync(scopes, async services =>
        {
            if (await aiming(services, ct).ConfigureAwait(false) is not { } aimed)
            {
                progress.SetSummary(NoInstanceLine);
                return SyncLibraryPlanner.Nothing;
            }

            var identities = services.GetRequiredService<ILibrarySceneIdentityPort>();

            // A folder is linked as the walk leaves it, so files attach from the first folder
            // rather than after the whole library is offered, and a stop keeps what it linked. Null
            // where the pass links nothing, leaving the walk registering only.
            var linking = await LinkingThrough(services, aimed, ct).ConfigureAwait(false);

            // Reachable roots are walked first, so a library whose other half is out of reach still
            // links something within the first folder rather than the last. Empty where nothing
            // links and no root needed probing: the walk then takes every folder in path order.
            var registered = await RegisterAsync(
                    aimed, identities, linking, aimed.RootOrder, progress, ct)
                .ConfigureAwait(false);

            // Last, and apart from the pass that registers: a name is taken back on the strength
            // of no library file answering to it, which only a walk that reached the end of the
            // library establishes.
            aimed.Tally.Add(ReportedSweep(aimed.Sweep.Over(
                services.GetRequiredService<ICoveLibraryPort>().LibraryRoots,
                registered.Outcome is not SyncLibraryRunOutcome.Cancelled,
                ct)));

            progress.SetSummary(string.Join(
                ' ',
                SyncLibraryPlanner.SummaryOf(registered, aimed.Monitor is not null),
                ReflectOwnedJob.SummaryOf(
                    aimed.Link?.Skipped is { } skipped
                        ? aimed.Tally.Total with { Skipped = skipped }
                        : aimed.Tally.Total)));

            return registered;
        });
    }

    // Null where nothing links through the folder walk: no aim was given, or a hard-link setting
    // refused. A declared-root list that could not be read gives one carrying that fact and
    // attaching nothing, an import made without the comparison copying the bytes rather than
    // linking. The roots are read once here, not per folder.
    private static async Task<FolderLinking?> LinkingThrough(
        IServiceProvider services, SyncLibraryAiming aimed, CancellationToken ct)
    {
        if (aimed.Link?.Through is not { } aim)
        {
            return null;
        }

        var instanceRoots = await services.GetRequiredService<ReportedRootPort>()
            .ReadAsync(ct).ConfigureAwait(false);

        if (instanceRoots is null)
        {
            aimed.Tally.Add(ReflectOwnedJob.RootsUnread);

            return new FolderLinking(aim, [], acts: false, aimed);
        }

        return new FolderLinking(aim, instanceRoots, acts: true, aimed);
    }

    // Carries the total across a walk rather than one per folder, so the run states one line
    // however many folders it passed. What the walk registered in the folder it is inside is held
    // by the identity Cove knows each scene by and dropped as the walk leaves, so it holds one
    // entry per scene in one directory and nothing more.
    private sealed class FolderLinking(
        ReflectOwnedAiming aim,
        IReadOnlyList<string> instanceRoots,
        bool acts,
        SyncLibraryAiming library)
    {
        private readonly Dictionary<string, RegisteredScene> _registeredHere =
            new(StringComparer.Ordinal);

        // The id the instance answered with, against the identity the offer named. A refusal carries
        // no id and is not held, so a file of that scene is left to the instance's own reading.
        internal void Registered(string remoteId, SyncRegistration answered)
        {
            ArgumentNullException.ThrowIfNull(answered);

            if (MonitoringProjector.EntityIdIn(answered.Answer?.Body) is { } entityId)
            {
                _registeredHere[remoteId] = new RegisteredScene(
                    entityId, MonitoringProjector.PathIn(answered.Answer?.Body));
            }
        }

        // Where one scene is to be registered: its own folder in the tree, or the declared root
        // reaching its library folder where no folder could be built. The instance refuses a second
        // entity at a folder another already holds, so a scene sharing its library folder registers
        // only through the first of these.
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
        // the two systems does not hold.
        private async Task<SceneInTree?> InTreeAsync(
            string folder, string remoteId, CancellationToken ct)
        {
            // The most specific root: a shallower one would put the entity's tree on a drive its
            // files are not on, where no link can reach them.
            if (PathCandidateGuard.MostSpecificRoot(folder, library.Tree.CoveRoots) is not { } coveRoot)
            {
                return null;
            }

            var built = await library.Tree.Build.BuildAsync(
                coveRoot,
                remoteId,
                library.Tree.FilesOfScene(remoteId, coveRoot, ct),
                ct).ConfigureAwait(false);

            // Folded in as the walk leaves this entity, so a run stopped part way still reports
            // what it did for the entities it reached.
            library.Tally.Add(ReportedBuild(built, coveRoot));

            if (built.EntityFolder is not { } entityFolder)
            {
                return null;
            }

            var addressed = await aim.Address(entityFolder, ct).ConfigureAwait(false);

            return addressed.InstancePath is { } onInstance
                && AddDefaultsProjector.RootReachingFrom(onInstance, instanceRoots) is { } root
                    ? new SceneInTree(
                        new EntityPlacement(root, onInstance),
                        new AddressedTree(addressed.CoveRoot, entityFolder, onInstance))
                    : null;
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
        // name in it attaches to the one entry the instance just answered with. The names are read
        // from the folder rather than carried out of the build: the build holds nothing per file,
        // and this folder's contents are one entity's, not the library's.
        internal async Task AttachInTreeAsync(
            AddressedTree addressed, SyncRegistration answered, CancellationToken ct)
        {
            ArgumentNullException.ThrowIfNull(addressed);
            ArgumentNullException.ThrowIfNull(answered);

            if (MonitoringProjector.EntityIdIn(answered.Answer?.Body) is not { } entityId)
            {
                return;
            }

            var scene = new RegisteredScene(entityId, addressed.OnInstance);
            var identified = new Dictionary<string, RegisteredScene>(StringComparer.Ordinal);
            foreach (var name in library.Tree.Links.NamesIn(addressed.EntityFolder))
            {
                identified[name] = scene;
            }

            library.Tally.Add(
                await AttachAsync(addressed.CoveRoot, addressed.OnInstance, identified, ct)
                    .ConfigureAwait(false));
        }

        internal async Task LinkAsync(string folder, CancellationToken ct)
        {
            var registered =
                new Dictionary<string, RegisteredScene>(_registeredHere, StringComparer.Ordinal);
            _registeredHere.Clear();

            if (!acts || UnderAnUnreachableRoot(folder))
            {
                return;
            }

            library.Tally.Add(await LinkOneFolderAsync(folder, registered, ct).ConfigureAwait(false));
        }

        private bool UnderAnUnreachableRoot(string folder)
            => library.OutOfReach.Any(root => PathCandidateGuard.TailBelow(folder, root) is not null);

        // One folder, as the walk leaves it. The declared roots were read once for the whole walk rather
        // than once per folder. The files are the ones
        // the library owns there, so the cost follows what the reader holds rather than the size of the
        // directory, and the instance is never asked to walk a folder it would take minutes to answer
        // about.
        private async Task<ReflectOwnedRun> LinkOneFolderAsync(
            string folder, Dictionary<string, RegisteredScene> registered, CancellationToken ct)
        {
            if (registered.Count == 0)
            {
                return ReflectOwnedJob.Untaken;
            }

            var addressed = await aim.Address(folder, ct).ConfigureAwait(false);
            if (addressed.InstancePath is not { } onInstance)
            {
                return new ReflectOwnedRun(
                    ReflectOwnedRunOutcome.Completed,
                    0,
                    0,
                    FoldersNotAddressed: 1,
                    AddressRefusals: addressed.Refusal is { } refusal
                        ? [new FolderAddressRefusal(addressed.CoveRoot, refusal, addressed.Tried)]
                        : null);
            }

            return await AttachAsync(
                addressed.CoveRoot,
                onInstance,
                await library.IdentifyFiles(folder, registered, ct).ConfigureAwait(false),
                ct).ConfigureAwait(false);
        }

        // The files of one folder the instance can open, each already paired with the entry it belongs
        // to. What decides which entry a file reaches is settled by the caller: the instance reads a
        // studio and a date out of a file name, so a library whose names it cannot parse gets nothing
        // attached however certainly the library knows which entry the file is.
        private async Task<ReflectOwnedRun> AttachAsync(
            string coveRoot,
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
                .ComposedFilesAsync(
                    onInstance, identified, instanceRoots, library.ReadFile, ct)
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
                AddressedRoots: [coveRoot],
                EntriesLeftUnderAnotherRoot: leftUnderAnotherRoot,
                FilesAttached: filesAttached,
                FilesRefused: filesRefused);
        }
    }

    /// <summary>What one entity's build did, as the run's own tally carries it.</summary>
    /// <remarks>
    /// A build that made no folder names its root once: every entity under a root nothing can be
    /// written inside meets the same refusal, so a line per entity would say the same thing as many
    /// times as the library has entities.
    /// </remarks>
    /// <exception cref="ArgumentNullException"><paramref name="built"/> is null.</exception>
    internal static ReflectOwnedRun ReportedBuild(TreeBuild built, string coveRoot)
    {
        ArgumentNullException.ThrowIfNull(built);

        return ReflectOwnedJob.Untaken with
        {
            EntitiesGivenAFolder = built.EntityFolder is null ? 0 : 1,
            LinksMade = built.Linked,
            LinksAlreadyThere = built.AlreadyThere,
            LinksOnAnotherDevice = built.OnAnotherDevice,
            LinksRefused = built.Refused,
            RootsWithNoTree = built.EntityFolder is null ? [coveRoot] : null,
        };
    }

    // A relocation nothing was sent for leaves the registration as the offer classified it. A
    // declined one is a failure a reader acts on: that entity is recorded where none of its files
    // sit until a later run moves it.
    private static SyncRegistration Reported(SyncRegistration answered, TreeRelocation relocated)
        => relocated.Act switch
        {
            RelocationAct.Moved => answered with
            {
                Registration = SceneRegistration.Moved,
                Answer = relocated.Answer,
            },
            RelocationAct.Declined => answered with
            {
                Registration = SceneRegistration.Refused,
                Answer = relocated.Answer,
            },
            _ => answered,
        };

    // The figures of the pass a reader can act on. What was left still named elsewhere is every
    // healthy link in the tree, and what the pass could settle nothing about is retried by the next
    // run, so neither is a line.
    private static ReflectOwnedRun ReportedSweep(TreeSweep swept)
        => ReflectOwnedJob.Untaken with
        {
            NamesNotComposedHere = swept.NotComposedHere,
            LinksRemoved = swept.Removed,
            LinksWaiting = swept.WaitingToSettle,
        };

    private static async Task<SyncLibraryRun> RegisterAsync(
        SyncLibraryAiming aimed,
        ILibrarySceneIdentityPort identities,
        FolderLinking? linking,
        IReadOnlyList<string> rootOrder,
        IJobProgress progress,
        CancellationToken ct)
        => await SyncLibraryPlanner.RunAsync(
            new SyncLibrarySource(
                runCt => identities.SceneIdentitiesByFolder(aimed.Source, rootOrder, runCt),
                row => row.RemoteId ?? string.Empty,
                Registering(aimed, linking),
                Monitoring(aimed)),
            new SyncLibraryWalk(
                Offers: row => row.RemoteId is not null,
                FolderOf: row => row.Folder,
                LinkFolder: linking is null ? null : linking.LinkAsync),
            progress,
            ct).ConfigureAwait(false);

    // The run acts on the identifier inside the row the folder walk yields; a row carrying
    // none is skipped as a folder rather than a scene. The instance's own id for what it just
    // registered is kept against the identity the offer named, so a folder's files attach to the
    // entries Cove identified rather than to whatever the instance parsed out of their names.
    private static Func<LibrarySceneInFolder, CancellationToken, Task<SyncRegistration>> Registering(
        SyncLibraryAiming aimed, FolderLinking? linking)
    {
        var offer = aimed.RegisterScene;

        return async (row, ct) =>
        {
            var remoteId = Identifier(row);

            // The entry is registered on the root that reaches this scene's own files, at a folder
            // holding links to them where one could be built. A library spread over several volumes
            // cannot be registered on one root: a hard link cannot cross a filesystem, so the
            // import would copy the bytes instead.
            var placed = linking is null
                ? SceneInTree.Nowhere
                : await linking.PlaceAsync(row.Folder, remoteId, ct).ConfigureAwait(false);

            var answered = await offer(remoteId, placed.Placement, ct).ConfigureAwait(false);

            // Where the instance records a scene it already holds follows that scene's files, and
            // only once the folder and its links exist: the instance rewrites its own file records to
            // the new folder without reading it. A scene this run built no folder for is left
            // registered where it is. A scene that moved is reported as moved rather than as
            // already held.
            if (placed.Addressed is not null
                && answered.Registration is SceneRegistration.AlreadyHeld)
            {
                answered = Reported(
                    answered,
                    await aimed.Relocate(remoteId, placed.Placement, ct).ConfigureAwait(false));
            }

            // A scene in the tree attaches from its own folder in this run. One left outside it is
            // held for the library folder's own pass, which attaches as the walk leaves the folder.
            if (linking is not null && placed.Addressed is { } addressed)
            {
                await linking.AttachInTreeAsync(addressed, answered, ct).ConfigureAwait(false);
            }
            else
            {
                linking?.Registered(remoteId, answered);
            }

            return answered;
        };
    }

    private static Func<LibrarySceneInFolder, SyncRegistration, CancellationToken,
        Task<SceneMonitorTally>>? Monitoring(SyncLibraryAiming aimed)
        => aimed.Monitor is { } monitor
            ? (row, answered, ct) => monitor(Identifier(row), answered, ct)
            : null;

    private static string Identifier(LibrarySceneInFolder row)
        => row.RemoteId
            ?? throw new InvalidOperationException(
                "A row naming a folder and no scene reached the offer.");
}
