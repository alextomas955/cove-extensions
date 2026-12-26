using System.Collections;
using Cove.Core.Entities;
using Microsoft.Data.Sqlite;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata;
using WhisparrSync.Identity;
using WhisparrSync.Library;
using WhisparrSync.Tests.TestSupport;

namespace WhisparrSync.Tests.Library;

// The walk reads the folders and the identifiers in two reads and joins them as it goes. These are the
// two ways the reads can disagree. No route can put a library into either, so the walk runs on its own.
public sealed class LibrarySceneIdentityPortTests
{
    private const string FirstScene = "023bacff-8d1d-4f27-bac5-bdaf833f5616";
    private const string SecondScene = "3c0a6b21-9f7d-4c58-a3e2-71b0d4f5e8a9";

    // The database decides the order of both reads. Under the rules of a language it is not the order of
    // the bytes, so a walk that compared the paths itself would pass over the second folder.
    [Fact]
    public async Task AFolderTheDatabaseSortsByTheRulesOfALanguageStillHasItsScene()
    {
        await using var host = await WhisparrSyncHost.StartAsync();
        await SortFoldersIgnoringCaseAsync(host);
        await host.Library.FileAsync("/m/blacked/scene.mp4", await host.Library.SceneAsync());
        await host.Library.FileAsync("/m/Brazzers/scene.mp4", await host.Library.SceneAsync(FirstScene));

        await using var db = host.NewContext();
        Assert.Equal([("/m/blacked", null), ("/m/Brazzers", FirstScene)], await WalkedAsync(host, db, ["/m"]));
    }

    [Fact]
    public async Task AFolderRenamedBetweenTheTwoReadsHoldsBackNoScene()
    {
        await using var host = await WhisparrSyncHost.StartAsync();
        await host.Library.FileAsync("/library/a/scene.mp4", await host.Library.SceneAsync(FirstScene));
        await host.Library.FileAsync("/library/b/scene.mp4", await host.Library.SceneAsync(SecondScene));

        await using var db = host.NewContext();
        var walked = await WalkedAsync(host, db, new RootsAskedMidWalk(() => db.Set<Folder>()
            .Where(folder => folder.Path == "/library/a")
            .ExecuteUpdate(row => row.SetProperty(folder => folder.Path, "/library/z"))));

        Assert.Equal(
            [FirstScene, SecondScene],
            walked.Select(row => row.RemoteId).OfType<string>().Order(StringComparer.Ordinal));
    }

    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    private static async Task<List<(string? Folder, string? RemoteId)>> WalkedAsync(
        WhisparrSyncHost host, DbContext db, IReadOnlyList<string> rootOrder)
    {
        var walked = new List<(string? Folder, string? RemoteId)>();
        await foreach (var row in new LibrarySceneIdentityPort(db, host.Extension.NewOptionsStore())
            .SceneIdentitiesByFolder(MetadataSource.StashDb, rootOrder, null, Ct))
        {
            walked.Add((row.Folder, row.RemoteId));
        }

        return walked;
    }

    // SQLite compares text by its bytes unless the column says otherwise. The column is declared again
    // before anything is stored.
    private static async Task SortFoldersIgnoringCaseAsync(WhisparrSyncHost host)
    {
        await using var db = host.NewContext();
        var folders = db.Model.FindEntityType(typeof(Folder))!;
        var table = folders.GetTableName()!;
        var column = folders.FindProperty(nameof(Folder.Path))!
            .GetColumnName(StoreObjectIdentifier.Table(table, folders.GetSchema()));
        var declared = $"\"{column}\" TEXT NOT NULL";

        await db.Database.OpenConnectionAsync(Ct);
        var connection = (SqliteConnection)db.Database.GetDbConnection();
        var statements = new List<string>();
        await using (var read = connection.CreateCommand())
        {
            read.CommandText =
                "SELECT sql FROM sqlite_master WHERE tbl_name = $table AND sql IS NOT NULL ORDER BY type DESC";
            read.Parameters.AddWithValue("$table", table);
            await using var rows = await read.ExecuteReaderAsync(Ct);
            while (await rows.ReadAsync(Ct))
            {
                statements.Add(rows.GetString(0));
            }
        }

        Assert.Contains(declared, statements[0], StringComparison.Ordinal);
        statements[0] = statements[0].Replace(declared, declared + " COLLATE NOCASE", StringComparison.Ordinal);

        await using var rebuild = connection.CreateCommand();
        rebuild.CommandText = string.Join(
            ";\n",
            ["PRAGMA foreign_keys = OFF", $"DROP TABLE \"{table}\"", .. statements, "PRAGMA foreign_keys = ON"]);
        await rebuild.ExecuteNonQueryAsync(Ct);
    }

    // Names no root. The walk first asks for them between its two reads.
    private sealed class RootsAskedMidWalk(Action onFirstAsked) : IReadOnlyList<string>
    {
        private Action? _onFirstAsked = onFirstAsked;

        public int Count => 0;

        public string this[int index] => throw new ArgumentOutOfRangeException(nameof(index));

        public IEnumerator<string> GetEnumerator()
        {
            Interlocked.Exchange(ref _onFirstAsked, null)?.Invoke();
            return Enumerable.Empty<string>().GetEnumerator();
        }

        IEnumerator IEnumerable.GetEnumerator() => GetEnumerator();
    }
}
