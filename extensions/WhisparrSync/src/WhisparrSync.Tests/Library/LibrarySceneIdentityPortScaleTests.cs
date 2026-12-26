using System.Globalization;
using Cove.Core.Entities;
using Microsoft.Data.Sqlite;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging.Abstractions;
using SQLitePCL;
using WhisparrSync.Identity;
using WhisparrSync.Library;
using WhisparrSync.Options;

namespace WhisparrSync.Tests.Library;

// The work is counted in SQLite virtual machine instructions rather than timed, so the answer is
// the same on every machine. A placement that scans the identity table once per identifier does
// four times the work for twice the library, which the host's command timeout turns into a failed
// run on a large one.
public sealed class LibrarySceneIdentityPortScaleTests
{
    private const int Scenes = 100;

    private const int ScenesPerFolder = 10;

    private static CancellationToken TestCt => TestContext.Current.CancellationToken;

    [Fact]
    public async Task TheFolderWalkOverTwiceTheLibraryDoesAboutTwiceTheDatabaseWork()
    {
        var (db, connection) = await CoveContextFactory.CreateSqliteContextAsync();
        await using var _ = db;
        await using var __ = connection;
        var options = new OptionsStore(new FakeStore(), NullLogger.Instance);
        await options.SaveAsync(
            new WhisparrSyncOptions
            {
                Connection = new WhisparrSyncConnection { BackstopWatermarkUtc = DateTimeOffset.UnixEpoch },
            },
            TestCt);
        var port = new LibrarySceneIdentityPort(db, options);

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

    private static async Task<(int Scenes, long Work)> WalkAsync(
        LibrarySceneIdentityPort port, SqliteConnection connection)
    {
        long work = 0;
        // Called once per this many instructions across every statement on the connection.
        raw.sqlite3_progress_handler(connection.Handle, 100, _ => { work++; return 0; }, null);
        try
        {
            var scenes = 0;
            await foreach (var row in port.SceneIdentitiesByFolder(
                MetadataSource.StashDb, ["/library"], null, TestCt))
            {
                if (row.RemoteId is not null)
                {
                    scenes++;
                }
            }

            return (scenes, work);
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
