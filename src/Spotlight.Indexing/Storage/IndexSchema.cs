namespace Spotlight.Indexing.Storage;

/// <summary>
/// SQLite schema. The index is derived data: when <see cref="Version"/> changes the tables are dropped
/// and rebuilt by the crawler instead of migrated. <c>usage</c> is user data and is kept across versions.
/// </summary>
internal static class IndexSchema
{
    public const int Version = 1;

    public const string DropDerived = """
        DROP TRIGGER IF EXISTS entries_ai;
        DROP TRIGGER IF EXISTS entries_ad;
        DROP TRIGGER IF EXISTS entries_au;
        DROP TABLE IF EXISTS entries_fts;
        DROP TABLE IF EXISTS entries;
        """;

    public const string Create = """
        CREATE TABLE IF NOT EXISTS entries (
            id       INTEGER PRIMARY KEY,
            path     TEXT    NOT NULL UNIQUE COLLATE NOCASE,
            name     TEXT    NOT NULL,
            ext      TEXT    NOT NULL,
            is_dir   INTEGER NOT NULL,
            size     INTEGER NOT NULL,
            modified INTEGER NOT NULL
        );

        CREATE INDEX IF NOT EXISTS ix_entries_ext ON entries(ext);

        -- Trigram tokenizer gives fast, case-insensitive substring search over names (queries of 3+ characters).
        CREATE VIRTUAL TABLE IF NOT EXISTS entries_fts USING fts5(
            name, content = 'entries', content_rowid = 'id', tokenize = 'trigram');

        CREATE TRIGGER IF NOT EXISTS entries_ai AFTER INSERT ON entries BEGIN
            INSERT INTO entries_fts(rowid, name) VALUES (new.id, new.name);
        END;

        CREATE TRIGGER IF NOT EXISTS entries_ad AFTER DELETE ON entries BEGIN
            INSERT INTO entries_fts(entries_fts, rowid, name) VALUES ('delete', old.id, old.name);
        END;

        CREATE TRIGGER IF NOT EXISTS entries_au AFTER UPDATE ON entries BEGIN
            INSERT INTO entries_fts(entries_fts, rowid, name) VALUES ('delete', old.id, old.name);
            INSERT INTO entries_fts(rowid, name) VALUES (new.id, new.name);
        END;

        CREATE TABLE IF NOT EXISTS usage (
            result_id TEXT    PRIMARY KEY,
            use_count INTEGER NOT NULL,
            last_used INTEGER NOT NULL
        );
        """;
}
