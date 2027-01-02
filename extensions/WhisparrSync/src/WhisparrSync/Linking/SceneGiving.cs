using System.Diagnostics;
using WhisparrSync.Addressing;
using WhisparrSync.ChangedIds;
using WhisparrSync.Connection;
using WhisparrSync.Deleting;
using WhisparrSync.Paths;
using WhisparrSync.Whisparr;

namespace WhisparrSync.Linking;

internal enum GivenEnd
{
    /// <summary>Whisparr has the file already, so no import was sent.</summary>
    Recorded,

    /// <summary>Whisparr accepted an import. It runs later and can still fail.</summary>
    Attached,

    /// <summary>The entry is still at another folder, so it got no file.</summary>
    NotMoved,

    /// <summary>Whisparr did not say which files it records.</summary>
    NotCompared,

    /// <summary>Whisparr read no quality from the file.</summary>
    NotRead,

    /// <summary>Whisparr did not accept the import.</summary>
    NotTaken,
}

/// <summary>
/// <c>FileName</c> is set where Whisparr has the file or accepted it. <c>Moved</c> is the entry where Whisparr
/// uses another folder for it now. <c>Answer</c> is the one that decided a file that was not given.
/// </summary>
internal sealed record GivenFile(
    GivenEnd End, string? FileName = null, RegisteredScene? Moved = null, WhisparrAnswer? Answer = null)
{
    internal bool IsTaken => End is GivenEnd.Recorded or GivenEnd.Attached;

    /// <summary>What a run counts of the file. An entry that did not move is counted as a scene.</summary>
    internal LinkRun Counted => End switch
    {
        GivenEnd.Recorded => new LinkRun { FilesAttached = 1, FilesRecorded = 1 },
        GivenEnd.Attached => new LinkRun { FilesAttached = 1 },
        GivenEnd.NotRead => new LinkRun { FilesNotRead = 1 },
        GivenEnd.NotCompared => new LinkRun { ScenesNotConfirmed = 1 },
        GivenEnd.NotTaken => new LinkRun { FilesRefused = 1 },
        GivenEnd.NotMoved => new LinkRun(),
        _ => throw new UnreachableException(),
    };

    /// <summary>The same for a scene, which also counts where it left <paramref name="folder"/>.</summary>
    internal LinkRun CountedFrom(string? folder)
        => Counted with
        {
            ScenesMoved = Moved is not null && folder is not null && !PathText.IsSame(Moved.Path, folder) ? 1 : 0,
        };
}

/// <summary>An entry in Whisparr, with the folder it uses and the file it names there.</summary>
internal sealed record GivenTo(int EntityId, string? Folder, string? FileName, bool MayHaveAFile)
{
    // An item of another type can have the ID of a scene. Whisparr puts each type in folders of its own format,
    // and only the one for scenes is checked.
    internal static GivenTo? Held(SceneOnInstance held)
        => held is { ItemType: WhisparrItemType.Scene, InstanceId: { } entityId }
            ? new GivenTo(entityId, held.Path, held.FileName, held.HasFile is not false)
            : null;

    internal static GivenTo Added(RegisteredScene added)
        => new(added.EntityId, added.Path, FileName: null, MayHaveAFile: false);
}

/// <summary>
/// Has Whisparr use Cove's own file for a scene, where Cove has it.
/// </summary>
/// <remarks>
/// Whisparr copies a file that it imports from outside the folder of its scene. So no import is sent before
/// Whisparr says that it uses the folder that the file is in.
/// </remarks>
internal sealed class SceneGiving(DownloadedScenePort downloads, ChangedIdsState changed)
{
    /// <param name="pass">The run.</param>
    /// <param name="remoteId">The scene, by its ID in the metadata source.</param>
    /// <param name="entry">The scene, as Whisparr has it.</param>
    /// <param name="files">The files of the scene, the newest first. At least one.</param>
    /// <param name="ct">Stops the run.</param>
    internal async Task<GivenFile> GiveAsync(
        LinkPass pass, string remoteId, GivenTo entry, IReadOnlyList<PlacedFile> files, CancellationToken ct)
    {
        var here = InFolder(files, entry.Folder);
        if (here.Find(file => file.Name == entry.FileName) is { } named)
        {
            return await SettledAsync(new GivenFile(GivenEnd.Recorded), remoteId, named, ct).ConfigureAwait(false);
        }

        if (entry is not { MayHaveAFile: true, Folder: { } folder }
            || !IsNameOfAnotherFile(files, here.Count > 0 ? here[0] : files[0], entry.FileName))
        {
            return await MoveAndGiveAsync(pass, remoteId, entry, files, ct).ConfigureAwait(false);
        }

        // Before the scene gives up its record, so that it does not lose its file for one that is not sent.
        var read = await ReadAsync(pass.Whisparr, here.Count > 0 ? here[0] : files[0], ct).ConfigureAwait(false);
        if (read.Value is null)
        {
            return new GivenFile(GivenEnd.NotRead, Answer: read);
        }

        var released = await FileRelease.ReleaseAsync(pass, entry.EntityId, folder, hasFile: true, ct)
            .ConfigureAwait(false);
        return released is SceneLeft.Done
            ? await MoveAndGiveAsync(
                    pass, remoteId, new GivenTo(entry.EntityId, null, null, MayHaveAFile: false), files, ct)
                .ConfigureAwait(false)
            : new GivenFile(GivenEnd.NotCompared);
    }

