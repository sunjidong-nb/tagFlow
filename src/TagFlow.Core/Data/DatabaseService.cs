using Microsoft.Data.Sqlite;

namespace TagFlow.Core.Data;

public class DatabaseService : IDisposable
{
    private readonly string _connectionString;
    private SqliteConnection? _connection;

    // Application-level encryption key (derived in production from machine-specific data)
    private const string CipherKey = "x'2D5A3F7B9C1E8D4A6F0B2C5E7A9D1F3B5C8E0A2D4F6B8C1E3A5D7F9B0C2E4'";

    public DatabaseService(string dbPath)
    {
        var dir = Path.GetDirectoryName(dbPath);
        if (!string.IsNullOrEmpty(dir) && !Directory.Exists(dir))
            Directory.CreateDirectory(dir);

        var csb = new SqliteConnectionStringBuilder
        {
            DataSource = dbPath,
            Mode = SqliteOpenMode.ReadWriteCreate,
            Password = CipherKey
        };
        _connectionString = csb.ToString();
    }

    public SqliteConnection GetConnection()
    {
        if (_connection is null)
        {
            _connection = new SqliteConnection(_connectionString);
            _connection.Open();
            ConfigureDatabase();
        }
        else if (_connection.State != System.Data.ConnectionState.Open)
        {
            _connection.Open();
        }
        return _connection;
    }

    private void ConfigureDatabase()
    {
        using var cmd = _connection!.CreateCommand();
        cmd.CommandText = "PRAGMA journal_mode=WAL; PRAGMA foreign_keys=ON;";
        cmd.ExecuteNonQuery();
    }

    public void Initialize()
    {
        var conn = GetConnection();
        using var cmd = conn.CreateCommand();
        cmd.CommandText = @"
            CREATE TABLE IF NOT EXISTS TagGroups (
                Id INTEGER PRIMARY KEY AUTOINCREMENT,
                Name TEXT NOT NULL,
                SortOrder INTEGER NOT NULL DEFAULT 0,
                CreatedAt TEXT NOT NULL
            );

            CREATE TABLE IF NOT EXISTS Tags (
                Id INTEGER PRIMARY KEY AUTOINCREMENT,
                Name TEXT NOT NULL UNIQUE,
                Color TEXT NOT NULL DEFAULT '#4A90D9',
                Remark TEXT DEFAULT '',
                GroupId INTEGER,
                ParentId INTEGER,
                IsFavorite INTEGER NOT NULL DEFAULT 0,
                UseCount INTEGER NOT NULL DEFAULT 0,
                LastUsedAt TEXT,
                SortOrder INTEGER NOT NULL DEFAULT 0,
                CreatedAt TEXT NOT NULL,
                FOREIGN KEY (GroupId) REFERENCES TagGroups(Id) ON DELETE SET NULL,
                FOREIGN KEY (ParentId) REFERENCES Tags(Id) ON DELETE SET NULL
            );

            CREATE TABLE IF NOT EXISTS FileEntries (
                Id INTEGER PRIMARY KEY AUTOINCREMENT,
                VolumeSerial INTEGER NOT NULL,
                FileIdHigh INTEGER NOT NULL DEFAULT 0,
                FileIdLow INTEGER NOT NULL DEFAULT 0,
                Path TEXT NOT NULL,
                Name TEXT NOT NULL,
                Extension TEXT DEFAULT '',
                IsDirectory INTEGER NOT NULL DEFAULT 0,
                Size INTEGER NOT NULL DEFAULT 0,
                ModifiedAt TEXT,
                CreatedAt TEXT NOT NULL,
                UpdatedAt TEXT NOT NULL,
                State INTEGER NOT NULL DEFAULT 0
            );

            CREATE TABLE IF NOT EXISTS FileTags (
                FileEntryId INTEGER NOT NULL,
                TagId INTEGER NOT NULL,
                PRIMARY KEY (FileEntryId, TagId),
                FOREIGN KEY (FileEntryId) REFERENCES FileEntries(Id) ON DELETE CASCADE,
                FOREIGN KEY (TagId) REFERENCES Tags(Id) ON DELETE CASCADE
            );

            CREATE TABLE IF NOT EXISTS SearchHistory (
                Id INTEGER PRIMARY KEY AUTOINCREMENT,
                Payload TEXT NOT NULL,
                Display TEXT NOT NULL,
                CreatedAt TEXT NOT NULL
            );

            CREATE TABLE IF NOT EXISTS OperationLogs (
                Id INTEGER PRIMARY KEY AUTOINCREMENT,
                Category TEXT NOT NULL,
                Action TEXT NOT NULL,
                Detail TEXT DEFAULT '',
                Success INTEGER NOT NULL DEFAULT 1,
                CreatedAt TEXT NOT NULL
            );

            CREATE TABLE IF NOT EXISTS AppSettings (
                Key TEXT PRIMARY KEY,
                Value TEXT NOT NULL
            );

            CREATE INDEX IF NOT EXISTS IX_FileEntries_Path ON FileEntries(Path);
            CREATE INDEX IF NOT EXISTS IX_FileEntries_VolumeFileId ON FileEntries(VolumeSerial, FileIdHigh, FileIdLow);
            CREATE INDEX IF NOT EXISTS IX_FileTags_TagId ON FileTags(TagId);
            CREATE INDEX IF NOT EXISTS IX_Tags_Name ON Tags(Name);
            CREATE INDEX IF NOT EXISTS IX_Tags_GroupId ON Tags(GroupId);
        ";
        cmd.ExecuteNonQuery();
    }

    public void Dispose()
    {
        _connection?.Dispose();
        _connection = null;
    }
}
