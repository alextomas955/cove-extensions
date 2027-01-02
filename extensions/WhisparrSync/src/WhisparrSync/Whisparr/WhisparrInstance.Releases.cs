using System.Text.Json.Nodes;
using WhisparrSync.Diagnostics;
using WhisparrApi = Whisparr5.Net.Api;

namespace WhisparrSync.Whisparr;

internal sealed partial class WhisparrInstance
{
    private const string ReleasePath = "api/v5/release";

    private const string Releases = "the releases of a scene";

    // Whisparr answers once every indexer has, and it waits between two requests to the same one.
    internal static readonly TimeSpan ReleaseSearchTimeout = TimeSpan.FromMinutes(5);

    /// <summary>
    /// Whisparr's record of the scene, as its releases are compared with it. Empty where Whisparr does not
    /// have it.
    /// </summary>
    public async Task<WhisparrAnswer<IReadOnlyList<SceneToFind>>> ReadSceneToFindAsync(string remoteId, CancellationToken ct)
        => (await SceneRowsAsync(remoteId, ct).ConfigureAwait(false)).Read(ReleaseProjector.ScenesIn);

    /// <summary>
    /// Has Whisparr ask each indexer for the scene. It downloads nothing. It is sent once, although it is a
    /// read, because each indexer counts the requests it gets.
    /// </summary>
    public async Task<WhisparrAnswer<IReadOnlyList<ReleaseOnInstance>>> FindReleasesAsync(
        int sceneId, CancellationToken ct)
    {
        WhisparrSyncLog.ReleaseSearchIssued(log);
        return (await GeneratedSendAsync(
                (WhisparrApi.ReleaseApi api) => api.GetReleaseAsync(sceneId, ct),
                ct,
                ReleaseSearchTimeout,
                Releases)
            .ConfigureAwait(false)).Read(ReleaseProjector.ListIn);
    }

    /// <summary>
    /// Downloads one release for the scene, whatever Whisparr has against it. The body of a refusal says why
    /// in Whisparr's words.
    /// </summary>
    // Without the override Whisparr downloads it for the scene that it matched by itself, where that is
    // another one. An override needs the quality and the languages. They go back as Whisparr gave them,
    // which the generated model cannot do for a value it does not know.
    public Task<WhisparrAnswer<string>> DownloadReleaseAsync(
        ReleaseOnInstance release, int sceneId, CancellationToken ct)
    {
        WhisparrSyncLog.ReleaseDownloadIssued(log);
        var body = new JsonObject
        {
            ["guid"] = release.Guid,
            ["indexerId"] = release.IndexerId,
            ["movieId"] = sceneId,
            ["shouldOverride"] = true,
            ["quality"] = release.QualityAsGiven.DeepClone(),
            ["languages"] = release.LanguagesAsGiven.DeepClone(),
        };

        // Whisparr gets the release from the indexer and gives it to the download client before it answers.
        return ContainedAsync(
            () => transport.SendAsync(
                binding, HttpMethod.Post, ReleasePath, body, WhisparrTransport.LibraryReadTimeout, ct),
            RequestLost(Releases),
            ct);
    }
}
