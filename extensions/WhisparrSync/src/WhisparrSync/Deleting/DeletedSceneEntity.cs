namespace WhisparrSync.Deleting;

/// <summary>
/// When the video of a scene that Whisparr downloaded was deleted, or got another ID. The backstop reads an
/// import of Whisparr again after Cove has taken it, and a file of the scene can still be on disk then.
/// </summary>
internal sealed class DeletedSceneEntity
{
    /// <summary>In the source Whisparr reads, or a <see cref="MovieKey"/>. The primary key.</summary>
    public string RemoteId { get; set; } = "";

    public long DeletedAtUtcTicks { get; set; }
}

internal static class DeletedSceneSchema
{
    public const string TableName = "whisparrsync_deleted_scenes";

    /// <summary>
    /// Cove records a migration by name and skips a name it has applied. A schema change is a new
    /// migration with a new name.
    /// </summary>
    public const string Migration006Name = "006_create_whisparrsync_deleted_scenes";

    /// <summary>The same string runs on Postgres and on the database the tests use.</summary>
    public const string Migration006UpSql =
        """
        CREATE TABLE IF NOT EXISTS whisparrsync_deleted_scenes (
            remote_id            TEXT NOT NULL,
            deleted_at_utc_ticks BIGINT NOT NULL,
            PRIMARY KEY (remote_id)
        );
        """;
}
