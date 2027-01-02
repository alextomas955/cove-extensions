using Cove.Core.Auth;
using WhisparrSync.Api;
using WhisparrSync.Contracts;
using WhisparrSync.Jobs;
using WhisparrSync.Providers;
using WhisparrSync.Scene;
using WhisparrSync.Whisparr;
using JobStatus = Cove.Core.Interfaces.JobStatus;

namespace WhisparrSync.Releases;

/// <summary>
/// Finds the releases of one scene, answers what was found, and downloads the one that the user chose. The
/// Whisparr tab and the Missing tab both come through here.
/// </summary>
internal sealed class SceneReleases(FoundReleaseStore store, JobQueue jobs, ProviderCatalogueSource sources)
{
    /// <summary>Starts a search, which downloads nothing.</summary>
    /// <param name="add">Adds the scene, unmonitored. Null refuses a scene that Whisparr does not
    /// have.</param>
    internal async Task<Refusal> StartAsync(
        SceneVerbTarget scene,
        CovePrincipal? caller,
        Func<CancellationToken, Task<Refusal>>? add,
        CancellationToken ct)
    {
        if (await RefusalForAsync(scene, ct).ConfigureAwait(false) is var refused and not RefusalKind.None)
        {
            return refused;
        }

        var (toFind, notFound) = await ToFindAsync(scene, ct).ConfigureAwait(false);
        if (notFound is RefusalKind.WhisparrHasNoEntryForScene && add is not null)
        {
            var added = await add(ct).ConfigureAwait(false);
            if (added.Kind is not RefusalKind.None)
            {
                return added;
            }

            (toFind, notFound) = await ToFindAsync(scene, ct).ConfigureAwait(false);
        }

        if (toFind is null)
        {
            return notFound;
        }

        var key = KeyOf(scene);
        store.Begin(
            key,
            toFind,
            jobId => jobs.StatusOf(jobId) is JobStatus.Pending or JobStatus.Running,
            () => jobs.Enqueue<FindReleasesJob>(
                FindReleasesJob.JobId,
                toFind.Title is { } title
                    ? $"Find releases: \"{title}\""
                    : "Find releases for a scene",
                (job, progress, runCt) => job.RunAsync(key, caller, progress, runCt),
                exclusive: false));
        return RefusalKind.None;
    }

    /// <summary>What the scene is searched by, or why there is nothing to search for.</summary>
    internal static async Task<(SceneToFind? Scene, RefusalKind Refusal)> ToFindAsync(
        SceneVerbTarget scene, CancellationToken ct)
    {
        var read = scene.Target.Counted(
            await scene.Target.Instance.ReadSceneToFindAsync(scene.RemoteId, ct).ConfigureAwait(false));
        if (read.Value is not { } held)
        {
            return (null, Refusal.OfUnusableRead(read));
        }

        return held.Count == 0 ? (null, RefusalKind.WhisparrHasNoEntryForScene) : (held[0], RefusalKind.None);
    }

    internal FoundReleasesView Read(SceneVerbTarget scene)
    {
        var key = KeyOf(scene);
        if (store.Of(key) is not { } search)
        {
            return Without(ReleaseSearchStage.None);
        }

        // Read again after the job: it can have ended in between, and would then seem to have found nothing.
        var stage = StageOf(jobs.StatusOf(search.JobId));
        var held = store.Of(key) ?? search;
        return ViewOf(held, stage) with { Scene = SceneOf(scene, held.End?.Scene ?? held.Scene) };
    }

    internal static FoundReleasesView Failed(RefusalKind refusal)
        => Without(ReleaseSearchStage.Failed) with { Refusal = refusal };

    /// <summary>Has Whisparr download one release of the list that <paramref name="request"/> names.</summary>
    internal async Task<ReleaseDownloadResult> DownloadAsync(
        SceneVerbTarget scene, ReleaseDownloadRequest request, CovePrincipal? caller, CancellationToken ct)
    {
        var key = KeyOf(scene);
        if (store.Of(key)?.End is not { Scene: { } found, Releases: { } releases } end
            || end.SearchId != request.SearchId
            || releases.FirstOrDefault(held => held.Id == request.ReleaseId) is not { } release)
        {
            return Ended(ReleaseDownloadOutcome.ListIsTooOld);
        }

        if (await RefusalForAsync(scene, ct).ConfigureAwait(false) is var refused and not RefusalKind.None)
        {
            return Refused(refused);
        }

        if (store.BeginSending(key, end, release.Id) is { } notBegun)
        {
            return Ended(notBegun);
        }

        // Without the browser's cancellation: Whisparr goes on with a request that it has, and the answer
        // says whether the release was sent.
        var answer = await scene.Target.Instance
            .DownloadReleaseAsync(release.Release, found.SceneId, CancellationToken.None).ConfigureAwait(false);
        var result = ResultOf(answer, caller);
        end.EndSending(release.Id, result.Outcome);
        if (result.Outcome is ReleaseDownloadOutcome.ListIsTooOld)
        {
            store.Forget(key, end);
        }

        return result;
    }

