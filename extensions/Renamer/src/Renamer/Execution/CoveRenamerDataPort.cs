using System.Linq.Expressions;
using Cove.Core.Entities;
using Cove.Core.Enums;
using Cove.Core.Interfaces;
using Cove.Extensions.Shared;
using Microsoft.EntityFrameworkCore;
using Renamer.Engine;
using Renamer.Planner;

namespace Renamer.Execution;

// Works against DbContext because Cove.Data, where CoveContext lives, is not available to extensions. Cove
// registers its CoveContext as DbContext. One instance per scope: a DbContext is not thread-safe.
public class CoveRenamerDataPort : IRenamerDataPort
{
    // A video row can have an extension that Cove does not scan for: one from an import, or one that a user
    // took off the list after the scan.
    private static readonly string[] OtherVideoExtensions =
        [.. new CoveConfiguration().VideoExtensions, ".ts", ".m2ts", ".mts", ".vob", ".ogv", ".ogm", ".3gp", ".divx"];

    private readonly DbContext _db;
    private readonly CoveConfiguration? _config;

    private readonly Dictionary<string, string> _spellingOnDisk = new(StringComparer.Ordinal);
    private readonly Dictionary<string, Folder> _rowInAnotherCase = new(StringComparer.Ordinal);

    public CoveRenamerDataPort(DbContext db, CoveConfiguration? config = null)
    {
        _db = db;
        _config = config;
    }

    public IReadOnlyList<string> LibraryRoots => ReadLibraryRoots(_config);

    public static IReadOnlyList<string> ReadLibraryRoots(CoveConfiguration? config) =>
        config is null
            ? []
            : [.. config.CovePaths
                .Select(p => p.Path)
                .Where(p => !string.IsNullOrWhiteSpace(p))
                .Select(Canonical)];

    // One spelling for each library path. The settings page stores the string it got from this list and looks
    // for it here again, so two spellings of one folder would be two folders.
    private static string Canonical(string path)
    {
        string normalized = PathOps.NormalizeSlash(path).TrimEnd('/');

        // "/" must not become empty, because an empty root means "the library path containing the file".
        return normalized.Length == 0 ? "/" : normalized;
    }

    public async Task<NameResolution> ResolveNamesAsync(
        RenamerEntityKind kind, IReadOnlyList<string> names, CancellationToken ct = default)
    {
        bool hasRows = kind switch
        {
            RenamerEntityKind.Tag => await _db.Set<Tag>().AsNoTracking().AnyAsync(ct),
            RenamerEntityKind.Performer => await _db.Set<Performer>().AsNoTracking().AnyAsync(ct),
            _ => false,
        };

        if (names.Count == 0)
        {
            return new NameResolution(hasRows, []);
        }

        // Postgres compares with case by default, and EF cannot translate a compare that ignores it, so both
        // sides are lowercased in the query.
        var wanted = names.Select(n => n.ToLowerInvariant()).Distinct().ToList();

        IReadOnlyList<(int Id, string Name)> matches = kind switch
        {
            RenamerEntityKind.Tag => await _db.Set<Tag>().AsNoTracking()
                .Where(TagNamed(wanted))
                .Select(t => new ValueTuple<int, string>(t.Id, t.Name))
                .ToListAsync(ct),
            RenamerEntityKind.Performer => await _db.Set<Performer>().AsNoTracking()
                .Where(PerformerNamed(wanted))
                .Select(p => new ValueTuple<int, string>(p.Id, p.Name))
                .ToListAsync(ct),
            _ => [],
        };

        return new NameResolution(hasRows, matches);
    }

    public virtual async Task<RenamerEntity?> LoadEntityAsync(RenamerFileKind kind, int entityId, CancellationToken ct = default)
        => kind switch
        {
            RenamerFileKind.Video => await VideoQuery().FirstOrDefaultAsync(x => x.Id == entityId, ct) is { } v
                ? MapVideoEntity(v) : null,
            RenamerFileKind.Image => await ImageQuery().FirstOrDefaultAsync(x => x.Id == entityId, ct) is { } i
                ? MapImageEntity(i) : null,
            RenamerFileKind.Audio => await AudioQuery().FirstOrDefaultAsync(x => x.Id == entityId, ct) is { } a
                ? MapAudioEntity(a) : null,
            RenamerFileKind.Text => await LoadTextsAsync([entityId], ct) is [var t] ? t : null,
        };

