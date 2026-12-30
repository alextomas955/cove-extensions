using WhisparrSync.Linking;
using WhisparrSync.LinkTree;

namespace WhisparrSync.Syncing;

/// <summary>
/// Holds the old links of the scenes for which Whisparr accepted an import in this run.
/// </summary>
/// <remarks>
/// Whisparr runs the import later, and calls one that failed completed. So only the files that it records
/// show that it can spare an old link. A link that is the only name of its file is left to the clean-up after
/// the walk, which asks the same. It is held too, because that clean-up comes after the wait here.
/// </remarks>
internal sealed class ReplacedFileLinks(LinkPass pass, TreeSweepStep sweep)
{
    private const int MostHeld = 100;

    private static readonly TimeSpan LongestWait = TimeSpan.FromSeconds(30);

    private static readonly TimeSpan BetweenReads = TimeSpan.FromMilliseconds(200);

    private readonly Dictionary<int, LinkedFolder> _held = [];

    /// <summary>Whether an import was still to end when the wait for it was over.</summary>
    internal bool AnImportIsLate { get; private set; }

    // Settled where many are held, so they do not grow with the library.
    internal async Task HoldAsync(int sceneId, LinkedFolder links, CancellationToken ct)
    {
        _held[sceneId] = links;
        if (_held.Count >= MostHeld)
        {
            await SettleAsync(ct).ConfigureAwait(false);
        }
    }

    internal async Task SettleAsync(CancellationToken ct)
    {
        if (_held.Count == 0)
        {
            return;
        }

        try
        {
            AnImportIsLate |= !await ImportsEndedAsync(ct).ConfigureAwait(false);
            foreach (var (sceneId, links) in _held.ToList())
            {
                pass.Whisparr.Unanswered.ThrowIfStopped();
                if (links.OldLinksWithAnotherName().Any()
                    && await RecordsAnotherFileAsync(sceneId, links, ct).ConfigureAwait(false))
                {
                    var (removed, stillThere) = sweep.RemoveOldLinks(links);
                    pass.Tally.Add(new LinkRun { LinksRemoved = removed, LinksWaiting = stillThere });
                    _held.Remove(sceneId);
                }
            }
        }
        finally
        {
            pass.Tally.Add(new LinkRun
            {
                LinksWaiting = _held.Values.Sum(links => links.OldLinksWithAnotherName().Count()),
            });
            _held.Clear();
        }
    }

    private async Task<bool> ImportsEndedAsync(CancellationToken ct)
    {
        var target = pass.Whisparr;
        var clock = target.Instance.Clock;
        var began = clock.GetTimestamp();
        while (true)
        {
            target.Unanswered.ThrowIfStopped();
            var read = target.Counted(
                await target.Instance.ReadSceneRefreshesAsync(_held.Keys, ct).ConfigureAwait(false));
            if (read.Value is { Imports.Count: 0 })
            {
                return true;
            }

            if (clock.GetElapsedTime(began) >= LongestWait)
            {
                return false;
            }

            await Task.Delay(BetweenReads, clock, ct).ConfigureAwait(false);
        }
    }

    private async Task<bool> RecordsAnotherFileAsync(int sceneId, LinkedFolder links, CancellationToken ct)
        => pass.Whisparr.Counted(
                await pass.Whisparr.Instance.ReadRecordedFilesAsync(sceneId, ct).ConfigureAwait(false))
            .Value is { } recorded
            && links.OtherNames().Any(recorded.Contains);
}
