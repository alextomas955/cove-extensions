using Cove.Core.Auth;
using WhisparrSync.Connection;
using WhisparrSync.Contracts;
using WhisparrSync.Jobs;
using WhisparrSync.Refusals;
using WhisparrSync.Scene;
using WhisparrSync.Whisparr;
using IJobProgress = Cove.Core.Interfaces.IJobProgress;

namespace WhisparrSync.Releases;

/// <summary>Has Whisparr ask its indexers for one scene, and keeps what they offer.</summary>
// A job and not a request, because the slowest indexer decides how long it takes, which is longer than a
// browser waits for an answer.
internal sealed class FindReleasesJob(
    SetupRecheck setup, WhisparrTargets targets, FoundReleaseStore store, TimeProvider clock)
{
    internal const string JobId = "find-releases";

    private const string NothingSearched = "Nothing was searched.";

    internal async Task RunAsync(
        ReleaseSearchKey scene, CovePrincipal? caller, IJobProgress progress, CancellationToken ct)
    {
        var checkedAddress = await setup.RequireAsync(progress, ct, NothingSearched).ConfigureAwait(false);
        if (await targets.ResolveForRunAsync(checkedAddress, ct).ConfigureAwait(false) is not { } target
            || target.Binding.Instance != scene.Instance)
        {
            throw new ConnectionChangedException();
        }

        var end = await SearchAsync(target, scene.RemoteId, ct).ConfigureAwait(false);
        store.End(scene, end);
        if (end.Refusal is not RefusalKind.None)
        {
            throw RunReport.NothingDone(SentenceFor(end.Refusal, caller), progress);
        }

        new RunReport(SummaryOf(end.Releases ?? [])).End(progress, ct);
    }

    private async Task<ReleaseSearchEnd> SearchAsync(WhisparrTarget target, string remoteId, CancellationToken ct)
    {
        if (await target.AreDownloadsPausedAsync(ct).ConfigureAwait(false))
        {
            return Ended(RefusalKind.DownloadsPaused);
        }

        // Read again, because the job can have waited for hours.
        var (scene, notFound) = await SceneReleases
            .ToFindAsync(new SceneVerbTarget(target, remoteId), ct).ConfigureAwait(false);
        if (scene is null)
        {
            return Ended(notFound);
        }

        var answered = await target.Instance.FindReleasesAsync(scene.SceneId, ct).ConfigureAwait(false);
        if (answered.Value is not { } found)
        {
            return Ended(Refusal.OfUnusableRead(answered));
        }

        // Whisparr answers an empty list too where it asked no indexer.
        var noIndexerToAsk = found.Count == 0
            && (await target.Instance.ReadIndexersAsync(ct).ConfigureAwait(false)).Value is { } indexers
            && !indexers.Any(indexer => indexer.SearchesForAPerson);

        return new ReleaseSearchEnd(
            RefusalKind.None, clock.GetUtcNow(), scene, Judged(scene, found), noIndexerToAsk);
    }

    private ReleaseSearchEnd Ended(RefusalKind refusal) => new(refusal, clock.GetUtcNow());

    // Within one group the order is Whisparr's own, which puts the best quality first.
    private static List<JudgedRelease> Judged(SceneToFind scene, IReadOnlyList<ReleaseOnInstance> found)
    {
        var fit = new ReleaseFit(scene);
        return
        [
            .. found
                .Select((release, index) => new JudgedRelease(index, release, fit.Judge(release)))
                .OrderBy(release => release.Judgement.Match),
        ];
    }

    private static string SummaryOf(IReadOnlyList<JudgedRelease> releases)
    {
        if (releases.Count == 0)
        {
            return "No releases found.";
        }

        var found = new CountedNoun("release", "releases").Counted(releases.Count) + " found";
        var likely = Count(ReleaseMatch.Likely);
        var possible = Count(ReleaseMatch.Possible);
        return (likely, possible) switch
        {
            (0, 0) => found + ", but no match for this scene.",
            (0, _) => $"{found}: {SummaryCounts.Figures((possible, "possible"))}.",
            _ => $"{found}: {SummaryCounts.Figures((likely, "likely"), (possible, "possible"))}.",
        };

        int Count(ReleaseMatch match) => releases.Count(release => release.Judgement.Match == match);
    }

    private static string SentenceFor(RefusalKind refusal, CovePrincipal? caller)
    {
        if (refusal is RefusalKind.DownloadsPaused)
        {
            return RunRefusal.SearchWhilePaused(caller);
        }

        return NothingSearched + " " + (refusal is RefusalKind.WhisparrHasNoEntryForScene
            ? "Whisparr does not have this scene."
            : RunRefusal.SentenceFor(refusal));
    }
}