    // How many ancestors of a studio are read. EF cannot take the number of Include levels from a constant, so
    // change this together with the ".Parent" chain in each query below.
    internal const int MaxParentDepth = 3;

    public async Task<IReadOnlyList<RenamerEntity>> LoadEntitiesAsync(
        RenamerFileKind kind, IReadOnlyList<int> ids, CancellationToken ct = default)
    {
        if (ids.Count == 0)
        {
            return [];
        }

        return kind switch
        {
            RenamerFileKind.Video => await LoadChunkedAsync(VideoQuery(), ids, MapVideoEntity, ct),
            RenamerFileKind.Image => await LoadChunkedAsync(ImageQuery(), ids, MapImageEntity, ct),
            RenamerFileKind.Audio => await LoadChunkedAsync(AudioQuery(), ids, MapAudioEntity, ct),
            RenamerFileKind.Text => await LoadTextsAsync(ids, ct),
        };
    }

    private async Task<IReadOnlyList<RenamerEntity>> LoadTextsAsync(IReadOnlyList<int> ids, CancellationToken ct)
    {
        var texts = await LoadChunkedAsync(TextQuery(), ids, MapTextEntity, ct);
        var subtitles = new HashSet<int>();
        foreach (var chunk in ids.Chunk(IRenamerDataPort.LoadChunkSize))
        {
            subtitles.UnionWith(await _db.Set<TextFile>().AsNoTracking()
                .Where(t => chunk.Contains(t.TextDocumentId!.Value)
                    && _db.Set<VideoCaption>().Any(c =>
                        c.File!.ParentFolderId == t.ParentFolderId && c.Filename == t.Basename))
                .Select(t => t.Id)
                .ToListAsync(ct));
        }

        return [.. texts.Select(t => t with
        {
            Files = [.. t.Files.Select(f => f with { IsVideoSubtitle = subtitles.Contains(f.FileId) })],
        })];
    }

    private static async Task<IReadOnlyList<RenamerEntity>> LoadChunkedAsync<T>(
        IQueryable<T> query, IReadOnlyList<int> ids, Func<T, RenamerEntity> map, CancellationToken ct)
        where T : BaseEntity
    {
        var result = new List<RenamerEntity>(ids.Count);
        foreach (var chunk in ids.Chunk(IRenamerDataPort.LoadChunkSize))
        {
            var rows = await query.Where(x => chunk.Contains(x.Id)).ToListAsync(ct);
            result.AddRange(rows.Select(map));
        }

        return result;
    }

    // Split, because one joined statement returns a row for each combination of file, performer and tag.
    private IQueryable<Video> VideoQuery() => _db.Set<Video>()
        .AsNoTracking()
        .Include(x => x.Studio!.Parent!.Parent!.Parent)
        .Include(x => x.Files).ThenInclude(f => f.ParentFolder)
        .Include(x => x.Files).ThenInclude(f => f.Captions)
        .Include(x => x.VideoPerformers).ThenInclude(vp => vp.Performer)
        .Include(x => x.VideoTags).ThenInclude(vt => vt.Tag)
        .AsSplitQuery();

    private IQueryable<Image> ImageQuery() => _db.Set<Image>()
        .AsNoTracking()
        .Include(x => x.Studio!.Parent!.Parent!.Parent)
        .Include(x => x.Files).ThenInclude(f => f.ParentFolder)
        .Include(x => x.ImagePerformers).ThenInclude(ip => ip.Performer)
        .Include(x => x.ImageTags).ThenInclude(it => it.Tag)
        .AsSplitQuery();

