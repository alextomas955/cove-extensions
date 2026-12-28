using Microsoft.EntityFrameworkCore;
using WhisparrSync.Whisparr;

namespace WhisparrSync.Connection;

/// <summary>
/// One performer the user monitors for new releases only. Whisparr has no field that tells this
/// apart from a performer monitored for all scenes.
/// </summary>
internal sealed class NewReleasesPerformerEntity
{
    /// <summary>In the source Whisparr reads, in lowercase. The primary key.</summary>
    public string ForeignId { get; set; } = "";

    /// <summary>As <see cref="WhisparrBinding.EntryName"/> spells it.</summary>
    public string Entry { get; set; } = "";
}

internal static class NewReleasesPerformerSchema
{
    public const string TableName = "whisparrsync_new_releases_performers";

    /// <summary>
    /// Cove records a migration by name and skips a name it has applied. A schema change is a new
    /// migration with a new name.
    /// </summary>
    public const string Migration004Name = "004_create_whisparrsync_new_releases_performers";

    /// <summary>The same string runs on Postgres and on the database the tests use.</summary>
    public const string Migration004UpSql =
        """
        CREATE TABLE IF NOT EXISTS whisparrsync_new_releases_performers (
            foreign_id TEXT NOT NULL,
            entry      TEXT NOT NULL,
            PRIMARY KEY (foreign_id)
        );
        """;
}

internal sealed class NewReleasesPerformerPort(DbContext db)
{
    public async Task<bool> HoldsAsync(
        WhisparrBinding binding, string foreignId, int entityId, CancellationToken ct)
    {
        var (key, entry) = (KeyOf(foreignId), binding.EntryName(entityId));
        return await db.Set<NewReleasesPerformerEntity>()
            .AnyAsync(row => row.ForeignId == key && row.Entry == entry, ct)
            .ConfigureAwait(false);
    }

    public async Task RecordAsync(
        WhisparrBinding binding, string foreignId, int entityId, CancellationToken ct)
    {
        var entry = binding.EntryName(entityId);
        if (await FindAsync(foreignId, ct).ConfigureAwait(false) is { } row)
        {
            row.Entry = entry;
        }
        else
        {
            db.Add(new NewReleasesPerformerEntity { ForeignId = KeyOf(foreignId), Entry = entry });
        }

        await db.SaveChangesAsync(ct).ConfigureAwait(false);
    }

    public async Task ForgetAsync(string foreignId, CancellationToken ct)
    {
        if (await FindAsync(foreignId, ct).ConfigureAwait(false) is { } row)
        {
            db.Remove(row);
            await db.SaveChangesAsync(ct).ConfigureAwait(false);
        }
    }

    private async Task<NewReleasesPerformerEntity?> FindAsync(string foreignId, CancellationToken ct)
    {
        var key = KeyOf(foreignId);
        return await db.Set<NewReleasesPerformerEntity>()
            .SingleOrDefaultAsync(row => row.ForeignId == key, ct)
            .ConfigureAwait(false);
    }

    private static string KeyOf(string foreignId) => foreignId.ToLowerInvariant();
}