    private async Task<GivenFile> MoveAndGiveAsync(
        LinkPass pass,
        string remoteId,
        GivenTo entry,
        IReadOnlyList<PlacedFile> files,
        CancellationToken ct)
    {
        var target = pass.Whisparr;
        var here = InFolder(files, entry.Folder);
        RegisteredScene? moved = null;
        if (here.Count == 0)
        {
            var answer = target.Counted(
                await target.Instance
                    .MoveSceneFolderAsync(entry.EntityId, files[0].RootFolderPath, files[0].Folder, ct)
                    .ConfigureAwait(false));
            if (!answer.Taken || !PathText.IsSame(answer.Value?.Path, files[0].Folder))
            {
                return new GivenFile(GivenEnd.NotMoved, Answer: answer);
            }

            moved = answer.Value;
            pass.Reads.Alone += entry.MayHaveAFile ? 1 : 0;
            here = InFolder(files, files[0].Folder);
        }

        if (entry.MayHaveAFile)
        {
            var (recorded, unread) = await RecordedAsync(
                pass, entry.EntityId, here, readsAgain: moved is null, ct).ConfigureAwait(false);
            if (unread is not null)
            {
                return new GivenFile(GivenEnd.NotCompared, Moved: moved, Answer: unread);
            }

            if (recorded is not null)
            {
                return await SettledAsync(new GivenFile(GivenEnd.Recorded, Moved: moved), remoteId, recorded, ct)
                    .ConfigureAwait(false);
            }
        }

        return await AttachAsync(target, remoteId, entry.EntityId, here[0], ct).ConfigureAwait(false)
            with
        { Moved = moved };
    }

    // Whisparr goes on using the old name of a file in the new folder. Another video can have that name there, and
    // Whisparr would then take its file for the scene, and delete it with the scene.
    internal static bool IsNameOfAnotherFile(IReadOnlyList<PlacedFile> files, PlacedFile given, string? name)
        => name is not null
            && PathText.FolderOf(given.LibraryPath) is { } folder
            && PathText.CandidateUnder(folder, name) is { } path
            && !files.Any(file => PathText.IsSame(file.LibraryPath, path))
            && FilePathPort.IsThere(path) is not false;

    /// <summary>Whether the file that Whisparr has is one of these.</summary>
    internal static bool IsOneRecorded(IReadOnlyList<PlacedFile> files, WhisparrHeldCard card)
        => InFolder(files, card.Path).Exists(file => file.Name == card.FileName);

    internal static List<PlacedFile> InFolder(IReadOnlyList<PlacedFile> files, string? folder)
        => [.. files.Where(file => PathText.IsSame(folder, file.Folder))];

    // Whisparr goes on naming a file that was renamed until it reads the folder again. It then finds the file
    // under its new name by its content.
    private static async Task<(PlacedFile? Recorded, WhisparrAnswer? Unread)> RecordedAsync(
        LinkPass pass, int entityId, List<PlacedFile> here, bool readsAgain, CancellationToken ct)
    {
        var target = pass.Whisparr;
        while (true)
        {
            var answer = target.Counted(
                await target.Instance.ReadRecordedFilesAsync(entityId, ct).ConfigureAwait(false));
            if (answer.Value is not { } names)
            {
                return (null, answer);
            }

            var recorded = here.Find(file => names.Contains(file.Name));
            if (recorded is not null || !readsAgain)
            {
                return (recorded, null);
            }

            readsAgain = false;
            pass.Reads.Alone++;
            var read = target.Counted(await target.Instance.RescanSceneAsync(entityId, ct).ConfigureAwait(false));
            if (!read.Taken)
            {
                return (null, read);
            }
        }
    }

    private static string PathOf(PlacedFile file)
        => FolderAgreement.AsTheInstanceSpells(PathText.CandidateUnder(file.Folder, file.Name)!);

    private static async Task<WhisparrAnswer<FileReading>> ReadAsync(
        WhisparrTarget target, PlacedFile file, CancellationToken ct)
        => target.Counted(await target.Instance.ReadFileAsync(PathOf(file), ct).ConfigureAwait(false));

    // Whisparr records a file that is sent without a quality as of an unknown one, and can then download its
    // scene again. So a file it reads no quality for is not sent.
    private async Task<GivenFile> AttachAsync(
        WhisparrTarget target, string remoteId, int entityId, PlacedFile file, CancellationToken ct)
    {
        var read = await ReadAsync(target, file, ct).ConfigureAwait(false);
        if (read.Value is not { } stated)
        {
            return new GivenFile(GivenEnd.NotRead, Answer: read);
        }

        // Before the import, so that a delete of the video during it is told to Whisparr.
        await downloads.NoteAboutToBeGivenAsync(remoteId, file.VideoId, file.LibraryPath, ct).ConfigureAwait(false);
        var answer = target.Counted(
            await target.Instance
                .AttachOwnedFilesAsync(
                    [new FileToAttach(PathOf(file), PathText.LeafOf(file.Folder), entityId, stated)], ct)
                .ConfigureAwait(false));

        // An accepted import can still fail, so the file stays noted until Whisparr has it.
        if (await downloads.IsStillToTellAsync(file.VideoId, ct).ConfigureAwait(false))
        {
            if (answer.Taken)
            {
                changed.Leave();
            }
            else
            {
                changed.WaitForWhisparr();
            }
        }

        return answer.Taken
            ? new GivenFile(GivenEnd.Attached, file.Name)
            : new GivenFile(GivenEnd.NotTaken, Answer: answer);
    }

    private async Task<GivenFile> SettledAsync(
        GivenFile given, string remoteId, PlacedFile file, CancellationToken ct)
    {
        await NoteAsync(remoteId, file, ct).ConfigureAwait(false);
        return given with { FileName = file.Name };
    }

    private async Task NoteAsync(string remoteId, PlacedFile file, CancellationToken ct)
    {
        if (await downloads.NoteGivenAsync(remoteId, file.VideoId, file.LibraryPath, ct).ConfigureAwait(false))
        {
            changed.WaitForWhisparr();
        }
    }
}