    private IQueryable<Audio> AudioQuery() => _db.Set<Audio>()
        .AsNoTracking()
        .Include(x => x.Studio!.Parent!.Parent!.Parent)
        .Include(x => x.Files).ThenInclude(f => f.ParentFolder)
        .Include(x => x.AudioPerformers).ThenInclude(ap => ap.Performer)
        .Include(x => x.AudioTags).ThenInclude(at => at.Tag)
        .AsSplitQuery();

    private IQueryable<TextDocument> TextQuery() => _db.Set<TextDocument>()
        .AsNoTracking()
        .Include(x => x.Studio!.Parent!.Parent!.Parent)
        .Include(x => x.Files).ThenInclude(f => f.ParentFolder)
        .Include(x => x.TextPerformers).ThenInclude(tp => tp.Performer)
        .Include(x => x.TextTags).ThenInclude(tt => tt.Tag)
        .AsSplitQuery();

    // Files are in id order, because the first one decides the borrowed title.
    private static RenamerEntity MapVideoEntity(Video v) => new(
        v.Id, RenamerFileKind.Video, v.Title, v.Code, v.Studio?.Name, v.Date, v.Organized,
        [.. v.VideoPerformers
            .Where(p => p.Performer is not null && p.Performer.Name.Length > 0)
            .Select(p => new RenamerPerformer(p.Performer!.Id, p.Performer.Name, p.Performer.Gender?.ToString()))],
        [.. v.VideoTags.Where(t => t.Tag is not null && t.Tag.Name.Length > 0).Select(t => (t.Tag!.Id, t.Tag.Name))],
        [.. v.Files.OrderBy(f => f.Id).Select(MapVideoFile)],
        StudioId: v.StudioId,
        ParentStudios: WalkParentStudios(v.Studio),
        Director: v.Director,
        DatePrecision: PrecisionOf(v.DatePrecision));

    private static RenamerEntity MapImageEntity(Image i) => new(
        i.Id, RenamerFileKind.Image, i.Title, i.Code, i.Studio?.Name, i.Date, i.Organized,
        [.. i.ImagePerformers
            .Where(p => p.Performer is not null && p.Performer.Name.Length > 0)
            .Select(p => new RenamerPerformer(p.Performer!.Id, p.Performer.Name, p.Performer.Gender?.ToString()))],
        [.. i.ImageTags.Where(t => t.Tag is not null && t.Tag.Name.Length > 0).Select(t => (t.Tag!.Id, t.Tag.Name))],
        [.. i.Files.OrderBy(f => f.Id).Select(MapImageFile)],
        StudioId: i.StudioId,
        ParentStudios: WalkParentStudios(i.Studio),
        DatePrecision: PrecisionOf(i.DatePrecision));

    private static RenamerEntity MapAudioEntity(Audio a) => new(
        a.Id, RenamerFileKind.Audio, a.Title, a.Code, a.Studio?.Name, a.Date, a.Organized,
        [.. a.AudioPerformers
            .Where(p => p.Performer is not null && p.Performer.Name.Length > 0)
            .Select(p => new RenamerPerformer(p.Performer!.Id, p.Performer.Name, p.Performer.Gender?.ToString()))],
        [.. a.AudioTags.Where(t => t.Tag is not null && t.Tag.Name.Length > 0).Select(t => (t.Tag!.Id, t.Tag.Name))],
        [.. a.Files.OrderBy(f => f.Id).Select(MapAudioFile)],
        StudioId: a.StudioId,
        ParentStudios: WalkParentStudios(a.Studio),
        DatePrecision: PrecisionOf(a.DatePrecision));

    private static RenamerEntity MapTextEntity(TextDocument t) => new(
        t.Id, RenamerFileKind.Text, t.Title, t.Code, t.Studio?.Name, t.Date, t.Organized,
        [.. t.TextPerformers
            .Where(p => p.Performer is not null && p.Performer.Name.Length > 0)
            .Select(p => new RenamerPerformer(p.Performer!.Id, p.Performer.Name, p.Performer.Gender?.ToString()))],
        [.. t.TextTags.Where(x => x.Tag is not null && x.Tag.Name.Length > 0).Select(x => (x.Tag!.Id, x.Tag.Name))],
        [.. t.Files.OrderBy(f => f.Id).Select(MapTextFile)],
        StudioId: t.StudioId,
        ParentStudios: WalkParentStudios(t.Studio),
        DatePrecision: PrecisionOf(t.DatePrecision));

