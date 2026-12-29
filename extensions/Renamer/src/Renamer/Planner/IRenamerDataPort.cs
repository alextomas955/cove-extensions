using Renamer.Engine;

namespace Renamer.Planner;

/// <summary>One file row.</summary>
/// <remarks>
/// A null media field means the kind does not have it, and its token is left out. Paths use forward
/// slashes. <c>Format</c> is Cove's container name and may be empty. <c>BitRate</c> is in bits per second.
/// <c>IsVideoSubtitle</c> marks a text file that Cove also lists as a caption of a video.
/// <c>IsInArchive</c> marks an image inside a ZIP file, so its path is not a file on disk.
/// </remarks>
public sealed record RenamerFile(
    int FileId,
    RenamerFileKind Kind,
    string Basename,
    int ParentFolderId,
    string ParentFolderPath,
    string Format = "",
    int? Width = null,
    int? Height = null,
    double? Duration = null,
    string? VideoCodec = null,
    string? AudioCodec = null,
    double? FrameRate = null,
    IReadOnlyList<RenamerCaption>? Captions = null,
    long SizeBytes = 0,
    long? BitRate = null,
    bool IsVideoSubtitle = false,
    bool IsInArchive = false);

/// <summary><see cref="Filename"/> has no folder.</summary>
public sealed record RenamerCaption(int CaptionId, string Filename);

/// <summary>The entities a stored rule can name.</summary>
public enum RenamerEntityKind
{
    Tag,
    Performer,
}

/// <param name="TableHasRows">Whether the table holds any row, whatever names were asked for.</param>
/// <param name="Matches">Every row whose name matched, case-insensitively.</param>
public readonly record struct NameResolution(
    bool TableHasRows,
    IReadOnlyList<(int Id, string Name)> Matches);

/// <summary>How much of an item's date Cove knows. The unknown part of the stored date is a placeholder.</summary>
public enum RenamerDatePrecision
{
    Day,
    Month,
    Year,
}

/// <remarks>
/// Rules match on ids; the names are for the tokens and the reasons shown. The order of <c>TagRefs</c>
/// decides routing: the first tag with a rule wins. <c>ParentStudios</c> runs from the nearest parent up,
/// and there too the first one with a rule wins. <c>Director</c> is null except for videos.
/// </remarks>
public sealed record RenamerEntity(
    int EntityId,
    RenamerFileKind Kind,
    string? Title,
    string? Code,
    string? StudioName,
    DateOnly? Date,
    bool Organized,
    IReadOnlyList<RenamerPerformer> Performers,
    IReadOnlyList<(int Id, string Name)> TagRefs,
    IReadOnlyList<RenamerFile> Files,
    int? StudioId = null,
    IReadOnlyList<(int Id, string Name)>? ParentStudios = null,
    string? Director = null,
    RenamerDatePrecision DatePrecision = RenamerDatePrecision.Day)
{
    public IReadOnlyList<string> TagNames() => [.. TagRefs.Select(t => t.Name)];
}

/// <summary>What the planner and the executor need from Cove's database and disk.</summary>
/// <remarks>Uses only the records above, so that the planner and the engine depend on no Cove type.</remarks>
public interface IRenamerDataPort
{
    // EF Core sends one parameter per id and Postgres limits how many a query may have.
    const int LoadChunkSize = 200;

    /// <summary>Cove's library paths, in configuration order.</summary>
    /// <remarks>
    /// A folder template is rendered under one of these and never under the file's own folder. That folder is
    /// the previous run's result, so the file would move one folder deeper on every run. A file under none of
    /// them plans as <see cref="RenamerStatus.SkipUnanchored"/>.
    /// </remarks>
    IReadOnlyList<string> LibraryRoots { get; }

    /// <remarks>
    /// Returns every entity whose name matches, case-insensitively, and leaves out a name that matches none.
    /// No match in a table with rows means the entity is gone. No match in an empty table means the library
    /// cannot be read yet.
    /// </remarks>
    Task<NameResolution> ResolveNamesAsync(
        RenamerEntityKind kind, IReadOnlyList<string> names, CancellationToken ct = default);

    /// <summary><c>null</c> when the item does not exist.</summary>
    Task<RenamerEntity?> LoadEntityAsync(RenamerFileKind kind, int entityId, CancellationToken ct = default);

    /// <summary>The total for a progress bar. The walk can yield a different number if the library changes.</summary>
    Task<int> CountEntitiesAsync(RenamerFileKind kind, CancellationToken ct = default);

