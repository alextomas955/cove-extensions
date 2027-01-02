using Microsoft.Extensions.Logging;
using WhisparrSync.ChangedIds;
using WhisparrSync.Deleting;
using WhisparrSync.Diagnostics;
using WhisparrSync.Identity;
using WhisparrSync.Options;

namespace WhisparrSync.Linking;

internal sealed class AddedFilesHandOver(
    EntityIdentityPort identities,
    DownloadedMoviePort movies,
    SceneHandOver scenes,
    MovedScenes changed,
    ChangedIdsState state,
    ScenesMovedTogether together,
    ILogger<AddedFilesHandOver> log)
{
    internal const int FailedRunsBeforeSteppingPast = 3;

    // Answers the first entry whose hand-over stopped on an answer that could not be read. No entry
    // after it is handed over. An entry is the video a file or an identifier row belongs to, so one
    // video can fill several, and it is handed over once in a run.
    internal async Task<FailingScene?> HandOverPageAsync(
        AddedFilesRun run, IReadOnlyList<int?> page, CancellationToken ct)
    {
        // A movie is not linked, so its video lacks nothing.
        int[] added = [.. page.OfType<int>().Distinct()];
        var downloaded = await movies.OfVideosAsync(added, ct).ConfigureAwait(false);
        int[] videos = [.. added.Where(video => !downloaded.ContainsKey(video))];
        var identified = (await identities.ResolveScenesAsync(videos, run.Pass.Target.Source, ct).ConfigureAwait(false))
            .ToDictionary(scene => scene.CoveId, scene => scene.RemoteId);
        if (identified.Count < videos.Length)
        {
            run.Pass.Tally.Add(new LinkRun { NoIdentifiedScene = true });
        }

        var areMoved = false;
        for (var index = 0; index < page.Count; index++)
        {
            if (page[index] is not { } videoId
                || !identified.TryGetValue(videoId, out var remoteId)
                || !run.HandedOver.Add(videoId))
            {
                continue;
            }

            areMoved = areMoved || await together
                .RunWhereManyAsync(run.Pass, identified.Values.ToAsyncEnumerable, ct).ConfigureAwait(false);
            if (await HandOverAsync(run.Pass, videoId, remoteId, ct).ConfigureAwait(false) is { } unread
                && !run.SteppedPast.Contains(unread))
            {
                return new FailingScene(index, videoId, remoteId, unread);
            }
        }

        return null;
    }

    // A scene gets no file that Whisparr still has for the scene that the video had before. The job that takes the
    // file from that one adds nothing, so this run does both for a video of its own.
    private async Task<string?> HandOverAsync(LinkPass pass, int videoId, string remoteId, CancellationToken ct)
    {
        if (pass.Adding is not null
            && await changed.MoveOneAsync(pass, videoId, ct).ConfigureAwait(false) is { } left)
        {
            // So that the other job finds out how an import ended, and goes on with what is left.
            if (left is not SceneLeft.Done)
            {
                state.Leave();
            }

            return left is SceneLeft.Unanswered ? remoteId : null;
        }

        return (await scenes.HandOverAsync(pass, remoteId, ct).ConfigureAwait(false)).Unread;
    }

    // Without this, one scene Whisparr always fails on holds back every file after it. A run that
    // steps past a library path does so for every file in it.
    internal bool StepsPast(AddedFilesRun run, FailingScene failing, int failedRuns)
    {
        if (failedRuns < FailedRunsBeforeSteppingPast)
        {
            return false;
        }

        WhisparrSyncLog.AddedFileSteppedPast(log, failing.VideoId, failing.RemoteId, failedRuns);
        run.SteppedPast.Add(failing.Unread);
        return true;
    }
}

/// <summary>
/// What both passes of one run share. <c>AfterScan</c> is false for a run that only a video's
/// update started. Such a run does not count as a failed one, because many can fail within one
/// short outage.
/// </summary>
internal sealed record AddedFilesRun(LinkPass Pass, bool AfterScan)
{
    // Bounded, because one run reads a fixed number of pages.
    internal HashSet<int> HandedOver { get; } = [];

    internal HashSet<string> SteppedPast { get; } = [];

    internal FailedAt StoppedAt(string unread, FailedAt? before)
        => new() { Unread = unread, Runs = (before?.Unread == unread ? before.Runs : 0) + (AfterScan ? 1 : 0) };
}

// Unread is what the failed runs are counted for: the scene's identifier, or the library path where
// the missing answer was about that path.
internal readonly record struct FailingScene(int Index, int VideoId, string RemoteId, string Unread);