    private static RenamerDatePrecision PrecisionOf(DatePrecision stored) => stored switch
    {
        DatePrecision.Day => RenamerDatePrecision.Day,
        DatePrecision.Month => RenamerDatePrecision.Month,
        DatePrecision.Year => RenamerDatePrecision.Year,
    };

    public async Task<int> CountEntitiesAsync(RenamerFileKind kind, CancellationToken ct = default) => kind switch
    {
        RenamerFileKind.Video => await _db.Set<Video>().AsNoTracking().CountAsync(ct),
        RenamerFileKind.Image => await _db.Set<Image>().AsNoTracking().CountAsync(ct),
        RenamerFileKind.Audio => await _db.Set<Audio>().AsNoTracking().CountAsync(ct),
        RenamerFileKind.Text => await _db.Set<TextDocument>().AsNoTracking().CountAsync(ct),
    };

    public async Task<IReadOnlyDictionary<string, int>> CountSourcePathClaimsAsync(
        IReadOnlyList<string> sourcePaths, CancellationToken ct = default)
    {
        ArgumentNullException.ThrowIfNull(sourcePaths);

        var claims = new Dictionary<string, int>(PathOps.PathComparer);

        foreach (var chunk in sourcePaths.Distinct(PathOps.PathComparer).Chunk(IRenamerDataPort.LoadChunkSize))
        {
            // A database that compares with case would see two rows for one file as two paths. Cove has an
            // index on upper(Path).
            var rows = PathOps.PathsIgnoreCase
                ? await FoldedClaimsAsync(chunk, ct)
                : await ExactClaimsAsync(chunk, ct);

            foreach (var row in rows)
            {
                claims[row.Path] = row.Claims;
            }
        }

        return claims;
    }

    private sealed record PathClaims(string Path, int Claims);

    private Task<List<PathClaims>> ExactClaimsAsync(string[] paths, CancellationToken ct) =>
        _db.Set<BaseFileEntity>().AsNoTracking()
            .Where(f => paths.Contains(f.Path))
            .GroupBy(f => f.Path)
            .Where(g => g.Count() > 1)
            .Select(g => new PathClaims(g.Key, g.Count()))
            .ToListAsync(ct);

    private Task<List<PathClaims>> FoldedClaimsAsync(string[] paths, CancellationToken ct)
    {
        // The keys come back in upper case, which the caller's dictionary ignores.
        var folded = UpperCaseForms(paths);

        return _db.Set<BaseFileEntity>().AsNoTracking()
            .Where(FileAt(folded))
            .GroupBy(FoldedPath)
            .Where(g => g.Count() > 1)
            .Select(g => new PathClaims(g.Key, g.Count()))
            .ToListAsync(ct);
    }

    // EF Core translates ToLower() and ToUpper() to SQL, and has no translation for the overloads that take a
    // culture. Put only query expressions here, because in code that .NET runs these warnings are right.
#pragma warning disable CA1304, CA1311
    private static readonly Expression<Func<BaseFileEntity, string>> FoldedPath = f => f.Path.ToUpper();

    private static Expression<Func<BaseFileEntity, bool>> FileAt(List<string> folded)
        => f => folded.Contains(f.Path.ToUpper());

    private static Expression<Func<VideoFile, bool>> VideoFileAt(List<string> folded)
        => f => folded.Contains(f.Path.ToUpper());

    private static Expression<Func<Folder, bool>> FolderAt(List<string> folded)
        => f => folded.Contains(f.Path.ToUpper());

    private static Expression<Func<Tag, bool>> TagNamed(List<string> lowered)
        => t => lowered.Contains(t.Name.ToLower());

