using Cove.Core.Interfaces;
using Cove.Extensions.Shared;
using Microsoft.Extensions.DependencyInjection;
using WhisparrSync.Adding;
using WhisparrSync.Addressing;
using WhisparrSync.Contracts;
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
/// <remarks><c>HoldsALink</c> is false where no file of the entity could be linked into it.</remarks>
internal sealed record AddressedTree(
    string CoveRoot, string EntityFolder, string OnInstance, bool HoldsALink);

// A null Addressed is a scene registered the way it was before this product built folders. The
// placement still carries a root, so nothing about that path changes. Unread is a scene with no
// folder because the instance's answer about its path could not be read.
internal sealed record SceneInTree(
    EntityPlacement Placement, AddressedTree? Addressed, bool Unread = false)
{
    // The one library path the scene is in, as the instance spells it, where no root folder reaches
    // it. Null otherwise.
    internal IReadOnlyList<string>? LibraryPathsWithNoRootFolder { get; init; }

    internal static SceneInTree Nowhere { get; } = new(EntityPlacement.Nowhere, null);
}

// Resolved when the run starts, not when it was enqueued: the instance can change the profile and
// the root at any time. Source is the metadata source the instance identifies scenes by, which the
// library's identifiers are read in. RegisterScene is given no placement for a scene whose files no
// root folder reaches, and then adds nothing. Link carries the same aim an entity's own reflect-owned
// run is given. RunWide is what an add names where no file decides a root folder. Relocate
// moves where the instance records one entity to the folder this run built for it. IdentifyFiles
// pairs the files of one folder with the instance ids the run registered for them, by file name.
internal sealed record SyncLibraryAiming(
    MetadataSource Source,
    RunWideAdd RunWide,
    Func<string, EntityPlacement?, CancellationToken, Task<SyncRegistration>> RegisterScene,
    Func<string, SyncRegistration, CancellationToken, Task<SceneMonitorTally>>? Monitor,
    ReflectOwnedAiming Link,
    IReadOnlyList<string> RootOrder,
    IReadOnlyList<string> OutOfReach,
    TreeAiming Tree,
    TreeSweepStep Sweep,
    LinkTally Tally,
    Func<string, SyncRegistration, EntityPlacement, CancellationToken, Task<TreeRelocation>> Relocate,
    Func<string, IReadOnlyDictionary<string, RegisteredScene>, CancellationToken,
        Task<IReadOnlyDictionary<string, RegisteredScene>>> IdentifyFiles,
    Func<string, CancellationToken, Task<WhisparrResponse?>> ReadFile);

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

    // Runs as System: the job carries no principal, and Cove's filters answer an anonymous reader
    // zero rows and no error, so the library would read as empty. The identifier stream is a
    // factory, never a collection: the planner walks it twice and libraries reach millions of
    // files. The host's batching helper materializes its unit sequence before the first request, so
    // it is not used.
    internal static Task<SyncLibraryRun> RunAsync(
        IServiceScopeFactory scopes,
        Func<IServiceProvider, CancellationToken, Task<SyncLibraryAiming>> aiming,
        IJobProgress progress,
        CancellationToken ct)
    {
        ArgumentNullException.ThrowIfNull(scopes);
        ArgumentNullException.ThrowIfNull(aiming);
        ArgumentNullException.ThrowIfNull(progress);

        return RunAsSystem.RunInSystemScopeAsync(scopes, async services =>
        {
            var aimed = await aiming(services, ct).ConfigureAwait(false);
            var identities = services.GetRequiredService<ILibrarySceneIdentityPort>();

            // A folder is linked as the walk leaves it, so files attach from the first folder
            // rather than after the whole library is offered, and a stop keeps what it linked.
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
                services.GetRequiredService<ICoveLibraryPort>().ReadLibraryRoots(),
                registered.Outcome
                    is not (SyncLibraryRunOutcome.Cancelled or SyncLibraryRunOutcome.StoppedAnswering),
                ct)));

            if (registered.Outcome is not SyncLibraryRunOutcome.NothingToRegister
                && (aimed.Tally.Total.LeftFilesUnlinked || registered.MonitorRefused > 0))
            {
                ReflectOwnedJob.ReportUnfinished(progress);
            }

            progress.SetSummary(SummaryOf(registered, aimed.Monitor is not null, aimed.Tally));

            return registered;
        });
    }

    internal static string SummaryOf(SyncLibraryRun run, bool monitoring, LinkTally linked)
    {
        ArgumentNullException.ThrowIfNull(linked);

        return string.Join(
            ' ',
            SyncLibraryPlanner.SummaryOf(run, monitoring),
            ReflectOwnedJob.SummaryOf(linked.Total));
    }

    // A declared-root list that could not be read gives one carrying that fact and attaching
    // nothing, an import made without the comparison copying the bytes rather than linking. The
    // roots are read once here, not per folder.
    private static async Task<FolderLinking> LinkingThrough(
        IServiceProvider services, SyncLibraryAiming aimed, CancellationToken ct)
    {
        var aim = aimed.Link;
        var instanceRoots = await services.GetRequiredService<ReportedRootPort>()
            .ReadAsync(ct).ConfigureAwait(false);

        if (instanceRoots is null)
        {
            aimed.Tally.Add(ReflectOwnedJob.RootsUnread);
        }

        var acts = instanceRoots is not null;
        return new FolderLinking(
            aim,
            acts,
            aimed,
            new SceneTreeLinking(
                aim,
                instanceRoots ?? [],
                acts,
                aimed.Tree,
                aimed.Tally,
                aimed.ReadFile,
                aimed.RunWide));
    }

    // Carries the total across a walk rather than one per folder, so the run states one line
    // however many folders it passed. What the walk registered in the folder it is inside is held
    // by the identity Cove knows each scene by and dropped as the walk leaves, so it holds one
    // entry per scene in one directory and nothing more.
    private sealed class FolderLinking(
        ReflectOwnedAiming aim,
        bool acts,
        SyncLibraryAiming library,
        SceneTreeLinking tree)
    {
        private readonly Dictionary<string, RegisteredScene> _registeredHere =
            new(StringComparer.Ordinal);

        internal SceneTreeLinking Tree => tree;

        // The id the instance answered with, against the identity the offer named. A refusal carries
        // no id and is not held, so a file of that scene is left to the instance's own reading.
        internal void Registered(string remoteId, SyncRegistration answered)
        {
            ArgumentNullException.ThrowIfNull(answered);

            if (EntryToAttachTo(answered) is { } entry)
            {
                _registeredHere[remoteId] = entry;
            }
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
            => library.OutOfReach.Any(root => PathCandidateGuard.IsAtOrBelow(folder, root));

        // One folder, as the walk leaves it. The declared roots were read once for the whole walk
        // rather than once per folder. The files are the ones the library owns there, so the cost
        // follows what the reader holds rather than the size of the directory, and the instance is
        // never asked to walk a folder it would take minutes to answer about.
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

            return (await tree.AttachAsync(
                onInstance,
                await library.IdentifyFiles(folder, registered, ct).ConfigureAwait(false),
                ct).ConfigureAwait(false)).Run;
        }
    }

    // The entry a scene's files attach to, by the instance's own id for it. A held scene that did
    // not move has no answer naming its entry. Its row names it, and is used only where the row
    // records no file.
    private static RegisteredScene? EntryToAttachTo(SyncRegistration answered)
    {
        if (MonitoringProjector.EntityIdIn(answered.Answer?.Body) is { } entityId)
        {
            return new RegisteredScene(entityId, MonitoringProjector.PathIn(answered.Answer?.Body));
        }

        return answered.Held is { HasFile: false, InstanceId: { } heldId } held
            ? new RegisteredScene(heldId, held.Path)
            : null;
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
            EntitiesGivenAFolder = built.Created ? 1 : 0,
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
                Registration = relocated.Answer?.Outcome() is MonitorRefusalKind.InstanceRefused
                    ? SceneRegistration.Refused
                    : SceneRegistration.Unanswered,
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
        FolderLinking linking,
        IReadOnlyList<string> rootOrder,
        IJobProgress progress,
        CancellationToken ct)
        => await SyncLibraryPlanner.RunAsync(
            new SyncLibrarySource(
                runCt => identities.SceneIdentitiesByFolder(aimed.Source, rootOrder, null, runCt),
                row => row.RemoteId ?? string.Empty,
                Registering(aimed, linking),
                Monitoring(aimed)),
            new SyncLibraryWalk(
                Offers: row => row.RemoteId is not null,
                FolderOf: row => row.Folder,
                LinkFolder: linking.LinkAsync),
            progress,
            ct).ConfigureAwait(false);

    // The run acts on the identifier inside the row the folder walk yields; a row carrying
    // none is skipped as a folder rather than a scene. The instance's own id for what it just
    // registered is kept against the identity the offer named, so a folder's files attach to the
    // entries Cove identified rather than to whatever the instance parsed out of their names.
    private static Func<LibrarySceneInFolder, CancellationToken, Task<SyncRegistration>> Registering(
        SyncLibraryAiming aimed, FolderLinking linking)
    {
        var offer = aimed.RegisterScene;

        return async (row, ct) =>
        {
            var remoteId = Identifier(row);

            // The entry is registered on the root that reaches this scene's own files, at a folder
            // holding links to them where one could be built. A library spread over several volumes
            // cannot be registered on one root: a hard link cannot cross a filesystem, so the
            // import would copy the bytes instead.
            var placed = await linking.Tree.PlaceAsync(row.Folder, remoteId, ct)
                .ConfigureAwait(false);

            // Whisparr copies a file it cannot link, so none of these files reaches it.
            if (placed.LibraryPathsWithNoRootFolder is { } noRootFolder)
            {
                aimed.Tally.Add(
                    ReflectOwnedJob.Untaken with { LibraryPathsWithNoRootFolder = noRootFolder });
                return await offer(remoteId, null, ct).ConfigureAwait(false);
            }

            var answered = await offer(remoteId, placed.Placement, ct).ConfigureAwait(false);

            // Where the instance records a scene it already holds follows that scene's files, and
            // only once the folder and its links exist: the instance rewrites its own file records to
            // the new folder without reading it. A scene this run built no folder for is left
            // registered where it is. A scene that moved is reported as moved rather than as
            // already held. A folder with no link in it is not moved to: the instance deletes its
            // record of a file when the folder holds none.
            if (placed.Addressed is { HoldsALink: true }
                && answered.Registration is SceneRegistration.AlreadyHeld)
            {
                answered = Reported(
                    answered,
                    await aimed.Relocate(remoteId, answered, placed.Placement, ct).ConfigureAwait(false));
            }

            // A scene in the tree attaches from its own folder in this run. One left outside it is
            // held for the library folder's own pass, which attaches as the walk leaves the folder.
            // Where the instance did not take the move, its entry can still be at another folder, so it
            // gets no file from this one.
            if (placed.Addressed is { } addressed)
            {
                if (addressed.HoldsALink
                    && answered.Registration
                        is not (SceneRegistration.Refused or SceneRegistration.Unanswered)
                    && EntryToAttachTo(answered) is { } entry)
                {
                    await linking.Tree.AttachInTreeAsync(addressed, entry.EntityId, null, null, ct)
                        .ConfigureAwait(false);
                }
            }
            else
            {
                linking.Registered(remoteId, answered);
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
