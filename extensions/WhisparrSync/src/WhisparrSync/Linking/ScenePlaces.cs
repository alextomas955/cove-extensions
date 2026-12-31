using WhisparrSync.Addressing;
using WhisparrSync.ChangedIds;
using WhisparrSync.Library;
using WhisparrSync.Paths;

namespace WhisparrSync.Linking;

/// <summary>
/// Where one scene is to be registered, as Whisparr spells it. A null root leaves the run's one in
/// place. A null folder leaves Whisparr to derive the path from the root, for a scene with no file.
/// </summary>
internal sealed record EntityPlacement(string? RootFolderPath, string? EntityFolderPath)
{
    internal static EntityPlacement Nowhere { get; } = new(null, null);
}

/// <summary>
/// One file of the library, at a place that Whisparr can use. <c>RootFolderPath</c> and <c>Folder</c> are
/// as Whisparr spells them, and <c>LibraryPath</c> is the whole path as Cove does.
/// </summary>
internal sealed record PlacedFile(
    string RootFolderPath, string Folder, string Name, int VideoId, string LibraryPath);

/// <summary>
/// The files of one scene that Whisparr can use, the newest first. Where there is none, <c>Why</c> holds the
/// reasons. <c>Unread</c> is then the library path that Whisparr gave no answer about, which every scene in
/// it shares.
/// </summary>
internal sealed record ScenePlace(IReadOnlyList<PlacedFile> Files, LinkRun Why, string? Unread)
{
    internal EntityPlacement Placement => new(Files[0].RootFolderPath, Files[0].Folder);
}

/// <summary>
/// Finds the files of a scene for Whisparr, which records each one where Cove has it.
/// </summary>
/// <remarks>
/// Whisparr refuses a scene whose folder is a root folder itself or in none. So a file directly in a root
/// folder has no place.
/// </remarks>
internal sealed class ScenePlaces(
    FolderAddressPort addressing, LibrarySceneIdentityPort library, ChangedIdPort changed)
{
    // An older file does not stand in for a newer one that Whisparr still has for an old scene, or that it gave
    // no answer about. Whisparr would be moved to it now and back later.
    internal async Task<ScenePlace> FindAsync(LinkPass pass, string remoteId, CancellationToken ct)
    {
        var files = await library.SceneFilesAsync(remoteId, pass.Target.Source, ct).ConfigureAwait(false);
        if (files.Count == 0 || pass.TakesFromOldScenes)
        {
            return await PlaceAsync(pass, files, ct).ConfigureAwait(false);
        }

        var ofOldScenes = await changed
            .WithAnOldSceneAsync([.. files.Select(file => file.VideoId)], remoteId, ct).ConfigureAwait(false);
        return ofOldScenes.Contains(files[0].VideoId)
            ? new ScenePlace([], new LinkRun { FilesOfOldScenes = 1 }, Unread: null)
            : await PlaceAsync(pass, files.Where(file => !ofOldScenes.Contains(file.VideoId)), ct)
                .ConfigureAwait(false);
    }

    private async Task<ScenePlace> PlaceAsync(
        LinkPass pass, IEnumerable<LibrarySceneFile> files, CancellationToken ct)
    {
        var placed = new List<PlacedFile>();
        var why = new LinkRun();
        string[] instanceRoots = [.. pass.InstanceRoots.Select(root => root.Path)];
        foreach (var file in files)
        {
            if (FilePathPort.IsThere(file.Path) is not true || PathText.FolderOf(file.Path) is not { } folder)
            {
                why = why.Plus(new LinkRun { FilesNotOnDisk = 1 });
                continue;
            }

            var addressed = await addressing.AddressAsync(pass.Whisparr.Instance, folder, ct).ConfigureAwait(false);
            if (addressed.Unanswered && placed.Count == 0)
            {
                why = why.Plus(new LinkRun { AddressRefusals = RefusalOf(addressed) });
                return new ScenePlace([], why, addressed.CoveRoot);
            }

            if (addressed.InstancePath is not { } onInstance)
            {
                why = why.Plus(new LinkRun { AddressRefusals = RefusalOf(addressed) });
            }
            else if (PathText.MostSpecificRoot(onInstance, instanceRoots) is not { } root)
            {
                why = why.Plus(new LinkRun { LibraryPathsWithNoRootFolder = [addressed.LibraryPath!] });
            }
            else if (PathText.IsSame(onInstance, root))
            {
                why = why.Plus(new LinkRun { FilesInARootFolder = 1 });
            }
            else
            {
                placed.Add(new PlacedFile(root, onInstance, PathText.LeafOf(file.Path), file.VideoId, file.Path));
            }
        }

        return placed.Count > 0
            ? new ScenePlace(placed, new LinkRun(), Unread: null)
            : new ScenePlace([], why, Unread: null);
    }

    private static IReadOnlyList<FolderAddressRefusal> RefusalOf(AddressedFolder addressed)
        => addressed.Refusal is { } refusal
            ? [new FolderAddressRefusal(addressed.CoveRoot, refusal, addressed.Tried)]
            : [];
}