    private static Expression<Func<Performer, bool>> PerformerNamed(List<string> lowered)
        => p => lowered.Contains(p.Name.ToLower());
#pragma warning restore CA1304, CA1311

    // The locale of the database decides what upper() does to a letter such as an accented one. Cove's own
    // Postgres changes only a to z. Both forms are sent, because EF runs a ToUpper on a parameter in .NET.
    private static List<string> UpperCaseForms(IEnumerable<string> paths)
        => [.. paths
            .SelectMany(p => new[]
            {
                p.ToUpperInvariant(),
                string.Concat(p.Select(c => char.IsAsciiLetterLower(c) ? char.ToUpperInvariant(c) : c)),
            })
            .Distinct(StringComparer.Ordinal)];

    public async Task<IReadOnlyList<int>> LoadEntityIdPageAsync(
        RenamerFileKind kind, int afterEntityId, int take, CancellationToken ct = default)
    {
        // In id order, because the caller's cursor is the last id of the page.
        if (take <= 0)
        {
            return [];
        }

        return kind switch
        {
            RenamerFileKind.Video => await IdPageAsync<Video>(afterEntityId, take, ct),
            RenamerFileKind.Image => await IdPageAsync<Image>(afterEntityId, take, ct),
            RenamerFileKind.Audio => await IdPageAsync<Audio>(afterEntityId, take, ct),
            RenamerFileKind.Text => await IdPageAsync<TextDocument>(afterEntityId, take, ct),
        };
    }

    private async Task<IReadOnlyList<int>> IdPageAsync<T>(int afterEntityId, int take, CancellationToken ct)
        where T : BaseEntity
        => await _db.Set<T>().AsNoTracking()
            .Where(e => e.Id > afterEntityId).OrderBy(e => e.Id).Take(take).Select(e => e.Id).ToArrayAsync(ct);

    // Leaves out the file itself, so that a rename that changes only case is no collision.
    public virtual async Task<bool> CollisionExistsAsync(int folderId, string basename, int selfFileId, CancellationToken ct = default)
        => await _db.Set<BaseFileEntity>()
            .AnyAsync(f => f.ParentFolderId == folderId && f.Basename == basename && f.Id != selfFileId, ct);

    public async Task<IReadOnlyList<string>> VideoNamesWithStemsAsync(
        string folderPath, IReadOnlyCollection<string> stems, CancellationToken ct = default)
    {
        // Whole paths, because Cove has an index on upper(Path). A search for the start of a name would read
        // every row of the folder.
        var extensions = (_config?.VideoExtensions ?? [])
            .Concat(OtherVideoExtensions)
            .Distinct(StringComparer.OrdinalIgnoreCase)
            .ToList();
        var paths = UpperCaseForms(
            stems.SelectMany(stem => extensions.Select(ext => PathOps.JoinPath(folderPath, stem + ext))));
        return await _db.Set<VideoFile>().AsNoTracking()
            .Where(VideoFileAt(paths))
            .Select(f => f.Basename)
            .ToListAsync(ct);
    }

    public async Task<IReadOnlyList<(string Caption, string Video)>> OtherVideosListingAsync(
        int folderId, int selfFileId, IReadOnlyCollection<string> captions, CancellationToken ct = default)
        => [.. (await _db.Set<VideoCaption>().AsNoTracking()
            .Where(c => captions.Contains(c.Filename) && c.FileId != selfFileId && c.File!.ParentFolderId == folderId)
            .Select(c => new { c.Filename, c.File!.Basename })
            .ToListAsync(ct)).Select(c => (c.Filename, c.Basename))];

    public async Task<int> GetOrCreateFolderIdAsync(string folderPath, CancellationToken ct = default)
        => (await GetOrCreateFolderAsync(folderPath, ct)).Id;

    public async Task<int?> TryGetFolderIdAsync(string folderPath, CancellationToken ct = default)
    {
        var normalized = PathOps.NormalizeSlash(folderPath);
        var existing = await _db.Set<Folder>().AsNoTracking()
            .FirstOrDefaultAsync(f => normalized == f.Path, ct);
        return existing?.Id;
    }

