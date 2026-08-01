using TagFlow.Core.Data;

namespace TagFlow.Core.Services;

public class AppSettingService
{
    private readonly DatabaseService _db;

    public AppSettingService(DatabaseService db) => _db = db;

    public string? Get(string key)
    {
        var conn = _db.GetConnection();
        using var cmd = conn.CreateCommand();
        cmd.CommandText = "SELECT Value FROM AppSettings WHERE Key=@Key";
        cmd.Parameters.AddWithValue("@Key", key);
        var result = cmd.ExecuteScalar();
        return result?.ToString();
    }

    public void Set(string key, string value)
    {
        var conn = _db.GetConnection();
        using var cmd = conn.CreateCommand();
        cmd.CommandText = "INSERT OR REPLACE INTO AppSettings (Key, Value) VALUES (@Key, @Value)";
        cmd.Parameters.AddWithValue("@Key", key);
        cmd.Parameters.AddWithValue("@Value", value);
        cmd.ExecuteNonQuery();
    }

    public bool GetBool(string key, bool defaultValue = false)
    {
        var val = Get(key);
        return val != null ? bool.TryParse(val, out var b) && b : defaultValue;
    }

    public void SetBool(string key, bool value) => Set(key, value.ToString());

    public int GetInt(string key, int defaultValue = 0)
    {
        var val = Get(key);
        return val != null && int.TryParse(val, out var i) ? i : defaultValue;
    }

    public void SetInt(string key, int value) => Set(key, value.ToString());
}
