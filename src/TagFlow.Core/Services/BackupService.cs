using Microsoft.Data.Sqlite;
using TagFlow.Core.Data;

namespace TagFlow.Core.Services;

public class BackupService
{
    private readonly DatabaseService _db;
    private readonly string _dbPath;

    public BackupService(DatabaseService db, string dbPath)
    {
        _db = db;
        _dbPath = dbPath;
    }

    /// <summary>Backup database to a file</summary>
    public string Backup(string? outputPath = null)
    {
        outputPath ??= Path.Combine(
            Environment.GetFolderPath(Environment.SpecialFolder.MyDocuments),
            "TagFlow",
            $"TagFlow_Backup_{DateTime.Now:yyyyMMdd_HHmmss}.db");

        var dir = Path.GetDirectoryName(outputPath);
        if (!string.IsNullOrEmpty(dir) && !Directory.Exists(dir))
            Directory.CreateDirectory(dir);

        // Use SQLite backup API
        var conn = _db.GetConnection();
        using var backupConn = new SqliteConnection($"Data Source={outputPath}");
        backupConn.Open();
        conn.BackupDatabase(backupConn);
        backupConn.Close();

        return outputPath;
    }

    /// <summary>Restore database from a backup file</summary>
    public bool Restore(string backupPath)
    {
        if (!File.Exists(backupPath)) return false;

        var conn = _db.GetConnection();
        using var backupConn = new SqliteConnection($"Data Source={backupPath}");
        backupConn.Open();

        // Clear all existing data and restore
        using var txn = conn.BeginTransaction();
        try
        {
            // Delete all data
            using var clearCmd = conn.CreateCommand();
            clearCmd.Transaction = txn;
            clearCmd.CommandText = @"
                DELETE FROM FileTags;
                DELETE FROM FileEntries;
                DELETE FROM Tags;
                DELETE FROM TagGroups;
                DELETE FROM SearchHistory;
                DELETE FROM OperationLogs;
                DELETE FROM AppSettings;";
            clearCmd.ExecuteNonQuery();

            // Backup from source to target
            backupConn.BackupDatabase(conn);
            txn.Commit();
            return true;
        }
        catch
        {
            txn.Rollback();
            return false;
        }
        finally
        {
            backupConn.Close();
        }
    }

    /// <summary>Export tags and bindings to TXT</summary>
    public string ExportToTxt(string? outputPath = null)
    {
        outputPath ??= Path.Combine(
            Environment.GetFolderPath(Environment.SpecialFolder.MyDocuments),
            "TagFlow",
            $"TagFlow_Export_{DateTime.Now:yyyyMMdd_HHmmss}.txt");

        var dir = Path.GetDirectoryName(outputPath);
        if (!string.IsNullOrEmpty(dir) && !Directory.Exists(dir))
            Directory.CreateDirectory(dir);

        var lines = new List<string>();
        lines.Add("=== TagFlow 标签数据导出 ===");
        lines.Add($"导出时间: {DateTime.Now:yyyy-MM-dd HH:mm:ss}");
        lines.Add("");

        // Tags
        var conn = _db.GetConnection();
        using var cmd = conn.CreateCommand();
        cmd.CommandText = @"SELECT t.Name, t.Color, COUNT(ft.TagId) as FileCount
                            FROM Tags t LEFT JOIN FileTags ft ON t.Id = ft.TagId
                            GROUP BY t.Id ORDER BY t.Name";
        using var reader = cmd.ExecuteReader();
        lines.Add("--- 标签列表 ---");
        while (reader.Read())
        {
            var name = reader.GetString(0);
            var color = reader.GetString(1);
            var count = reader.GetInt32(2);
            lines.Add($"  [{color}] {name} ({count} 个文件)");
        }
        lines.Add("");

        // File-Tag bindings
        using var cmd2 = conn.CreateCommand();
        cmd2.CommandText = @"SELECT fe.Path, GROUP_CONCAT(t.Name, ', ')
                             FROM FileEntries fe
                             INNER JOIN FileTags ft ON fe.Id = ft.FileEntryId
                             INNER JOIN Tags t ON ft.TagId = t.Id
                             WHERE fe.State = 0
                             GROUP BY fe.Id ORDER BY fe.Path";
        using var reader2 = cmd2.ExecuteReader();
        lines.Add("--- 文件标签绑定 ---");
        while (reader2.Read())
        {
            lines.Add($"  {reader2.GetString(0)}");
            lines.Add($"    -> {reader2.GetString(1)}");
        }

        File.WriteAllLines(outputPath, lines, System.Text.Encoding.UTF8);
        return outputPath;
    }

    /// <summary>Auto backup (called by scheduler)</summary>
    public void AutoBackup()
    {
        var autoDir = Path.Combine(
            Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),
            "TagFlow", "AutoBackups");

        if (!Directory.Exists(autoDir))
            Directory.CreateDirectory(autoDir);

        var path = Path.Combine(autoDir, $"AutoBackup_{DateTime.Now:yyyyMMdd}.db");
        Backup(path);

        // Keep only last 7 auto backups
        var files = Directory.GetFiles(autoDir, "AutoBackup_*.db")
            .OrderByDescending(f => f)
            .ToList();
        foreach (var old in files.Skip(7))
        {
            try { File.Delete(old); } catch { }
        }
    }
}
