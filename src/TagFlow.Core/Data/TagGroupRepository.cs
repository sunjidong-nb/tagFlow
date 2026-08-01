using TagFlow.Core.Models;

namespace TagFlow.Core.Data;

public class TagGroupRepository
{
    private readonly DatabaseService _db;

    public TagGroupRepository(DatabaseService db) => _db = db;

    public List<TagGroup> GetAll()
    {
        var groups = new List<TagGroup>();
        var conn = _db.GetConnection();
        using var cmd = conn.CreateCommand();
        cmd.CommandText = "SELECT Id, Name, SortOrder, CreatedAt FROM TagGroups ORDER BY SortOrder, Name";
        using var reader = cmd.ExecuteReader();
        while (reader.Read())
            groups.Add(new TagGroup
            {
                Id = reader.GetInt64(0),
                Name = reader.GetString(1),
                SortOrder = reader.GetInt32(2),
                CreatedAt = reader.GetString(3)
            });
        return groups;
    }

    public TagGroup? GetById(long id)
    {
        var conn = _db.GetConnection();
        using var cmd = conn.CreateCommand();
        cmd.CommandText = "SELECT Id, Name, SortOrder, CreatedAt FROM TagGroups WHERE Id=@Id";
        cmd.Parameters.AddWithValue("@Id", id);
        using var reader = cmd.ExecuteReader();
        return reader.Read() ? new TagGroup
        {
            Id = reader.GetInt64(0),
            Name = reader.GetString(1),
            SortOrder = reader.GetInt32(2),
            CreatedAt = reader.GetString(3)
        } : null;
    }

    public TagGroup Create(string name)
    {
        var conn = _db.GetConnection();
        using var cmd = conn.CreateCommand();
        cmd.CommandText = "INSERT INTO TagGroups (Name, SortOrder, CreatedAt) VALUES (@Name, 0, @Now); SELECT last_insert_rowid();";
        cmd.Parameters.AddWithValue("@Name", name);
        cmd.Parameters.AddWithValue("@Now", DateTime.Now.ToString("O"));
        var id = (long)cmd.ExecuteScalar()!;
        return GetById(id)!;
    }

    public void Update(TagGroup group)
    {
        var conn = _db.GetConnection();
        using var cmd = conn.CreateCommand();
        cmd.CommandText = "UPDATE TagGroups SET Name=@Name, SortOrder=@SortOrder WHERE Id=@Id";
        cmd.Parameters.AddWithValue("@Id", group.Id);
        cmd.Parameters.AddWithValue("@Name", group.Name);
        cmd.Parameters.AddWithValue("@SortOrder", group.SortOrder);
        cmd.ExecuteNonQuery();
    }

    public void Delete(long id)
    {
        var conn = _db.GetConnection();
        // Set tags in this group to null group
        using var cmd1 = conn.CreateCommand();
        cmd1.CommandText = "UPDATE Tags SET GroupId=NULL WHERE GroupId=@Id";
        cmd1.Parameters.AddWithValue("@Id", id);
        cmd1.ExecuteNonQuery();

        using var cmd2 = conn.CreateCommand();
        cmd2.CommandText = "DELETE FROM TagGroups WHERE Id=@Id";
        cmd2.Parameters.AddWithValue("@Id", id);
        cmd2.ExecuteNonQuery();
    }
}