    public Task<bool> SourceExistsAsync(string fullPath, CancellationToken ct = default)
    {
        return Task.FromResult(File.Exists(PathOps.ToNative(fullPath)));
    }

    public Task<bool> FolderExistsAsync(string folderPath, CancellationToken ct = default)
        => Task.FromResult(Directory.Exists(PathOps.ToNative(folderPath)));

    public Task<string> SpellingOnDiskAsync(string root, string folderPath, CancellationToken ct = default)
    {
        string current = PathOps.NormalizeSlash(root).TrimEnd('/');
        string[] below = PathOps.NormalizeSlash(folderPath)[current.Length..]
            .Split('/', StringSplitOptions.RemoveEmptyEntries);
        if (below.Length == 0)
        {
            return Task.FromResult(folderPath);
        }

        for (int i = 0; i < below.Length; i++)
        {
            ct.ThrowIfCancellationRequested();
            string asked = $"{current}/{below[i]}";
            if (!Directory.Exists(PathOps.ToNative(asked)))
            {
                return Task.FromResult($"{current}/{string.Join('/', below[i..])}");
            }

            current = SpellingOf(current, below[i]);
        }

        return Task.FromResult(current);
    }

    // Remembered, because a parent folder can hold very many folders and the files of one page often go to the same
    // few. Cleared when it is full, because a scan of the whole library uses one port.
    private string SpellingOf(string parent, string name)
    {
        string asked = $"{parent}/{name}";
        if (_spellingOnDisk.TryGetValue(asked, out var known))
        {
            return known;
        }

        List<string> spellings;
        try
        {
            spellings = [.. Directory.EnumerateDirectories(PathOps.ToNative(parent + "/"))
                .Select(path => Path.GetFileName(path))
                .Where(n => string.Equals(n, name, StringComparison.OrdinalIgnoreCase))];
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            // A folder can allow files in it to be opened and still refuse to be listed.
            return asked;
        }

        if (_spellingOnDisk.Count >= IRenamerDataPort.LoadChunkSize)
        {
            _spellingOnDisk.Clear();
        }

        // The exact name wins, because a case-sensitive folder can hold both.
        return _spellingOnDisk[asked] =
            spellings.Contains(name) ? asked : $"{parent}/{spellings.FirstOrDefault(name)}";
    }

    // Cove's scan gives a row the spelling on disk, but not when a second row already has that spelling. The
    // files of the first one then stay apart. No index serves this, so it is asked only when no row has the exact
    // path, and a row it finds is remembered, because an undo asks again for each file.
    private async Task<Folder?> FindInAnotherCaseAsync(string folderPath, CancellationToken ct)
    {
        if (!PathOps.PathsIgnoreCase || !Directory.Exists(PathOps.ToNative(folderPath)))
        {
            return null;
        }

        if (_rowInAnotherCase.TryGetValue(folderPath, out var known))
        {
            return known;
        }

        var folded = UpperCaseForms([folderPath]);
        var rows = await _db.Set<Folder>().AsNoTracking()
            .Where(FolderAt(folded))
            .OrderBy(f => f.Id)
            .ToListAsync(ct);

        // A case-sensitive volume can hold both spellings as two folders.
        string volume = Path.GetPathRoot(PathOps.ToNative(folderPath))!;
        string onDisk = await SpellingOnDiskAsync(volume, folderPath, ct);
        foreach (var row in rows)
        {
            if (await SpellingOnDiskAsync(volume, row.Path, ct) == onDisk)
            {
                if (_rowInAnotherCase.Count >= IRenamerDataPort.LoadChunkSize)
                {
                    _rowInAnotherCase.Clear();
                }

                return _rowInAnotherCase[folderPath] = row;
            }
        }

        return null;
    }

