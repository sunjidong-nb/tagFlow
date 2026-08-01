using Microsoft.Data.Sqlite;
using TagFlow.Core.Data;

namespace TagFlow.Core.Services;

public class OperationLogService
{
    private readonly DatabaseService _db;

    public OperationLogService(DatabaseService db) => _db = db;

    public void Log(string category, string action, string? detail = null, bool success = true)
    {
        var conn = _db.GetConnection();
        using var cmd = conn.CreateCommand();
        cmd.CommandText = @"INSERT INTO OperationLogs (Category, Action, Detail, Success, CreatedAt)
                            VALUES (@Cat, @Action, @Detail, @Success, @Now)";
        cmd.Parameters.AddWithValue("@Cat", category);
        cmd.Parameters.AddWithValue("@Action", action);
        cmd.Parameters.AddWithValue("@Detail", detail ?? "");
        cmd.Parameters.AddWithValue("@Success", success ? 1 : 0);
        cmd.Parameters.AddWithValue("@Now", DateTime.Now.ToString("O"));
        cmd.ExecuteNonQuery();
    }

    public List<(string Category, string Action, string Detail, bool Success, string CreatedAt)> GetRecent(int limit = 100)
    {
        var logs = new List<(string, string, string, bool, string)>();
        var conn = _db.GetConnection();
        using var cmd = conn.CreateCommand();
        cmd.CommandText = @"SELECT Category, Action, Detail, Success, CreatedAt
                            FROM OperationLogs ORDER BY Id DESC LIMIT @Limit";
        cmd.Parameters.AddWithValue("@Limit", limit);
        using var reader = cmd.ExecuteReader();
        while (reader.Read())
            logs.Add((reader.GetString(0), reader.GetString(1),
                reader.IsDBNull(2) ? "" : reader.GetString(2),
                reader.GetInt32(3) == 1, reader.GetString(4)));
        return logs;
    }

    public void ClearOld(int keepDays = 30)
    {
        var conn = _db.GetConnection();
        using var cmd = conn.CreateCommand();
        cmd.CommandText = "DELETE FROM OperationLogs WHERE CreatedAt < @Cutoff";
        cmd.Parameters.AddWithValue("@Cutoff", DateTime.Now.AddDays(-keepDays).ToString("O"));
        cmd.ExecuteNonQuery();
    }
}
