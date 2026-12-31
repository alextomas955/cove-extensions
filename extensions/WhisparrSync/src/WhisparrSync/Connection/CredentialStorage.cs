namespace WhisparrSync.Connection;

internal sealed class WhisparrCredentialEntity
{
    /// <summary>
    /// One of the two names of <see cref="WhisparrCredentialSchema"/>. The primary key, so there is at
    /// most one row of each.
    /// </summary>
    public string Name { get; set; } = "";

    /// <summary>The key of Whisparr's API, or the callback secret in the row of that name.</summary>
    public string ApiKey { get; set; } = "";

    /// <summary>Empty where none is stored.</summary>
    public string Address { get; set; } = "";

    /// <summary>
    /// UTC ticks, because the same statements run on Postgres and on the database the tests use.
    /// </summary>
    public long UpdatedAtUtcTicks { get; set; }
}

/// <summary>
/// Cove runs this SQL, not this extension. A failure is one line in Cove's log and the load
/// continues, so the extension can be enabled with no table behind it.
/// </summary>
internal static class WhisparrCredentialSchema
{
    /// <summary>
    /// All extensions share one database schema, so the name carries this extension's.
    /// </summary>
    public const string TableName = "whisparrsync_connection";

    /// <summary>Stored in the row, so it must not change.</summary>
    public const string ConnectionName = "connection";

    /// <summary>Stored in the row, so it must not change.</summary>
    public const string CallbackSecretName = "callback";

    /// <summary>
    /// Cove records a migration by name and skips a name it has applied, whatever the content now
    /// says. A schema change is a new migration with a new name.
    /// </summary>
    public const string Migration001Name = "001_create_whisparrsync_connection";

    /// <summary>
    /// Create-if-absent, because an uninstall leaves the record of the migration, and a restored
    /// database can have the table without it. The same string runs on Postgres and on the database
    /// the tests use.
    /// </summary>
    public const string Migration001UpSql =
        """
        CREATE TABLE IF NOT EXISTS whisparrsync_connection (
            name                 TEXT   NOT NULL,
            api_key              TEXT   NOT NULL,
            address              TEXT   NOT NULL DEFAULT '',
            updated_at_utc_ticks BIGINT NOT NULL,
            PRIMARY KEY (name)
        );
        """;
}
