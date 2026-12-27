namespace WhisparrSync.Linking;

/// <summary>What both passes of one run over the new files share.</summary>
/// <remarks>
/// <c>AfterScan</c> is false for a run that only a video's update started. Such a run adds nothing to a
/// count of failed runs, because many of them can fail within one short outage.
/// </remarks>
internal sealed record AddedFilesRun(LinkPass Pass, bool AfterScan)
{
    // The videos either pass has handed over. One run reads a fixed number of pages, which bounds it.
    internal HashSet<int> HandedOver { get; } = [];

    // What the run no longer stops at.
    internal HashSet<string> SteppedPast { get; } = [];

    internal int FailedRunsAt(FailingScene failing, string? storedUnread, int storedRuns)
        => (failing.Unread == storedUnread ? storedRuns : 0) + (AfterScan ? 1 : 0);
}

// Unread is what the failed runs are counted for: the scene's identifier, or the library path where the
// missing answer was about that path.
internal readonly record struct FailingScene(int Index, int VideoId, string RemoteId, string Unread);
