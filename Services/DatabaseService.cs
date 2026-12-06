using Microsoft.Data.Sqlite;

namespace WowSticky.Services;

/// <summary>
/// Owns the SQLite file and schema. Connections are short-lived and pooled;
/// WAL keeps the background autosave from ever blocking the UI thread.
/// </summary>
public class DatabaseService
{
    private readonly string _connectionString;

    public DatabaseService(string dbPath)
    {
        _connectionString = new SqliteConnectionStringBuilder
        {
            DataSource = dbPath,
            Mode = SqliteOpenMode.ReadWriteCreate,
            Cache = SqliteCacheMode.Default,
            Pooling = true
        }.ToString();

        Initialize();
    }

    public SqliteConnection CreateConnection()
    {
        var conn = new SqliteConnection(_connectionString);
        conn.Open();

        // Per-connection settings. These are cheap and make concurrent writers
        // (autosave, reminders, explorer switching) play together.
        using var cmd = conn.CreateCommand();
        cmd.CommandText = """
            PRAGMA busy_timeout = 5000;
            PRAGMA foreign_keys = ON;
            PRAGMA synchronous = NORMAL;
            """;
        cmd.ExecuteNonQuery();
        return conn;
    }

    private void Initialize()
    {
        using var conn = CreateConnection();
        using var cmd = conn.CreateCommand();

        // WAL is persistent on the database file: readers never block the writer
        // and writes are fast enough to stay off the UI's critical path.
        cmd.CommandText = """
            PRAGMA journal_mode = WAL;
            PRAGMA synchronous = NORMAL;
            PRAGMA temp_store = MEMORY;
            PRAGMA wal_autocheckpoint = 1000;

            CREATE TABLE IF NOT EXISTS folders (
                id TEXT PRIMARY KEY,
                name TEXT NOT NULL,
                color TEXT NOT NULL DEFAULT '#6366f1',
                icon TEXT NOT NULL DEFAULT 'folder',
                archived INTEGER NOT NULL DEFAULT 0,
                createdAt TEXT NOT NULL,
                updatedAt TEXT NOT NULL
            );

            CREATE TABLE IF NOT EXISTS notes (
                id TEXT PRIMARY KEY,
                folderId TEXT NOT NULL,
                title TEXT NOT NULL DEFAULT '',
                content TEXT NOT NULL DEFAULT '',
                color TEXT NOT NULL DEFAULT '#F5F0E8',
                textColor TEXT NOT NULL DEFAULT '#000000',
                opacity REAL NOT NULL DEFAULT 1.0,
                width REAL NOT NULL DEFAULT 280,
                height REAL NOT NULL DEFAULT 320,
                xPosition REAL NOT NULL DEFAULT 0,
                yPosition REAL NOT NULL DEFAULT 0,
                pinned INTEGER NOT NULL DEFAULT 0,
                locked INTEGER NOT NULL DEFAULT 0,
                archived INTEGER NOT NULL DEFAULT 0,
                trashed INTEGER NOT NULL DEFAULT 0,
                fontSize INTEGER NOT NULL DEFAULT 14,
                zIndex INTEGER NOT NULL DEFAULT 0,
                createdAt TEXT NOT NULL,
                updatedAt TEXT NOT NULL,
                FOREIGN KEY (folderId) REFERENCES folders(id)
            );
            """;
        cmd.ExecuteNonQuery();

        // Migrations: additive only, so upgrading from 1.x keeps every note.
        AddColumnIfMissing(conn, "notes", "reminderEnabled", "INTEGER NOT NULL DEFAULT 0");
        AddColumnIfMissing(conn, "notes", "reminderNextAt", "TEXT");
        AddColumnIfMissing(conn, "notes", "reminderInterval", "TEXT NOT NULL DEFAULT 'once'");
        AddColumnIfMissing(conn, "notes", "alwaysOnTop", "INTEGER NOT NULL DEFAULT 1");
        AddColumnIfMissing(conn, "notes", "textColor", "TEXT NOT NULL DEFAULT '#000000'");

        // Indexes: folder switching, reminder sweeps, trash counts and search all
        // hit these instead of scanning the whole table.
        cmd.CommandText = """
            CREATE INDEX IF NOT EXISTS idx_notes_folder ON notes(folderId, trashed, archived);
            CREATE INDEX IF NOT EXISTS idx_notes_reminder ON notes(reminderEnabled, reminderNextAt);
            CREATE INDEX IF NOT EXISTS idx_notes_trashed ON notes(trashed, updatedAt);
            CREATE INDEX IF NOT EXISTS idx_notes_updated ON notes(updatedAt);
            CREATE INDEX IF NOT EXISTS idx_folders_name ON folders(name COLLATE NOCASE);
            PRAGMA user_version = 3;
            """;
        cmd.ExecuteNonQuery();
    }

    private static void AddColumnIfMissing(SqliteConnection conn, string table, string column, string definition)
    {
        if (ColumnExists(conn, table, column)) return;

        using var cmd = conn.CreateCommand();
        cmd.CommandText = $"ALTER TABLE {table} ADD COLUMN {column} {definition}";
        try { cmd.ExecuteNonQuery(); }
        catch (SqliteException) { /* another instance added it first */ }
    }

    private static bool ColumnExists(SqliteConnection conn, string table, string column)
    {
        using var cmd = conn.CreateCommand();
        cmd.CommandText = $"PRAGMA table_info({table})";
        using var reader = cmd.ExecuteReader();
        while (reader.Read())
        {
            if (string.Equals(reader.GetString(1), column, StringComparison.OrdinalIgnoreCase))
                return true;
        }
        return false;
    }
}
