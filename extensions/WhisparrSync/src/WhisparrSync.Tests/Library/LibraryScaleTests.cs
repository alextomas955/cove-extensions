using System.Globalization;
using Cove.Core.Entities;
using Microsoft.Data.Sqlite;
using Microsoft.EntityFrameworkCore;
using SQLitePCL;
using WhisparrSync.Contracts;
using WhisparrSync.Deleting;
using WhisparrSync.Library;
using WhisparrSync.Paths;
using WhisparrSync.Tests.TestSupport;

namespace WhisparrSync.Tests.Library;

// The work is counted in SQLite virtual machine instructions and not timed, so the answer is the
// same on every machine. A read that scans the identity table once per identifier does four times
// the work for twice the library, and passes Cove's command timeout on a large one.
public sealed class LibraryScaleTests
{
    private const int Scenes = 100;

    private const int ScenesPerFolder = 10;

    private static CancellationToken TestCt => TestContext.Current.CancellationToken;

    [Fact]
    public async Task TheFolderWalkOverTwiceTheLibraryDoesAboutTwiceTheDatabaseWork()
    {
        await using var host = await WhisparrSyncHost.StartAsync();
        await using var db = host.NewContext();
        await db.Database.OpenConnectionAsync(TestCt);
        var connection = (SqliteConnection)db.Database.GetDbConnection();
        var port = new LibrarySceneIdentityPort(db, new DownloadedMoviePort(db));

        await SeedAsync(db, from: 0, count: Scenes);
        var (scenes, smaller) = await WalkAsync(port, connection);
        Assert.Equal(Scenes, scenes);

        await SeedAsync(db, from: Scenes, count: Scenes);
        (scenes, var larger) = await WalkAsync(port, connection);
        Assert.Equal(2 * Scenes, scenes);

        Assert.True(
            larger < smaller * 3,
            $"The walk over {2 * Scenes} scenes did {larger} units of work against {smaller} over {Scenes}.");
    }

    // One more than are read at once, and some have two files in the folder.
    [Fact]
    public async Task EachSceneOfAMissingFolderIsNamedOnceHoweverManyThereAre()
    {
        const int videos = LibrarySceneIdentityPort.RowsInOneRead + 1;
        await using var host = await WhisparrSyncHost.StartAsync();
        await using var db = host.NewContext();
        var folder = new Folder { Path = "/not on disk" };
        foreach (var number in Enumerable.Range(1, videos))
        {
            var video = new Video { Title = "seeded" };
            db.Add(new VideoRemoteId
            {
                Video = video,
                Endpoint = "stashdb.org/graphql",
                RemoteId = number.ToString("D8", CultureInfo.InvariantCulture),
            });
            db.AddRange(Enumerable.Range(0, number % 2 + 1).Select(copy => new VideoFile
            {
                Basename = string.Create(CultureInfo.InvariantCulture, $"{number}-{copy}.mp4"),
                ParentFolder = folder,
                Video = video,
            }));
        }

        await db.SaveChangesAsync(TestCt);

        var named = await new LibrarySceneIdentityPort(db, new DownloadedMoviePort(db))
            .StoredInMissingFolders(MetadataSource.StashDb, TestCt).ToListAsync(TestCt);

        Assert.Equal(videos, named.Count);
        Assert.Equal(videos, named.Distinct().Count());
    }

    // A library sync does this for each scene that has a file.
    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task NotingTheFileOfASceneDoesNotDoMoreWorkInALargerLibrary(bool isNotedAlready)
    {
        await using var host = await WhisparrSyncHost.StartAsync();
        await using var db = host.NewContext();
        await db.Database.OpenConnectionAsync(TestCt);
        var connection = (SqliteConnection)db.Database.GetDbConnection();
        var given = new DownloadedScenePort(
            db, new SceneFiles(new LibraryRoots(host.Configuration), new FilesLeavingTheDisk(db, TimeProvider.System)), new SerialGate<DownloadedScenePort>());

        await SeedAsync(db, from: 0, count: Scenes);
        var smaller = await NoteAsync(scene: 1);
        await SeedAsync(db, from: Scenes, count: 9 * Scenes);
        var larger = await NoteAsync(scene: 2);

        Assert.True(
            larger < smaller * 2,
            $"Noting one of {10 * Scenes} scenes did {larger} units of work against {smaller} for one of {Scenes}.");

        async Task<long> NoteAsync(int scene)
        {
            var remoteId = scene.ToString("D8", CultureInfo.InvariantCulture);
            var file = await db.Set<VideoFile>()
                .Where(row => row.Video!.RemoteIds.Any(id => id.RemoteId == remoteId))
                .Select(row => new { VideoId = row.VideoId!.Value, Path = row.ParentFolder!.Path + "/" + row.Basename })
                .FirstAsync(TestCt);
            if (isNotedAlready)
            {
                await given.NoteGivenAsync(remoteId, file.VideoId, file.Path, TestCt);
            }

            var work = await WorkOfAsync(
                connection, () => given.NoteGivenAsync(remoteId, file.VideoId, file.Path, TestCt));
            Assert.True(await db.Set<DownloadedFileEntity>().AnyAsync(row => row.RemoteId == remoteId, TestCt));
            return work;
        }
    }

    private static async Task<(int Scenes, long Work)> WalkAsync(
        LibrarySceneIdentityPort port, SqliteConnection connection)
    {
        var scenes = 0;
        var work = await WorkOfAsync(connection, async () =>
        {
            await foreach (var row in port.SceneIdentitiesByFolder(
                MetadataSource.StashDb, ["/library"], null, TestCt))
            {
                if (row.RemoteId is not null)
                {
                    scenes++;
                }
            }
        });
        return (scenes, work);
    }

    private static async Task<long> WorkOfAsync(SqliteConnection connection, Func<Task> step)
    {
        long work = 0;
        // Called once per this many instructions across every statement on the connection.
        raw.sqlite3_progress_handler(connection.Handle, 10, _ => { work++; return 0; }, null);
        try
        {
            await step();
            return work;
        }
        finally
        {
            raw.sqlite3_progress_handler(connection.Handle, 0, null, null);
        }
    }

    private static async Task SeedAsync(DbContext db, int from, int count)
    {
        var folders = Enumerable.Range(from / ScenesPerFolder, count / ScenesPerFolder)
            .Select(index => new Folder
            {
                Path = "/library/" + index.ToString("D4", CultureInfo.InvariantCulture),
            })
            .ToList();
        var videos = Enumerable.Range(0, count).Select(_ => new Video { Title = "seeded" }).ToList();
        db.AddRange(folders);
        db.AddRange(videos);
        await db.SaveChangesAsync(TestCt);

        for (var index = 0; index < count; index++)
        {
            var scene = (from + index).ToString("D8", CultureInfo.InvariantCulture);
            db.Add(new VideoFile
            {
                Basename = scene + ".mp4",
                ParentFolder = folders[index / ScenesPerFolder],
                VideoId = videos[index].Id,
            });
            db.Add(new VideoRemoteId
            {
                VideoId = videos[index].Id,
                Endpoint = "stashdb.org/graphql",
                RemoteId = scene,
            });
        }

        await db.SaveChangesAsync(TestCt);
        db.ChangeTracker.Clear();
    }
}
