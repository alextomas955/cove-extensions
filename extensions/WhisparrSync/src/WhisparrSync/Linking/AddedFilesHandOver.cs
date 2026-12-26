using Microsoft.Extensions.Logging;
using WhisparrSync.Diagnostics;
using WhisparrSync.Library;

namespace WhisparrSync.Linking;

/// <summary>Hands over one page of videos, and steps past a scene Whisparr always fails on.</summary>
internal sealed class AddedFilesHandOver(
    LibraryCardIdentityPort cards, SceneHandOver scenes, ILogger<AddedFilesHandOver> log)
{
    internal const int FailedRunsBeforeSteppingPast = 3;

    // Answers the first entry of the page whose hand-over stopped on an answer that could not be read. No
    // entry after it is handed over. An entry is the video a file or an identifier row belongs to, so one
    // video can fill several, and it is handed over once in a run.
    internal async Task<FailingScene?> HandOverPageAsync(
        AddedFilesRun run, IReadOnlyList<int?> page, CancellationToken ct)
    {
        int[] videos = [.. page.OfType<int>().Distinct()];
        var identified = (await cards.ResolveAsync(videos, run.Pass.Target.Source, ct).ConfigureAwait(false))
            .ToDictionary(scene => scene.CoveId, scene => scene.RemoteId);
        if (identified.Count < videos.Length)
        {
            run.Pass.Tally.Add(new LinkRun { NoIdentifiedScene = true });
        }

        for (var index = 0; index < page.Count; index++)
        {
            if (page[index] is not { } videoId
                || !identified.TryGetValue(videoId, out var remoteId)
                || !run.HandedOver.Add(videoId)
                || await cards.FolderOfAsync(videoId, ct).ConfigureAwait(false) is not { } folder)
            {
                continue;
            }

            if (await scenes.HandOverAsync(run.Pass, folder, remoteId, onlyFile: null, ct).ConfigureAwait(false)
                    is { } unread
                && !run.SteppedPast.Contains(unread))
            {
                return new FailingScene(index, videoId, remoteId, unread);
            }
        }

        return null;
    }

    // Without this, one scene Whisparr always fails on holds back every file after it. A run that steps
    // past a library path does so for every file in it.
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
