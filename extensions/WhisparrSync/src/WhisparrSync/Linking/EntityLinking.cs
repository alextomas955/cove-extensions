using Microsoft.EntityFrameworkCore;
using WhisparrSync.Deleting;
using WhisparrSync.Identity;
using WhisparrSync.Library;

using IJobProgress = Cove.Core.Interfaces.IJobProgress;

namespace WhisparrSync.Linking;

internal sealed class EntityLinking(
    LinkAiming aiming,
    LibrarySceneIdentityPort library,
    EntityFiles files,
    DownloadedMoviePort movies,
    PerformerLister performers,
    SceneHandOver scenes,
    CatalogueReadWait catalogueRead)
{
    internal Task<LinkRun> RunAsync(
        LinkTarget? target, MonitoredEntity entity, IJobProgress progress, CancellationToken ct)
        => aiming.RunAsync(target, pass => LinkAsync(pass with { Progress = progress }, entity, progress, ct), ct);

    private async Task LinkAsync(
        LinkPass pass, MonitoredEntity entity, IJobProgress progress, CancellationToken ct)
    {
        await catalogueRead.RunAsync(pass.Whisparr, entity, progress, ct).ConfigureAwait(false);
        var anyScene = await scenes.HandOverEachAsync(pass, () => IdentitiesWithAFile(pass, entity, ct), ct)
            .ConfigureAwait(false);
        pass.Tally.Add(await performers.ListForEntityAsync(entity, pass.Whisparr, ct).ConfigureAwait(false));

        if (!anyScene
            && await files.FilesOf(entity.Kind, entity.CoveId)
                .AnyAsync(file => !movies.VideoIds.Any(movie => movie == file.VideoId), ct)
                .ConfigureAwait(false))
        {
            pass.Tally.Add(new LinkRun { NoIdentifiedScene = true });
        }
    }

    private IAsyncEnumerable<string> IdentitiesWithAFile(LinkPass pass, MonitoredEntity entity, CancellationToken ct)
        => library.SceneIdentitiesByFolder(pass.Target.Source, [], entity, ct)
            .Where(scene => scene.Folder is not null)
            .Select(scene => scene.RemoteId);
}
