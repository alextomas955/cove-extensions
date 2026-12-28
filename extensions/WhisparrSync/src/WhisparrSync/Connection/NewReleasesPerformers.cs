using Microsoft.EntityFrameworkCore;

namespace WhisparrSync.Connection;

/// <summary>
/// One performer the user monitors for new releases only. Whisparr has no field that tells this
/// apart from a performer monitored for all scenes.
/// </summary>
internal sealed class NewReleasesPerformerEntity
{
    /// <summary>In the source Whisparr reads, in lowercase. The primary key.</summary>
    public string ForeignId { get; set; } = "";

    /// <summary>
    /// Whisparr's own id of the performer. One that was deleted there and added again has another
    /// id, so it does not match this row.
    /// </summary>
    public int EntityId { get; set; }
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
            entity_id  INTEGER NOT NULL,
            PRIMARY KEY (foreign_id)
        );
        """;
}

internal sealed class NewReleasesPerformerPort(DbContext db)
{
    public async Task<bool> HoldsAsync(string foreignId, int entityId, CancellationToken ct)
    {
        var key = KeyOf(foreignId);
        return await db.Set<NewReleasesPerformerEntity>()
            .AnyAsync(row => row.ForeignId == key && row.EntityId == entityId, ct)
            .ConfigureAwait(false);
    }

    public async Task RecordAsync(string foreignId, int entityId, CancellationToken ct)
    {
        if (await FindAsync(foreignId, ct).ConfigureAwait(false) is { } row)
        {
            row.EntityId = entityId;
        }
        else
        {
            db.Add(new NewReleasesPerformerEntity { ForeignId = KeyOf(foreignId), EntityId = entityId });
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
