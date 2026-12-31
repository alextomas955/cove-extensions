namespace Renamer.Execution;

public sealed class RevertBatchEntity
{
    public string RunId { get; set; } = "";

    // A number, because the shipped SQL and the tests run on different databases.
    public long OpenedAtUtcTicks { get; set; }

    // A RenamerFileKind by name.
    public string Kind { get; set; } = "";

    // Shared by the batches of one user action. Empty on a batch written before this column existed, where
    // RunId stands in for it.
    public string OperationId { get; set; } = "";

    public int OriginalCount { get; set; }

    public int RestoredCount { get; set; }

    public int UnrestorableCount { get; set; }
}

public sealed class RevertRowEntity
{
    public string RunId { get; set; } = "";

    public long Seq { get; set; }

    public int EntityId { get; set; }

    public int FileId { get; set; }

    public string OldPath { get; set; } = "";

    public string SidecarsJson { get; set; } = "";
}

public static class RevertJournalSchema
{
    public const string BatchTable = "renamer_revert_batches";

    public const string RowTable = "renamer_revert_rows";

    // Never change a name or its SQL. Cove applies each name once, so an edit reaches new installs only. Add
    // a new migration instead.
    public const string Migration001Name = "001_create_revert_journal";

    // Every statement tolerates a table that is already there. An uninstall and a restored database can both
    // leave tables without the record that this migration ran.
    public const string Migration001UpSql =
        """
        CREATE TABLE IF NOT EXISTS renamer_revert_batches (
            run_id              TEXT    NOT NULL,
            opened_at_utc_ticks BIGINT  NOT NULL,
            kind                TEXT    NOT NULL,
            original_count      INTEGER NOT NULL DEFAULT 0,
            restored_count      INTEGER NOT NULL DEFAULT 0,
            unrestorable_count  INTEGER NOT NULL DEFAULT 0,
            PRIMARY KEY (run_id)
        );
        CREATE TABLE IF NOT EXISTS renamer_revert_rows (
            run_id        TEXT    NOT NULL,
            seq           BIGINT  NOT NULL,
            entity_id     INTEGER NOT NULL,
            file_id       INTEGER NOT NULL,
            old_path      TEXT    NOT NULL,
            sidecars_json TEXT    NOT NULL DEFAULT '',
            PRIMARY KEY (run_id, seq)
        );
        CREATE INDEX IF NOT EXISTS ix_renamer_revert_rows_run ON renamer_revert_rows (run_id);
        """;

    public const string Migration002Name = "002_add_operation_id";

    // Groups the batches of one user action. After one failed migration Cove stops applying the rest, so this too
    // must run on a table that already has the column. PostgreSQL only: SQLite has no ADD COLUMN IF NOT EXISTS,
    // so the tests build their tables another way.
    public const string Migration002UpSql =
        """
        ALTER TABLE renamer_revert_batches ADD COLUMN IF NOT EXISTS operation_id TEXT NOT NULL DEFAULT '';
        CREATE INDEX IF NOT EXISTS ix_renamer_revert_batches_operation
            ON renamer_revert_batches (operation_id);
        """;

    public const string Migration003Name = "003_index_rows_by_file";

    // An undo looks for the other rows of each file it restores.
    public const string Migration003UpSql =
        "CREATE INDEX IF NOT EXISTS ix_renamer_revert_rows_file ON renamer_revert_rows (file_id);";
}
