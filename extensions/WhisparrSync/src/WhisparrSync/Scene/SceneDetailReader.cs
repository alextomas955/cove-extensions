using Cove.Core.Auth;
using WhisparrSync.Api;
using WhisparrSync.Connection;
using WhisparrSync.Contracts;
using WhisparrSync.Deleting;
using WhisparrSync.Library;
using WhisparrSync.Whisparr;

namespace WhisparrSync.Scene;

internal sealed class SceneDetailReader(
    WhisparrTargets targets,
    SceneReader scenes,
    DownloadedMoviePort movies,
    EntityFiles files,
    ICurrentPrincipalAccessor principal)
{
    // A scene's state tests the exclusion first, so an unread exclusion list would let an excluded
    // scene read as monitored. A list that did not arrive therefore refuses the whole read.
    internal async Task<SceneDetailView> ReadAsync(int coveId, CancellationToken ct)
    {
        var connected = await targets.ResolveAsync(ct).ConfigureAwait(false);

        // First, because a movie stays one where the user gave its video the id of a scene.
        if ((await movies.OfVideosAsync([coveId], ct).ConfigureAwait(false)).GetValueOrDefault(coveId) is { } movie)
        {
            return await ReadMovieAsync(movie, connected, ct).ConfigureAwait(false) with
            {
                ItemType = VideoItemType.Movie,
            };
        }

        var (resolved, refusal) = await scenes.ResolveAsync(coveId, connected, ct).ConfigureAwait(false);
        if (resolved is not (var target, var remoteId))
        {
            return NothingWasSent(refusal) with { Source = connected?.Source };
        }

        if (await resolved.ReadRowAsync(ct).ConfigureAwait(false) is not { } row
            || (await resolved.FindExclusionAsync(ct).ConfigureAwait(false)).Value is not { } exclusion)
        {
            return NothingWasSent(RefusalKind.DidNotReachWhisparr);
        }

        // A profile read that answers nothing is not a failed tab: the scene's own facts stand.
        var profiles = target.Counted(await target.Instance.ReadQualityProfilesAsync(ct).ConfigureAwait(false));

        var coveFolder = await files.FolderOfAsync(coveId, ct).ConfigureAwait(false);
        var view = SceneDetailProjector.Project(
            row,
            profiles,
            excluded: exclusion.ExclusionId is not null,
            coveHoldsAFile: coveFolder is not null);
        if (row.InstanceId is not { } sceneId)
        {
            return view;
        }

        var downloads = (await target.Instance.ReadDownloadsAsync([sceneId], ct).ConfigureAwait(false)).Value;
        var ofScene = downloads?.GetValueOrDefault(sceneId);

        return view with
        {
            Downloads = WhisparrText.For(principal.Current, ofScene),
            // A scene in the queue has a newer download than the one that failed.
            LastDownloadFailure = downloads is not null && ofScene is null && WhisparrText.MayRead(principal.Current)
                ? await target.Instance.ReadLastDownloadFailureAsync(sceneId, ct).ConfigureAwait(false)
                : null,
            WhisparrUrl = WhisparrWebPage.Scene(target.PageAddress, remoteId),
        };
    }

    private static async Task<SceneDetailView> ReadMovieAsync(
        DownloadedMovieEntity movie, WhisparrTarget? connected, CancellationToken ct)
    {
        // The source says nothing about a movie. It is not read where Whisparr is known not to answer.
        if (connected is not { Source: not null } target)
        {
            return NothingWasSent(
                connected is null ? RefusalKind.NotConfigured : RefusalKind.DidNotReachWhisparr);
        }

        var asked = movie.AskedOf(target.Binding);
        var read = target.Counted(await target.Instance.ReadMoviesAsync([asked], ct).ConfigureAwait(false));
        if (read.Value is not { } held)
        {
            return NothingWasSent(RefusalKind.DidNotReachWhisparr);
        }

        var found = held.GetValueOrDefault(asked);
        return NothingWasSent(RefusalKind.None) with
        {
            State = found?.Card.State ?? WhisparrEntityState.NotAdded,
            QualityName = found?.QualityName,
            WhisparrUrl = found?.TitleSlug is { } page ? WhisparrWebPage.Movie(target.PageAddress, page) : null,
        };
    }

    private static SceneDetailView NothingWasSent(RefusalKind refusal)
        => new(refusal, WhisparrEntityState.StatusUnknown, null, null, null, false, null, false, []);
}