    // Whisparr would download a release for an excluded scene, and while the user paused downloads.
    private static async Task<RefusalKind> RefusalForAsync(SceneVerbTarget scene, CancellationToken ct)
        => await scene.Target.AreDownloadsPausedAsync(ct).ConfigureAwait(false)
            ? RefusalKind.DownloadsPaused
            : await scene.ExclusionRefusalAsync(selection: null, ct).ConfigureAwait(false);

    private static ReleaseDownloadResult ResultOf(WhisparrAnswer<string> answer, CovePrincipal? caller)
    {
        if (answer.Taken)
        {
            return Ended(ReleaseDownloadOutcome.Sent);
        }

        return answer.StatusCode switch
        {
            404 => Ended(ReleaseDownloadOutcome.ListIsTooOld),
            409 => Ended(ReleaseDownloadOutcome.CouldNotBeSent) with { Reason = Said() },
            500 => Ended(ReleaseDownloadOutcome.DownloadClientDidNotTakeIt) with { Reason = Said() },

            // A gateway in front of Whisparr answers with the others when it stops waiting.
            null or > 500 => Ended(ReleaseDownloadOutcome.NotConfirmed),
            _ => Refused(RefusalKind.InstanceRefused) with { Reason = Said() },
        };

        string? Said() => WhisparrText.MayRead(caller) ? WhisparrPayloadReader.SaidIn(answer.Value) : null;
    }

    private static ReleaseDownloadResult Ended(ReleaseDownloadOutcome outcome)
        => new(outcome, RefusalKind.None, Reason: null);

    internal static ReleaseDownloadResult Refused(RefusalKind refusal)
        => new(ReleaseDownloadOutcome.Refused, refusal, Reason: null);

    // A job that ended before its search has failed, and so has one that Cove no longer lists.
    private static ReleaseSearchStage StageOf(JobStatus? job)
    {
        if (job is JobStatus.Pending)
        {
            return ReleaseSearchStage.Waiting;
        }

        if (job is JobStatus.Running)
        {
            return ReleaseSearchStage.Searching;
        }

        return job is JobStatus.Cancelled ? ReleaseSearchStage.Stopped : ReleaseSearchStage.Failed;
    }

    private static FoundReleasesView Without(ReleaseSearchStage stage)
        => new(stage, RefusalKind.None, SearchId: null, SearchedAt: null, NoIndexerToAsk: false, Releases: []);

    private static ReleaseSearchKey KeyOf(SceneVerbTarget scene)
        => new(scene.Target.Binding.Instance, scene.RemoteId);

    private SceneOfReleases SceneOf(SceneVerbTarget target, SceneToFind scene)
    {
        var source = target.Target.Source is { } known ? sources(known) : null;
        return new SceneOfReleases(
            scene.Title,
            scene.Studio,
            scene.ReleasedOn,
            scene.Performers,
            scene.HasFile,
            scene.FileQuality,
            scene.FileSize,
            scene.CoverUrl,
            scene.Minutes,
            source?.SceneAddress(target.RemoteId),
            source?.ProviderName);
    }

    private static FoundReleasesView ViewOf(ReleaseSearch search, ReleaseSearchStage stage)
        => search.End switch
        {
            null => Without(stage),
            { Releases: { } releases } end => new FoundReleasesView(
                ReleaseSearchStage.Found,
                RefusalKind.None,
                end.SearchId,
                end.At,
                end.NoIndexerToAsk,
                [.. releases.Select(release => ViewOf(release, end.SendingOf(release.Id)))]),
            { Refusal: var refusal } => Failed(refusal),
        };

    private static FoundRelease ViewOf(JudgedRelease judged, ReleaseSending sending)
    {
        var release = judged.Release;
        return new FoundRelease(
            judged.Id,
            release.Title,
            release.Indexer,
            release.Size,
            release.PublishedAt,
            release.Quality,
            release.Seeders,
            release.Leechers,
            release.FromUsenet,
            judged.Judgement.Match,
            judged.Judgement.Facts,
            judged.Judgement.OtherDate,
            judged.Judgement.MatchedToAnotherScene,
            release.Rejections,
            sending,
            release.PageUrl,
            release.DownloadedAt,
            release.DownloadFailed);
    }
}
