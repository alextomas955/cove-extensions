using System.Diagnostics;
using System.Globalization;
using WhisparrSync.Adding;
using WhisparrSync.Addressing;
using WhisparrSync.Jobs;
using WhisparrSync.Library;
using WhisparrSync.Linking;
using WhisparrSync.LinkTree;
using WhisparrSync.Whisparr;
using IJobProgress = Cove.Core.Interfaces.IJobProgress;
using JobUnitOutcome = Cove.Core.Interfaces.JobUnitOutcome;

namespace WhisparrSync.Syncing;

/// <summary>Offers every scene of the library to Whisparr and links its files.</summary>
/// <remarks>
/// What is kept about a scene is its place in a count. The rows of the library read are held until the
/// sync ends. <see cref="LibrarySceneIdentityPort"/> says why.
/// <para>
/// Whether Whisparr has a scene already is its own answer for that scene, so a second sync adds nothing
/// twice. A refusal never ends the sync.
/// </para>
/// </remarks>
internal sealed class SyncLibraryWalk(
    LibrarySceneIdentityPort library,
    SceneTreeLinking scenes,
    FolderAddressPort addressing,
    ReportedRootPort reportedRoots,
    TreeSweepStep sweep)
{
    internal async Task<SyncLibraryRun> RunAsync(
        SyncLibraryAim aim, IJobProgress progress, CancellationToken ct)
    {
        // Without the root folders nothing is linked, because an import made without comparing them can
        // copy the files. The scenes are still added.
        var instanceRoots = await reportedRoots.ReadAsync(ct).ConfigureAwait(false);
        var pass = new LinkPass(aim.Target, instanceRoots ?? [], new LinkTally());
        if (instanceRoots is null)
        {
            pass.Tally.Add(LinkRun.RootsUnread);
        }

        var walked = new Walked(aim, pass, Links: instanceRoots is not null);
        var ending = RunEnding.Reached;
        try
        {
            await OfferEachAsync(walked, progress, ct).ConfigureAwait(false);
        }
        catch (OperationCanceledException) when (ct.IsCancellationRequested)
        {
            ending = RunEnding.Cancelled;
        }
        catch (WhisparrStoppedAnsweringException)
        {
            ending = RunEnding.StoppedAnswering;
        }

        progress.SetSummary(walked.Ended(ending).ScenesSummary);
        if (ending is RunEnding.Reached)
        {
            pass.Tally.Add(LinksTakenBack(ct));
        }

        var run = walked.Ended(ending);
        if (run.LeftWorkUndone)
        {
            RunReport.ReportLinking(progress, JobUnitOutcome.Failed);
        }
        else if (ending is RunEnding.Reached && !run.NothingToRegister)
        {
            RunReport.ReportLinking(progress, JobUnitOutcome.Succeeded);
        }

        progress.SetSummary(run.Summary);
        return run;
    }

    // Cove wants this order: the number of units, the units, and the summary last. It works out no
    // fraction for a job that declares zero, so an empty library declares nothing. It keeps the state of a
    // unit until the unit is disposed.
    //
    // The library is read twice, to count and to offer. One stream answers both, because some of its rules
    // are applied after the query, and a count in the database would differ.
    private async Task OfferEachAsync(Walked walked, IJobProgress progress, CancellationToken ct)
    {
        ct.ThrowIfCancellationRequested();

        var total = await Scenes(walked.Aim, ct).CountAsync(ct).ConfigureAwait(false);
        if (total == 0)
        {
            return;
        }

        // The linking has the last unit.
        progress.DeclareUnitCount(total + 1);

        // The files of a folder are attached when the walk leaves it, so their scenes are registered by
        // then. A stop keeps the folders before it.
        string? inside = null;
        await foreach (var scene in Scenes(walked.Aim, ct).WithCancellation(ct).ConfigureAwait(false))
        {
            ct.ThrowIfCancellationRequested();
            if (inside is not null
                && scene.Folder is not null
                && !string.Equals(inside, scene.Folder, StringComparison.Ordinal))
            {
                await LinkFolderAsync(walked, inside, ct).ConfigureAwait(false);
            }

            inside = scene.Folder ?? inside;
            walked.Offered++;
            var line = string.Create(
                CultureInfo.InvariantCulture, $"Scene {walked.Offered:N0} of {total:N0}");
            using var unit = progress.StartUnit(scene.RemoteId, line);

            var answered = await RegisterAsync(walked, scene, ct).ConfigureAwait(false);
            walked.Scenes.Record(answered.Registration);

            // The others have no entry in Whisparr that is known to be there.
            if (walked.Aim.AlsoMonitor
                && answered.Registration
                    is SceneRegistration.Registered or SceneRegistration.AlreadyHeld or SceneRegistration.Moved)
            {
                walked.Monitoring = walked.Monitoring.Plus(
                    await OwnedSceneOffer.MonitorAsync(
                            walked.Aim.Target.Whisparr, scene.RemoteId, answered, ct)
                        .ConfigureAwait(false));
            }

            unit.Complete(RegistrationTally.UnitOutcomeOf(answered.Registration), line);
        }

        if (inside is not null)
        {
            await LinkFolderAsync(walked, inside, ct).ConfigureAwait(false);
        }
    }

    // The library paths Whisparr reaches come first, so a library it reaches only in part still links
    // something early.
    private IAsyncEnumerable<LibrarySceneInFolder> Scenes(SyncLibraryAim aim, CancellationToken ct)
        => library.SceneIdentitiesByFolder(aim.Target.Source, aim.RootOrder, within: null, ct);

    private async Task<SyncRegistration> RegisterAsync(
        Walked walked, LibrarySceneInFolder scene, CancellationToken ct)
    {
        var (aim, pass, links) = walked;
        var remoteId = scene.RemoteId;
        var placed = links && scene.Folder is { } folder
            ? await scenes.PlaceAsync(pass, folder, remoteId, onlyFile: null, ct).ConfigureAwait(false)
            : SceneInTree.Nowhere;

        // Whisparr copies a file it cannot link, so a scene in this library path is not added.
        if (placed.LibraryPathWithNoRootFolder is { } libraryPath)
        {
            pass.Tally.Add(new LinkRun { LibraryPathsWithNoRootFolder = [libraryPath] });
            return await OwnedSceneOffer.OfferAsync(
                pass.Whisparr, aim.RunWide, remoteId, placement: null, ct).ConfigureAwait(false);
        }

        var answered = await OwnedSceneOffer.OfferAsync(
            pass.Whisparr, aim.RunWide, remoteId, placed.Placement, ct).ConfigureAwait(false);

        // A scene with no folder of its own waits for the walk to leave its library folder.
        if (placed.Addressed is not { } addressed)
        {
            if (links && scene.Folder is not null && EntryToAttachTo(answered) is { } outside)
            {
                walked.RegisteredHere[remoteId] = outside;
            }

            return answered;
        }

        // Whisparr deletes its record of a file when the folder it is told to use holds none.
        if (!addressed.HoldsALink)
        {
            return answered;
        }

        if (answered.Registration is SceneRegistration.AlreadyHeld)
        {
            answered = await MovedAsync(pass, remoteId, answered, addressed, ct).ConfigureAwait(false);
        }

        // An entry that did not move can still be at another folder, so it gets no file from this one.
        if (answered.Registration is not (SceneRegistration.Refused or SceneRegistration.Unanswered)
            && EntryToAttachTo(answered) is { } entry)
        {
            await FolderImport.SceneFolderAsync(pass, addressed, entry.EntityId, heldFile: null, onlyFile: null, ct)
                .ConfigureAwait(false);
        }

        return answered;
    }

    // Where the add's own refusal said that Whisparr has the scene, one read answers the folder it is
    // recorded at. A move that did not happen is a failure of the scene: Whisparr has it where none of its
    // files are, until a later sync moves it.
    private async Task<SyncRegistration> MovedAsync(
        LinkPass pass,
        string remoteId,
        SyncRegistration answered,
        AddressedTree addressed,
        CancellationToken ct)
    {
        var target = pass.Whisparr;
        var held = answered.Held ?? target.Counted(
            await target.Instance.ReadSceneByRemoteIdAsync(remoteId, ct).ConfigureAwait(false)).Value;
        if (held is null)
        {
            return answered;
        }

        var relocated = await HeldSceneMover.MoveAsync(target, held, addressed, ct).ConfigureAwait(false);
        if (relocated.Act is RelocationAct.Moved or RelocationAct.AlreadyThere)
        {
            pass.Tally.Add(new LinkRun
            {
                LinksRemoved = sweep.SweepLeftBehind(remoteId, addressed.EntityFolder, pass.Target.CoveRoots),
            });
        }

        return relocated.Act switch
        {
            RelocationAct.Moved => answered with
            {
                Registration = SceneRegistration.Moved,
                Entry = relocated.Answer?.Value,
            },
            RelocationAct.Declined => answered with
            {
                Registration = relocated.Refused ? SceneRegistration.Refused : SceneRegistration.Unanswered,
                Entry = null,
            },
            RelocationAct.AlreadyThere or RelocationAct.NothingToCompare => answered,
            _ => throw new UnreachableException(),
        };
    }

    // The entry that a scene's files go to, by Whisparr's own number for it. A scene Whisparr had already
    // is named by its row, and only where that row records no file.
    private static RegisteredScene? EntryToAttachTo(SyncRegistration answered)
        => answered switch
        {
            { Entry: { } entry } => entry,
            { Held: { HasFile: false, InstanceId: { } heldId } held } => new RegisteredScene(heldId, held.Path),
            _ => null,
        };

    // The files the library has in one folder, given to the entries registered while the walk was in it.
    // Paired by name, because Whisparr attaches nothing from a library whose file names it cannot parse. A
    // folder with no path in Whisparr adds no reason here: the placing of its scenes gave one already.
    private async Task LinkFolderAsync(Walked walked, string folder, CancellationToken ct)
    {
        var (aim, pass, links) = walked;
        if (links
            && walked.RegisteredHere.Count > 0
            && (await addressing.AddressAsync(pass.Whisparr.Instance, folder, ct).ConfigureAwait(false))
                .InstancePath is { } onInstance)
        {
            var byName = new Dictionary<string, RegisteredScene>(StringComparer.Ordinal);
            await foreach (var file in library.FileIdentitiesIn(folder, aim.Target.Source, ct)
                .WithCancellation(ct)
                .ConfigureAwait(false))
            {
                if (walked.RegisteredHere.TryGetValue(file.RemoteId, out var entry))
                {
                    byName[file.FileName] = entry;
                }
            }

            await FolderImport.FilesAsync(pass, onInstance, byName, ct).ConfigureAwait(false);
        }

        walked.RegisteredHere.Clear();
    }

    private LinkRun LinksTakenBack(CancellationToken ct)
    {
        var swept = sweep.Sweep(ct);
        return new LinkRun
        {
            NamesNotComposedHere = swept.NotComposedHere,
            LinksRemoved = swept.Removed,
            LinksWaiting = swept.WaitingToSettle,
        };
    }

    // What one walk has done so far. RegisteredHere holds the entries of the folder the walk is in.
    private sealed record Walked(SyncLibraryAim Aim, LinkPass Pass, bool Links)
    {
        internal int Offered { get; set; }

        internal RegistrationTally Scenes { get; } = new();

        internal SceneMonitorTally Monitoring { get; set; }

        internal Dictionary<string, RegisteredScene> RegisteredHere { get; } = new(StringComparer.Ordinal);

        internal SyncLibraryRun Ended(RunEnding ending)
            => new(ending, Offered, Scenes, Aim.AlsoMonitor ? Monitoring : null, Pass.Tally.Total);
    }
}