    private async Task<Folder> GetOrCreateFolderAsync(string folderPath, CancellationToken ct = default)
    {
        var normalized = PathOps.NormalizeSlash(folderPath);
        // Not tracked, because the save after the move reads the row again and a scan can change it meanwhile.
        var existing = await _db.Set<Folder>().AsNoTracking().FirstOrDefaultAsync(f => normalized == f.Path, ct);
        if (existing is not null)
        {
            return existing;
        }

        if (await FindInAnotherCaseAsync(normalized, ct) is { } sameFolder)
        {
            return sameFolder;
        }

        var folder = new Folder { Path = normalized, ModTime = DateTime.UtcNow };
        _db.Set<Folder>().Add(folder);
        try
        {
            await _db.SaveAndForgetAsync(ct);  // the row has to be saved for its Id
            return folder;
        }
        catch (DbUpdateException)
        {
            // Another rename or a scan can add the folder after the look above.
            var winner = await _db.Set<Folder>().AsNoTracking().FirstOrDefaultAsync(f => normalized == f.Path, ct);
            if (winner is null)
            {
                throw;
            }

            return winner;
        }
    }

    public virtual async Task<string> ApplyAndSaveAsync(
        RenamerFileMutation mutation, CancellationToken ct = default)
    {
        var file = await _db.Set<BaseFileEntity>()
            .Include(f => f.ParentFolder)
            .FirstOrDefaultAsync(f => f.Id == mutation.FileId, ct)
            ?? throw new InvalidOperationException($"file {mutation.FileId} not found");

        // All reads come before the first change. The context is used again, so a change left behind by a
        // failed read would be sent by the next save.
        int folderId = mutation.NewParentFolderId ?? file.ParentFolderId;
        var folder = folderId == file.ParentFolderId
            ? file.ParentFolder
            : await _db.Set<Folder>().FirstOrDefaultAsync(f => f.Id == folderId, ct);

        List<VideoCaption> captions = [];
        if (mutation.CaptionRenames is { Count: > 0 } && file is VideoFile vf)
        {
            // Queried, because file.Captions is empty here: nothing has loaded these captions with tracking. A
            // test that adds a caption through the same context does see it filled.
            var captionIds = mutation.CaptionRenames.Select(cr => cr.CaptionId).ToList();
            captions = await _db.Set<VideoCaption>()
                .Where(c => c.FileId == vf.Id && captionIds.Contains(c.Id))
                .ToListAsync(ct);
        }

        var sidecars = mutation.MovedSidecars ?? [];
        int oldFolderId = file.ParentFolderId;
        List<BaseFileEntity> sidecarRows = [];
        if (sidecars.Count > 0)
        {
            var oldNames = sidecars.Select(s => s.OldName).ToList();
            var newNames = sidecars.Select(s => s.NewName).ToList();
            sidecarRows = await _db.Set<BaseFileEntity>()
                .Where(f => (f.ParentFolderId == oldFolderId && oldNames.Contains(f.Basename))
                    || (f.ParentFolderId == folderId && newNames.Contains(f.Basename)))
                .ToListAsync(ct);
        }

        if (mutation.EntityTitle is RenamerEntityTitleWrite titleWrite)
        {
            await ApplyDerivedTitleAsync(titleWrite, ct);
        }

        file.Basename = mutation.NewBasename;
        file.ParentFolderId = folderId;
        // ComputeFilePaths reads the navigation, not the id.
        file.ParentFolder = folder;
        foreach (var caption in captions)
        {
            caption.Filename = mutation.CaptionRenames!.First(cr => cr.CaptionId == caption.Id).NewFilename;
        }

        // Cove can list a subtitle as a text item too, and that item has to keep naming its file. A row that already
        // has the new name keeps it, because Cove allows one row for each name in a folder.
        foreach (var (oldName, newName) in sidecars)
        {
            var row = sidecarRows.Find(f => f.ParentFolderId == oldFolderId && f.Basename == oldName);
            if (row is not null && !sidecarRows.Exists(f => f.ParentFolderId == folderId && f.Basename == newName))
            {
                row.Basename = newName;
                row.ParentFolderId = folderId;
                row.ParentFolder = folder;
            }
        }

        await SaveFileAsync(file, ct);
        return file.Path;
    }

