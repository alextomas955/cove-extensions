using WhisparrSync.Addressing;
using WhisparrSync.Contracts;
using WhisparrSync.Identity;
using WhisparrSync.Library;
using WhisparrSync.Monitoring;
using WhisparrSync.Paths;
using WhisparrSync.Refusals;
using WhisparrSync.Whisparr;
using CoreJobProgress = Cove.Core.Interfaces.IJobProgress;

namespace WhisparrSync.Linking;

/// <summary>What a run links files with, against the Whisparr it is about.</summary>
internal sealed class LinkAiming(
    FolderAddressPort addressing,
    LibrarySceneIdentityPort library,
    LibraryRoots roots,
    HeldEntityReader entities,
    PerformerLister performers,
    WhisparrTargets targets,
    TimeProvider clock)
{
    // How often the instance's command list is read again while it reads an entity's catalogue.
    private static readonly TimeSpan CatalogueReadPoll = TimeSpan.FromSeconds(5);

    internal const string NothingLinked = "No files were linked.";

    internal static string NothingLinkedSentence(bool markListed)
        => markListed
            ? "No files were linked and the older scenes were not monitored."
            : NothingLinked;

    internal async Task<EntityLinkAiming?> AtAsync(
        string? checkedAddress, string nothingLinked, CancellationToken ct)
        => await targets.ResolveForRunAsync(checkedAddress, ct).ConfigureAwait(false) is { } target
            ? For(target, nothingLinked)
            : null;

    // The one statement of an entity's run, reached by the entity's own run and by a selection's
    // per-entity step alike, so a selection cannot behave differently from a click.
    internal EntityLinkAiming For(WhisparrTarget target, string nothingLinked)
    {
        if (target.Source is not { } source)
        {
            throw new InvalidOperationException(nothingLinked + " " + RunRefusal.SourceNotRead);
        }

        return new EntityLinkAiming(
            source,
            AimedAt(target),
            TreeFor(source),
            ReadingHeldScenesThrough(target),
            MovingHeldScenesThrough(target),
            ReadingFilesThrough(target),
            (entity, progress, waitCt) => WaitForCatalogueReadAsync(
                entity, target, progress, waitCt),
            (entity, listCt) => performers.ListForEntityAsync(entity, target, listCt))
        {
            Unanswered = target.Unanswered,
        };
    }

    // The one statement of the work, reached by the entity's own run and by a selection's
    // per-entity step alike, so a selection cannot behave differently from a click.
    internal ReflectOwnedAiming AimedAt(WhisparrTarget target)
        => new(
            (folder, addressCt) => addressing.AddressAsync(target.Instance, folder, addressCt),
            async (files, attachCt) => target.Counted(
                await target.Instance.AttachOwnedFilesAsync(files, attachCt).ConfigureAwait(false)),
            async (entityId, readCt) => target.Counted(
                await target.Instance.ReadRecordedFilesAsync(entityId, readCt).ConfigureAwait(false)));

    // One step per run: it remembers which library roots it has already written the host's ignore file
    // at, so a run over a library of scenes writes one per root rather than one per scene.
    internal TreeAiming TreeFor(MetadataSource source)
        => new(
            roots.Read(),
            new TreeReconcileStep(),
            (remoteId, coveRoot, ct) =>
                library.SceneFilePathsUnder(remoteId, source, coveRoot, ct));

    // Null where nothing says whether the instance holds the scene, which is not the instance stating
    // that it holds no entry.
    internal static Func<string, CancellationToken, Task<SceneOnInstance?>> ReadingHeldScenesThrough(
        WhisparrTarget target)
        => async (remoteId, ct) => target.Counted(
            await target.Instance.ReadSceneByRemoteIdAsync(remoteId, ct).ConfigureAwait(false)).Value;

    internal static Func<SceneOnInstance, EntityPlacement, CancellationToken, Task<TreeRelocation>>
        MovingHeldScenesThrough(WhisparrTarget target)
        => async (held, intended, ct) =>
        {
            if (held.InstanceId is not { } sceneId)
            {
                return TreeRelocation.NothingToCompare;
            }

            return await TreeRelocationStep.RelocateAsync(
                held.Path,
                intended,
                async (root, folder, moveCt) => target.Counted(
                    await target.Instance.MoveEntityFolderAsync(sceneId, root, folder, moveCt)
                        .ConfigureAwait(false)),
                ct).ConfigureAwait(false);
        };

    internal static Func<string, CancellationToken, Task<WhisparrAnswer<FileReading>>> ReadingFilesThrough(
        WhisparrTarget target)
        => async (path, ct) => target.Counted(
            await target.Instance.ReadFileAsync(path, ct).ConfigureAwait(false));

    // The instance makes an entity's scene entries by reading its catalogue, which an add starts and
    // which takes a while on a large entity. A run started before that read ends finds no entry for the
    // scenes it has not reached yet. This only reads the command list: it never starts a read, so an
    // entity the instance already holds costs nothing but the one list read. A list that cannot be
    // read ends the wait rather than holding the run.
    private async Task WaitForCatalogueReadAsync(
        MonitoredEntity entity,
        WhisparrTarget target,
        CoreJobProgress? progress,
        CancellationToken ct)
    {
        var reading = await entities.ReadAsync(entity.Kind, entity.CoveId, target, ct).ConfigureAwait(false);
        if (reading.Value is not { } held)
        {
            return;
        }

        while ((await target.Instance.IsCatalogueReadPendingAsync(entity.Kind, held.EntityId, ct)
                   .ConfigureAwait(false)).Value.GetValueOrDefault())
        {
            progress?.Report(0d, WaitingForCatalogueSentence(entity.Kind));
            await Task.Delay(CatalogueReadPoll, clock, ct).ConfigureAwait(false);
        }
    }

    private static string WaitingForCatalogueSentence(WhisparrEntityKind kind)
        => kind == WhisparrEntityKind.Performer
            ? "Waiting for Whisparr to finish reading this performer's scene list."
            : "Waiting for Whisparr to finish reading this studio's scene list.";
}
