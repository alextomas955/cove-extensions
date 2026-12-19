using System.Runtime.CompilerServices;
using WhisparrSync.Identity;
using WhisparrSync.Library;
using WhisparrSync.Monitoring;

namespace WhisparrSync.Tests.TestSupport;

// Enumerable more than once on purpose: a run walks a stream to count and again to offer, and a
// source answering nothing the second time would report a library it never touched. A count this
// stub was not given throws rather than answering zero.
internal sealed class StubLibraryIdentities : ILibrarySceneIdentityPort
{
    private readonly IReadOnlyList<string> _scenes;
    private readonly IReadOnlyList<LibrarySceneInFolder> _byFolder;
    private readonly int? _unidentifiedScenes;

    private StubLibraryIdentities(
        IReadOnlyList<string> scenes,
        int? unidentifiedScenes,
        IReadOnlyList<LibrarySceneInFolder>? byFolder = null)
    {
        _scenes = scenes;

        // One folder holding every scene, unless a case states the folders itself. The scene pass
        // walks the folder-carrying member, so a stub answering nothing there would report a
        // library that holds no scene at all.
        _byFolder = byFolder
            ?? [.. scenes.Select(scene => new LibrarySceneInFolder(OneFolder, scene))];
        _unidentifiedScenes = unidentifiedScenes;
    }

    /// <summary>The folder every scene sits in where a case does not say otherwise.</summary>
    private const string OneFolder = "/library/one";

    public static StubLibraryIdentities OfScenes(
        IReadOnlyList<string> scenes, int? unidentified = null)
        => new(scenes, unidentified);

    public IAsyncEnumerable<string> SceneIdentities(
        MetadataSource source, CancellationToken ct)
        => Streamed(_scenes, ct);

    // Every scene this stub holds, under the one folder it puts them in, named for its identifier so
    // a case can pair a listing row against it.
    public IAsyncEnumerable<LibraryFileIdentity> FileIdentitiesIn(
        string coveFolder, MetadataSource source, CancellationToken ct)
        => Streamed(
            [.. _byFolder
                .Where(row => row.RemoteId is not null && row.Folder == coveFolder)
                .Select(row => new LibraryFileIdentity(row.RemoteId! + ".mp4", row.RemoteId!))],
            ct);

    // One file per scene, named after the identifier, in the folder that scene is carried under.
    public IAsyncEnumerable<string> SceneFilePathsUnder(
        string remoteId, MetadataSource source, string coveRoot, CancellationToken ct)
        => Streamed(
            [.. _byFolder
                .Where(row => row.RemoteId == remoteId && row.Folder is not null)
                .Select(row => row.Folder + "/" + row.RemoteId + ".mp4")],
            ct);

    public IAsyncEnumerable<LibrarySceneInFolder> SceneIdentitiesByFolder(
        MetadataSource source,
        IReadOnlyList<string> rootOrder,
        MonitoredEntity? within,
        CancellationToken ct)
        => Streamed(_byFolder, ct);

    public Task<int> CountUnidentifiedAsync(MetadataSource source, CancellationToken ct)
    {
        ct.ThrowIfCancellationRequested();
        return _unidentifiedScenes is { } count
            ? Task.FromResult(count)
            : throw new InvalidOperationException(
                "This library was given no unidentified scene count, so nothing under test should "
                    + "be reading one.");
    }

    private static async IAsyncEnumerable<T> Streamed<T>(
        IEnumerable<T> identities, [EnumeratorCancellation] CancellationToken ct)
    {
        foreach (var identity in identities)
        {
            ct.ThrowIfCancellationRequested();
            yield return identity;
        }

        await Task.CompletedTask;
    }
}