    private async Task SaveFileAsync(BaseFileEntity file, CancellationToken ct)
    {
        try
        {
            await _db.SaveAndForgetAsync(ct);
        }
        catch (Exception)
        {
            // Cove commits the file first and then reads and saves the counts of its video. That fails when
            // something else gave the video another primary file in between. Moving the file back would leave its
            // row with a name that is not there.
            if (!await _db.Set<BaseFileEntity>().AnyAsync(f => f.Id == file.Id && f.Path == file.Path, ct))
            {
                throw;
            }
        }
    }

    // Checks the title again, because the user may have typed one since the preview. The caller's save carries
    // the change, so the title and the rename are stored together.
    private Task ApplyDerivedTitleAsync(RenamerEntityTitleWrite write, CancellationToken ct) => write.Kind switch
    {
        RenamerFileKind.Video => FillTitleAsync<Video>(write, x => x.Title, x => x.Title = write.Title, ct),
        RenamerFileKind.Image => FillTitleAsync<Image>(write, x => x.Title, x => x.Title = write.Title, ct),
        RenamerFileKind.Audio => FillTitleAsync<Audio>(write, x => x.Title, x => x.Title = write.Title, ct),
        RenamerFileKind.Text => FillTitleAsync<TextDocument>(write, x => x.Title, x => x.Title = write.Title, ct),
    };

    private async Task FillTitleAsync<T>(
        RenamerEntityTitleWrite write, Func<T, string?> title, Action<T> setTitle, CancellationToken ct)
        where T : BaseEntity
    {
        var entity = await _db.Set<T>().FirstOrDefaultAsync(x => x.Id == write.EntityId, ct);
        if (entity is not null && string.IsNullOrEmpty(title(entity)))
        {
            setTitle(entity);
        }
    }

    // Nearest parent first. The limit also ends a chain that refers to itself.
    private static List<(int Id, string Name)> WalkParentStudios(Studio? studio)
    {
        var chain = new List<(int Id, string Name)>(MaxParentDepth);
        var current = studio?.Parent;
        for (int hops = 0; current is not null && hops < MaxParentDepth; hops++)
        {
            chain.Add((current.Id, current.Name));
            current = current.Parent;
        }

        return chain;
    }

    private static RenamerFile MapVideoFile(VideoFile f) => new(
        FileId: f.Id, Kind: RenamerFileKind.Video, Basename: f.Basename,
        ParentFolderId: f.ParentFolderId, ParentFolderPath: f.ParentFolder?.Path ?? "",
        Format: f.Format, Width: f.Width, Height: f.Height, Duration: f.Duration,
        VideoCodec: f.VideoCodec, AudioCodec: f.AudioCodec, FrameRate: f.FrameRate,
        Captions: [.. f.Captions.Select(c => new RenamerCaption(c.Id, c.Filename))],
        SizeBytes: f.Size,
        BitRate: f.BitRate);

    private static RenamerFile MapImageFile(ImageFile f) => new(
        FileId: f.Id, Kind: RenamerFileKind.Image, Basename: f.Basename,
        ParentFolderId: f.ParentFolderId, ParentFolderPath: f.ParentFolder?.Path ?? "",
        Format: f.Format, Width: f.Width, Height: f.Height,
        SizeBytes: f.Size,
        IsInArchive: f.ZipFileId is not null);

    private static RenamerFile MapAudioFile(AudioFile f) => new(
        FileId: f.Id, Kind: RenamerFileKind.Audio, Basename: f.Basename,
        ParentFolderId: f.ParentFolderId, ParentFolderPath: f.ParentFolder?.Path ?? "",
        Format: f.Format, Duration: f.Duration, AudioCodec: f.AudioCodec,
        SizeBytes: f.Size,
        BitRate: f.BitRate);

    private static RenamerFile MapTextFile(TextFile f) => new(
        FileId: f.Id, Kind: RenamerFileKind.Text, Basename: f.Basename,
        ParentFolderId: f.ParentFolderId, ParentFolderPath: f.ParentFolder?.Path ?? "",
        Format: f.Format,
        SizeBytes: f.Size);
}