    /// <summary>The given paths that more than one file row names, with the number of rows.</summary>
    /// <remarks>
    /// Such a path cannot be renamed safely, because the other row may belong to another page or kind. Where
    /// <see cref="PathOps.PathsIgnoreCase"/> holds, case is ignored whatever the database collation, and a key
    /// may come back in another case than it was asked for. The dictionary compares with
    /// <see cref="PathOps.PathComparer"/>, so a lookup by the planned path still works.
    /// </remarks>
    Task<IReadOnlyDictionary<string, int>> CountSourcePathClaimsAsync(
        IReadOnlyList<string> sourcePaths, CancellationToken ct = default);

    /// <summary>The next ids after <paramref name="afterEntityId"/>, strictly ascending.</summary>
    /// <remarks>
    /// The last id is the cursor for the next page, so a row added or deleted during the walk neither skips
    /// nor repeats a page. A page shorter than <paramref name="take"/> is the last one. A library holds
    /// millions of items, so never load all ids of a kind.
    /// </remarks>
    Task<IReadOnlyList<int>> LoadEntityIdPageAsync(
        RenamerFileKind kind, int afterEntityId, int take, CancellationToken ct = default);

    /// <summary>In no defined order, and a missing id is left out.</summary>
    Task<IReadOnlyList<RenamerEntity>> LoadEntitiesAsync(RenamerFileKind kind, IReadOnlyList<int> ids, CancellationToken ct = default);

    /// <summary>Whether another file row already has this folder and name, which Cove's unique index forbids.</summary>
    Task<bool> CollisionExistsAsync(int folderId, string basename, int selfFileId, CancellationToken ct = default);

    /// <summary>The video files of a folder whose name without extension is one of <paramref name="stems"/>, in any case.</summary>
    Task<IReadOnlyList<string>> VideoNamesWithStemsAsync(
        string folderPath, IReadOnlyCollection<string> stems, CancellationToken ct = default);

    /// <summary>
    /// The other video files of the folder under which Cove lists one of <paramref name="captions"/>, each with
    /// that caption.
    /// </summary>
    Task<IReadOnlyList<(string Caption, string Video)>> OtherVideosListingAsync(
        int folderId, int selfFileId, IReadOnlyCollection<string> captions, CancellationToken ct = default);

    Task<int> GetOrCreateFolderIdAsync(string folderPath, CancellationToken ct = default);

    /// <summary>Never creates the folder row, so that a preview writes nothing. <c>null</c> when there is none.</summary>
    Task<int?> TryGetFolderIdAsync(string folderPath, CancellationToken ct = default);

    Task<bool> SourceExistsAsync(string fullPath, CancellationToken ct = default);

    /// <summary>False for a drive that is not connected, but true for an empty mount-point folder.</summary>
    Task<bool> FolderExistsAsync(string folderPath, CancellationToken ct = default);

    /// <summary>
    /// <paramref name="folderPath"/> with every folder below <paramref name="root"/> spelled as on disk. A
    /// folder that does not exist keeps the given spelling.
    /// </summary>
    Task<string> SpellingOnDiskAsync(string root, string folderPath, CancellationToken ct = default);

    /// <summary>Saves the change and returns the file's new path as Cove computed it, with forward slashes.</summary>
    /// <remarks>
    /// Throws when the save fails or the row is gone, so that the caller can move the file back on disk.
    /// </remarks>
    Task<string> ApplyAndSaveAsync(RenamerFileMutation mutation, CancellationToken ct = default);
}

/// <summary>One file's database change.</summary>
/// <remarks>
/// <c>NewParentFolderId</c> is null when the file stays in its folder. <c>EntityTitle</c> travels with the
/// file so that the title and the rename it came from are saved together. <c>MovedSidecars</c> are the names of
/// the files that moved from the old folder to the new one along with it, for the rows Cove may have of them.
/// </remarks>
public sealed record RenamerFileMutation(
    int FileId,
    string NewBasename,
    int? NewParentFolderId,
    IReadOnlyList<(int CaptionId, string NewFilename)>? CaptionRenames = null,
    RenamerEntityTitleWrite? EntityTitle = null,
    IReadOnlyList<(string OldName, string NewName)>? MovedSidecars = null);

/// <summary>A title taken from the file name, for an item that has none.</summary>
public readonly record struct RenamerEntityTitleWrite(RenamerFileKind Kind, int EntityId, string Title);
