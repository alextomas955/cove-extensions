namespace WhisparrSync.Callback;

/// <summary>
/// The secret this extension minted for itself. The credential table holds the key the user
/// supplied.
/// </summary>
internal sealed class WhisparrSecretEntity
{
    /// <summary>The primary key, so the database refuses a second secret under one name.</summary>
    public string Name { get; set; } = "";

    public string Secret { get; set; } = "";

    public long UpdatedAtUtcTicks { get; set; }
}

internal static class WhisparrSecretSchema
{
    /// <summary>
    /// All extensions share one database schema, so the name carries this extension's.
    /// </summary>
    public const string TableName = "whisparrsync_secrets";

    /// <summary>Stored in the row, so it must not change.</summary>
    public const string CallbackSecretName = "callback";

    /// <summary>
    /// Cove records a migration by name and skips a name it has applied, whatever the content now
    /// says. A schema change is a new migration with a new name.
    /// </summary>
    public const string Migration002Name = "002_create_whisparrsync_secrets";

    /// <summary>
    /// Create-if-absent, because the table can exist with no record of the migration, and the other
    /// way round. The same string runs on Postgres and on the database the tests use.
    /// </summary>
    public const string Migration002UpSql =
        """
        CREATE TABLE IF NOT EXISTS whisparrsync_secrets (
            name                 TEXT   NOT NULL,
            secret               TEXT   NOT NULL,
            updated_at_utc_ticks BIGINT NOT NULL,
            PRIMARY KEY (name)
        );
        """;
}
