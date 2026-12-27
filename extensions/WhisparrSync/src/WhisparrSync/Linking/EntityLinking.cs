using Microsoft.EntityFrameworkCore;
using WhisparrSync.Addressing;
using WhisparrSync.Contracts;
using WhisparrSync.Identity;
using WhisparrSync.Jobs;
using WhisparrSync.Library;
using WhisparrSync.Monitoring;
using WhisparrSync.Whisparr;
using IJobProgress = Cove.Core.Interfaces.IJobProgress;

namespace WhisparrSync.Linking;

/// <summary>Links the files of one studio or performer.</summary>
/// <remarks>
/// A press on one entity and a selection of several both go through here, so a selection cannot behave
/// differently from a click.
/// </remarks>
internal sealed class EntityLinking(
    ReportedRootPort reportedRoots,
    LibrarySceneIdentityPort library,
    EntityFiles files,
    HeldEntityReader entities,
    PerformerLister performers,
    SceneHandOver scenes,
    TimeProvider clock)
{
    // How often Whisparr's command list is read again while it reads an entity's catalogue.
    private static readonly TimeSpan CatalogueReadPoll = TimeSpan.FromSeconds(5);

    // The target is null where no Whisparr is connected any more.
    internal async Task<LinkRun> RunAsync(
        LinkTarget? target, MonitoredEntity entity, IJobProgress progress, CancellationToken ct)
    {
        if (target is null)
        {
            return new LinkRun();
        }

        if (await reportedRoots.ReadAsync(ct).ConfigureAwait(false) is not { } instanceRoots)
        {
            return LinkRun.RootsUnread;
        }

        var pass = new LinkPass(target, instanceRoots, new LinkTally());
        try
        {
            await WaitForCatalogueReadAsync(target.Whisparr, entity, progress, ct).ConfigureAwait(false);
            var anyScene = await HandOverEachAsync(pass, entity, ct).ConfigureAwait(false);
            pass.Tally.Add(await performers.ListForEntityAsync(entity, target.Whisparr, ct).ConfigureAwait(false));

            if (!anyScene
                && await files.FilesOf(entity.Kind, entity.CoveId).AnyAsync(ct).ConfigureAwait(false))
            {
                pass.Tally.Add(new LinkRun { NoIdentifiedScene = true });
            }
        }
        catch (OperationCanceledException) when (ct.IsCancellationRequested)
        {
            return pass.Tally.Total with { Ending = RunEnding.Cancelled };
        }
        catch (WhisparrStoppedAnsweringException)
        {
            return pass.Tally.Total with { Ending = RunEnding.StoppedAnswering };
        }

        return pass.Tally.Total;
    }

    // Whether the entity has a scene with an ID and a file.
    private async Task<bool> HandOverEachAsync(LinkPass pass, MonitoredEntity entity, CancellationToken ct)
    {
        var anyScene = false;
        await foreach (var scene in library
            .SceneIdentitiesByFolder(pass.Target.Source, [], entity, ct)
            .WithCancellation(ct)
            .ConfigureAwait(false))
        {
            if (scene.Folder is not { } folder)
            {
                continue;
            }

            anyScene = true;
            pass.Whisparr.Unanswered.ThrowIfStopped();
            await scenes.HandOverAsync(pass, folder, scene.RemoteId, onlyFile: null, ct).ConfigureAwait(false);
        }

        return anyScene;
    }

    // Whisparr makes an entity's scene entries by reading its catalogue, which an add starts and which
    // takes a while on a large entity. A run started before that read ends finds no entry for the scenes
    // it has not reached yet. This only reads the command list and never starts a read. A list that
    // cannot be read ends the wait rather than holding the run.
    private async Task WaitForCatalogueReadAsync(
        WhisparrTarget target, MonitoredEntity entity, IJobProgress progress, CancellationToken ct)
    {
        var reading = await entities.ReadAsync(entity.Kind, entity.CoveId, target, ct).ConfigureAwait(false);
        if (reading.Value is not { } held)
        {
            return;
        }

        while ((await target.Instance.IsCatalogueReadPendingAsync(entity.Kind, held.EntityId, ct)
                   .ConfigureAwait(false)).Value.GetValueOrDefault())
        {
            progress.Report(0d, WaitingForCatalogueSentence(entity.Kind));
            await Task.Delay(CatalogueReadPoll, clock, ct).ConfigureAwait(false);
        }
    }

    private static string WaitingForCatalogueSentence(WhisparrEntityKind kind)
        => kind == WhisparrEntityKind.Performer
            ? "Waiting for Whisparr to finish reading this performer's scene list."
            : "Waiting for Whisparr to finish reading this studio's scene list.";
}
