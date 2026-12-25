using Cove.Core.Entities;
using Cove.Core.Interfaces;
using Microsoft.Data.Sqlite;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Logging.Abstractions;
using WhisparrSync.Import;

namespace WhisparrSync.Tests.TestSupport;

// A real relational library, so the host's own save is the one under test.
internal sealed class LibraryFixture : IAsyncDisposable
{
    private DbContext _db = null!;
    private SqliteConnection _connection = null!;
    private CoveConfiguration _config = null!;
    private IScanService? _scan;
    private ILogger _log = NullLogger.Instance;

    public CoveLibraryPort Port { get; private set; } = null!;

    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    public static async Task<LibraryFixture> CreateAsync(
        IReadOnlyList<string>? configuredEndpoints = null,
        IScanService? scan = null,
        ILogger? log = null,
        IMetadataServerService? metadata = null)
    {
        var fixture = new LibraryFixture();
        (fixture._db, fixture._connection) = await CoveContextFactory.CreateSqliteContextAsync();

        var config = new CoveConfiguration();
        foreach (var endpoint in configuredEndpoints ?? [])
        {
            config.Scraping.MetadataServers.Add(new MetadataServerInstance { Endpoint = endpoint });
        }

        fixture._config = config;
        fixture._scan = scan;
        fixture._log = log ?? NullLogger.Instance;
        fixture.Reconfigure(metadata);
        return fixture;
    }

    // A metadata double that has to reach back into this fixture cannot be constructed before it, so it
    // is supplied afterwards rather than the fixture being built in two halves.
    public void Reconfigure(IMetadataServerService? metadata)
        => Port = new CoveLibraryPort(_db, _scan, metadata, _config, _log);

    public void DropTheConnection() => _connection.Close();

    public async Task<string?> TitleOfAsync(int videoId)
        => (await _db.Set<Video>().AsNoTracking().FirstAsync(video => video.Id == videoId, Ct)).Title;

    // Outside this context's change tracking, as the host's import writes from a scope of its own.
    public Task RetitleOutsideTheContextAsync(int videoId, string title)
        => _db.Set<Video>()
            .Where(video => video.Id == videoId)
            .ExecuteUpdateAsync(setters => setters.SetProperty(video => video.Title, title), Ct);

    // The file's stored path is left for the host's own save to compute from the folder, so the fixture
    // does not supply the value a read then checks.
    public async Task<int> SeedVideoWithFileAsync(
        string path, string? title = null, DateOnly? date = null)
    {
        var videoId = await SeedVideoAsync(title, date);
        await AttachFileAsync(videoId, path);
        return videoId;
    }

    public async Task<int> SeedVideoAsync(string? title = null, DateOnly? date = null)
    {
        var video = new Video { Title = title, Date = date };
        _db.Add(video);
        await _db.SaveChangesAsync(Ct);
        return video.Id;
    }

    public async Task<int> AttachFileAsync(int videoId, string path)
    {
        var file = new VideoFile
        {
            Basename = path[(path.LastIndexOf('/') + 1)..],
            ParentFolder = await FolderAsync(path[..path.LastIndexOf('/')]),
            VideoId = videoId,
        };
        _db.Add(file);
        await _db.SaveChangesAsync(Ct);
        return file.Id;
    }

    // What Renamer's save does: the row keeps its key and the host recomputes its path.
    public async Task RenameFileAsync(int fileId, string basename)
    {
        (await _db.Set<VideoFile>().FirstAsync(file => file.Id == fileId, Ct)).Basename = basename;
        await _db.SaveChangesAsync(Ct);
    }

    public async Task<int> FileIdAtAsync(string path)
        => (await _db.Set<VideoFile>().AsNoTracking().FirstAsync(file => file.Path == path, Ct)).Id;

    public async Task SeedIdentityAsync(int videoId, string endpoint, string remoteId)
    {
        _db.Add(new VideoRemoteId { VideoId = videoId, Endpoint = endpoint, RemoteId = remoteId });
        await _db.SaveChangesAsync(Ct);
    }

    public Task<List<VideoRemoteId>> IdentityRowsAsync()
        => _db.Set<VideoRemoteId>().AsNoTracking().ToListAsync(Ct);

    public Task<int> IdentityRowCountAsync()
        => _db.Set<VideoRemoteId>().AsNoTracking().CountAsync(Ct);

    // The item's own file-count figure, which the host recomputes on every save.
    public async Task<int> FileCountOfAsync(int videoId)
        => (await _db.Set<Video>().AsNoTracking().FirstAsync(video => video.Id == videoId, Ct))
            .FileCount;

    // The path of the file the host plays and streams for the item, or null where it names none.
    public async Task<string?> PrimaryFilePathOfAsync(int videoId)
    {
        var primary = (await _db.Set<Video>().AsNoTracking().FirstAsync(video => video.Id == videoId, Ct))
            .PrimaryFileId;
        return primary is null
            ? null
            : (await _db.Set<VideoFile>().AsNoTracking().FirstAsync(file => file.Id == primary, Ct)).Path;
    }

    public async Task<List<(string Path, int? VideoId)>> FilesAsync()
        => [.. (await _db.Set<VideoFile>().AsNoTracking().ToListAsync(Ct))
            .Select(file => (file.Path, file.VideoId))
            .OrderBy(row => row.Path, StringComparer.Ordinal)];

    public async ValueTask DisposeAsync()
    {
        await _db.DisposeAsync();
        await _connection.DisposeAsync();
    }

    private async Task<Folder> FolderAsync(string path)
        => await _db.Set<Folder>().FirstOrDefaultAsync(folder => folder.Path == path, Ct)
            ?? await AddFolderAsync(path);

    private async Task<Folder> AddFolderAsync(string path)
    {
        var folder = new Folder { Path = path };
        _db.Add(folder);
        await _db.SaveChangesAsync(Ct);
        return folder;
    }
}
