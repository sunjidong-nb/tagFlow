using Microsoft.Data.Sqlite;
using TagFlow.Core.Models;

namespace TagFlow.Core.Data;

public class TagRepository
{
    private readonly DatabaseService _db;

    public TagRepository(DatabaseService db) => _db = db;

    public List<Tag> GetAll()
    {
        var tags = new List<Tag>();
        var conn = _db.GetConnection();
        using var cmd = conn.CreateCommand();
        cmd.CommandText = @"
            SELECT t.Id, t.Name, t.Color, t.Remark, t.GroupId, t.ParentId, 
                   t.IsFavorite, t.UseCount, t.LastUsedAt, t.SortOrder, t.CreatedAt,
                   (SELECT COUNT(*) FROM FileTags ft WHERE ft.TagId = t.Id) as BindingCount
            FROM Tags t ORDER BY t.SortOrder, t.Name";
        using var reader = cmd.ExecuteReader();
        while (reader.Read())
            tags.Add(ReadTag(reader));
        return tags;
    }

    public List<Tag> GetByGroup(long? groupId)
    {
        var tags = new List<Tag>();
        var conn = _db.GetConnection();
        using var cmd = conn.CreateCommand();
        cmd.CommandText = @"
            SELECT t.Id, t.Name, t.Color, t.Remark, t.GroupId, t.ParentId,
                   t.IsFavorite, t.UseCount, t.LastUsedAt, t.SortOrder, t.CreatedAt,
                   (SELECT COUNT(*) FROM FileTags ft WHERE ft.TagId = t.Id) as BindingCount
            FROM Tags t WHERE t.GroupId = @GroupId OR (@GroupId IS NULL AND t.GroupId IS NULL)
            ORDER BY t.SortOrder, t.Name";
        cmd.Parameters.AddWithValue("@GroupId", groupId ?? (object)DBNull.Value);
        using var reader = cmd.ExecuteReader();
        while (reader.Read())
            tags.Add(ReadTag(reader));
        return tags;
    }

    public Tag? GetById(long id)
    {
        var conn = _db.GetConnection();
        using var cmd = conn.CreateCommand();
        cmd.CommandText = @"
            SELECT t.Id, t.Name, t.Color, t.Remark, t.GroupId, t.ParentId,
                   t.IsFavorite, t.UseCount, t.LastUsedAt, t.SortOrder, t.CreatedAt,
                   (SELECT COUNT(*) FROM FileTags ft WHERE ft.TagId = t.Id) as BindingCount
            FROM Tags t WHERE t.Id = @Id";
        cmd.Parameters.AddWithValue("@Id", id);
        using var reader = cmd.ExecuteReader();
        return reader.Read() ? ReadTag(reader) : null;
    }

    public Tag? GetByName(string name)
    {
        var conn = _db.GetConnection();
        using var cmd = conn.CreateCommand();
        cmd.CommandText = @"
            SELECT t.Id, t.Name, t.Color, t.Remark, t.GroupId, t.ParentId,
                   t.IsFavorite, t.UseCount, t.LastUsedAt, t.SortOrder, t.CreatedAt,
                   (SELECT COUNT(*) FROM FileTags ft WHERE ft.TagId = t.Id) as BindingCount
            FROM Tags t WHERE t.Name = @Name";
        cmd.Parameters.AddWithValue("@Name", name);
        using var reader = cmd.ExecuteReader();
        return reader.Read() ? ReadTag(reader) : null;
    }

    public List<Tag> Search(string keyword)
    {
        var tags = new List<Tag>();
        var conn = _db.GetConnection();
        using var cmd = conn.CreateCommand();
        cmd.CommandText = @"
            SELECT t.Id, t.Name, t.Color, t.Remark, t.GroupId, t.ParentId,
                   t.IsFavorite, t.UseCount, t.LastUsedAt, t.SortOrder, t.CreatedAt,
                   (SELECT COUNT(*) FROM FileTags ft WHERE ft.TagId = t.Id) as BindingCount
            FROM Tags t WHERE t.Name LIKE @Keyword ORDER BY t.UseCount DESC, t.Name";
        cmd.Parameters.AddWithValue("@Keyword", $"%{keyword}%");
        using var reader = cmd.ExecuteReader();
        while (reader.Read())
            tags.Add(ReadTag(reader));
        return tags;
    }

    public List<Tag> GetEmptyTags()
    {
        var tags = new List<Tag>();
        var conn = _db.GetConnection();
        using var cmd = conn.CreateCommand();
        cmd.CommandText = @"
            SELECT t.Id, t.Name, t.Color, t.Remark, t.GroupId, t.ParentId,
                   t.IsFavorite, t.UseCount, t.LastUsedAt, t.SortOrder, t.CreatedAt, 0
            FROM Tags t WHERE (SELECT COUNT(*) FROM FileTags ft WHERE ft.TagId = t.Id) = 0
            ORDER BY t.Name";
        using var reader = cmd.ExecuteReader();
        while (reader.Read())
            tags.Add(ReadTag(reader));
        return tags;
    }

    public List<Tag> GetFavorites()
    {
        var tags = new List<Tag>();
        var conn = _db.GetConnection();
        using var cmd = conn.CreateCommand();
        cmd.CommandText = @"
            SELECT t.Id, t.Name, t.Color, t.Remark, t.GroupId, t.ParentId,
                   t.IsFavorite, t.UseCount, t.LastUsedAt, t.SortOrder, t.CreatedAt,
                   (SELECT COUNT(*) FROM FileTags ft WHERE ft.TagId = t.Id) as BindingCount
            FROM Tags t WHERE t.IsFavorite = 1 ORDER BY t.SortOrder, t.Name";
        using var reader = cmd.ExecuteReader();
        while (reader.Read())
            tags.Add(ReadTag(reader));
        return tags;
    }

    public List<Tag> GetFrequentlyUsed(int limit = 10)
    {
        var tags = new List<Tag>();
        var conn = _db.GetConnection();
        using var cmd = conn.CreateCommand();
        cmd.CommandText = @"
            SELECT t.Id, t.Name, t.Color, t.Remark, t.GroupId, t.ParentId,
                   t.IsFavorite, t.UseCount, t.LastUsedAt, t.SortOrder, t.CreatedAt,
                   (SELECT COUNT(*) FROM FileTags ft WHERE ft.TagId = t.Id) as BindingCount
            FROM Tags t ORDER BY t.UseCount DESC LIMIT @Limit";
        cmd.Parameters.AddWithValue("@Limit", limit);
        using var reader = cmd.ExecuteReader();
        while (reader.Read())
            tags.Add(ReadTag(reader));
        return tags;
    }

    public Tag Create(string name, string color, string remark = "", long? groupId = null, long? parentId = null)
    {
        var conn = _db.GetConnection();
        using var cmd = conn.CreateCommand();
        cmd.CommandText = @"
            INSERT INTO Tags (Name, Color, Remark, GroupId, ParentId, IsFavorite, UseCount, SortOrder, CreatedAt)
            VALUES (@Name, @Color, @Remark, @GroupId, @ParentId, 0, 0, 0, @CreatedAt);
            SELECT last_insert_rowid();";
        cmd.Parameters.AddWithValue("@Name", name);
        cmd.Parameters.AddWithValue("@Color", color);
        cmd.Parameters.AddWithValue("@Remark", remark);
        cmd.Parameters.AddWithValue("@GroupId", groupId ?? (object)DBNull.Value);
        cmd.Parameters.AddWithValue("@ParentId", parentId ?? (object)DBNull.Value);
        cmd.Parameters.AddWithValue("@CreatedAt", DateTime.Now.ToString("O"));
        var id = (long)cmd.ExecuteScalar()!;
        return GetById(id)!;
    }

    public void Update(Tag tag)
    {
        var conn = _db.GetConnection();
        using var cmd = conn.CreateCommand();
        cmd.CommandText = @"
            UPDATE Tags SET Name=@Name, Color=@Color, Remark=@Remark, GroupId=@GroupId,
                ParentId=@ParentId, IsFavorite=@IsFavorite, UseCount=@UseCount,
                LastUsedAt=@LastUsedAt, SortOrder=@SortOrder
            WHERE Id=@Id";
        cmd.Parameters.AddWithValue("@Id", tag.Id);
        cmd.Parameters.AddWithValue("@Name", tag.Name);
        cmd.Parameters.AddWithValue("@Color", tag.Color);
        cmd.Parameters.AddWithValue("@Remark", tag.Remark ?? "");
        cmd.Parameters.AddWithValue("@GroupId", tag.GroupId ?? (object)DBNull.Value);
        cmd.Parameters.AddWithValue("@ParentId", tag.ParentId ?? (object)DBNull.Value);
        cmd.Parameters.AddWithValue("@IsFavorite", tag.IsFavorite ? 1 : 0);
        cmd.Parameters.AddWithValue("@UseCount", tag.UseCount);
        cmd.Parameters.AddWithValue("@LastUsedAt", tag.LastUsedAt ?? (object)DBNull.Value);
        cmd.Parameters.AddWithValue("@SortOrder", tag.SortOrder);
        cmd.ExecuteNonQuery();
    }

    public void Delete(long id)
    {
        var conn = _db.GetConnection();
        using var cmd = conn.CreateCommand();
        cmd.CommandText = "DELETE FROM Tags WHERE Id=@Id";
        cmd.Parameters.AddWithValue("@Id", id);
        cmd.ExecuteNonQuery();
    }

    public void IncrementUseCount(long id)
    {
        var conn = _db.GetConnection();
        using var cmd = conn.CreateCommand();
        cmd.CommandText = "UPDATE Tags SET UseCount=UseCount+1, LastUsedAt=@Now WHERE Id=@Id";
        cmd.Parameters.AddWithValue("@Id", id);
        cmd.Parameters.AddWithValue("@Now", DateTime.Now.ToString("O"));
        cmd.ExecuteNonQuery();
    }

    private static Tag ReadTag(SqliteDataReader reader)
    {
        return new Tag
        {
            Id = reader.GetInt64(0),
            Name = reader.GetString(1),
            Color = reader.GetString(2),
            Remark = reader.IsDBNull(3) ? "" : reader.GetString(3),
            GroupId = reader.IsDBNull(4) ? null : reader.GetInt64(4),
            ParentId = reader.IsDBNull(5) ? null : reader.GetInt64(5),
            IsFavorite = reader.GetInt32(6) == 1,
            UseCount = reader.GetInt32(7),
            LastUsedAt = reader.IsDBNull(8) ? null : reader.GetString(8),
            SortOrder = reader.GetInt32(9),
            CreatedAt = reader.GetString(10),
            BindingCount = reader.GetInt32(11)
        };
    }
}
