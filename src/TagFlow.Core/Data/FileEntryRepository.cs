using Microsoft.Data.Sqlite;
using TagFlow.Core.Models;

namespace TagFlow.Core.Data;

public class FileEntryRepository
{
    private readonly DatabaseService _db;

    public FileEntryRepository(DatabaseService db) => _db = db;

    public FileEntry? GetByPath(string path)
    {
        var conn = _db.GetConnection();
        using var cmd = conn.CreateCommand();
        cmd.CommandText = @"SELECT Id, VolumeSerial, FileIdHigh, FileIdLow, Path, Name, Extension, IsDirectory, Size,
                            ModifiedAt, CreatedAt, UpdatedAt, State FROM FileEntries WHERE Path = @Path";
        cmd.Parameters.AddWithValue("@Path", path);
        using var reader = cmd.ExecuteReader();
        return reader.Read() ? ReadEntry(reader) : null;
    }

    /// <summary>从磁盘刷新后更新条目的大小、修改时间与名称。</summary>
    public int UpdateMetadata(long id, long size, string? modifiedAt, string name)
    {
        var conn = _db.GetConnection();
        using var cmd = conn.CreateCommand();
        cmd.CommandText = "UPDATE FileEntries SET Size=@Size, ModifiedAt=@Mod, Name=@Name, UpdatedAt=@Now WHERE Id=@Id";
        cmd.Parameters.AddWithValue("@Id", id);
        cmd.Parameters.AddWithValue("@Size", size);
        cmd.Parameters.AddWithValue("@Mod", (object?)modifiedAt ?? DBNull.Value);
        cmd.Parameters.AddWithValue("@Name", name);
        cmd.Parameters.AddWithValue("@Now", DateTime.Now.ToString("O"));
        return cmd.ExecuteNonQuery();
    }

    public FileEntry? GetById(long id)
    {
        var conn = _db.GetConnection();
        using var cmd = conn.CreateCommand();
        cmd.CommandText = @"SELECT Id, VolumeSerial, FileIdHigh, FileIdLow, Path, Name, Extension, IsDirectory, Size,
                            ModifiedAt, CreatedAt, UpdatedAt, State FROM FileEntries WHERE Id = @Id";
        cmd.Parameters.AddWithValue("@Id", id);
        using var reader = cmd.ExecuteReader();
        return reader.Read() ? ReadEntry(reader) : null;
    }

    public FileEntry? GetByFileIdentity(long volumeSerial, long fileIdHigh, long fileIdLow)
    {
        var conn = _db.GetConnection();
        using var cmd = conn.CreateCommand();
        cmd.CommandText = @"SELECT Id, VolumeSerial, FileIdHigh, FileIdLow, Path, Name, Extension, IsDirectory, Size,
                            ModifiedAt, CreatedAt, UpdatedAt, State FROM FileEntries
                            WHERE VolumeSerial=@Vol AND FileIdHigh=@IdH AND FileIdLow=@IdL";
        cmd.Parameters.AddWithValue("@Vol", volumeSerial);
        cmd.Parameters.AddWithValue("@IdH", fileIdHigh);
        cmd.Parameters.AddWithValue("@IdL", fileIdLow);
        using var reader = cmd.ExecuteReader();
        return reader.Read() ? ReadEntry(reader) : null;
    }

    public List<FileEntry> GetByTagId(long tagId)
    {
        var entries = new List<FileEntry>();
        var conn = _db.GetConnection();
        using var cmd = conn.CreateCommand();
        cmd.CommandText = @"SELECT fe.Id, fe.VolumeSerial, fe.FileIdHigh, fe.FileIdLow, fe.Path, fe.Name, fe.Extension,
                            fe.IsDirectory, fe.Size, fe.ModifiedAt, fe.CreatedAt, fe.UpdatedAt, fe.State
                            FROM FileEntries fe
                            INNER JOIN FileTags ft ON fe.Id = ft.FileEntryId
                            WHERE ft.TagId = @TagId AND fe.State = 0
                            ORDER BY fe.UpdatedAt DESC";
        cmd.Parameters.AddWithValue("@TagId", tagId);
        using var reader = cmd.ExecuteReader();
        while (reader.Read())
            entries.Add(ReadEntry(reader));
        return entries;
    }

    public List<FileEntry> GetByTagIds(List<long> tagIds, bool intersect = true)
    {
        if (tagIds.Count == 0) return new List<FileEntry>();

        var entries = new List<FileEntry>();
        var conn = _db.GetConnection();
        using var cmd = conn.CreateCommand();

        if (intersect)
        {
            // Files that have ALL specified tags (intersection)
            var placeholders = string.Join(",", tagIds.Select((_, i) => $"@Tag{i}"));
            cmd.CommandText = $@"SELECT fe.Id, fe.VolumeSerial, fe.FileIdHigh, fe.FileIdLow, fe.Path, fe.Name, fe.Extension,
                                fe.IsDirectory, fe.Size, fe.ModifiedAt, fe.CreatedAt, fe.UpdatedAt, fe.State
                                FROM FileEntries fe
                                INNER JOIN FileTags ft ON fe.Id = ft.FileEntryId
                                WHERE ft.TagId IN ({placeholders}) AND fe.State = 0
                                GROUP BY fe.Id
                                HAVING COUNT(DISTINCT ft.TagId) = @TagCount
                                ORDER BY fe.UpdatedAt DESC";
            cmd.Parameters.AddWithValue("@TagCount", tagIds.Count);
        }
        else
        {
            // Files that have ANY of the specified tags (union)
            var placeholders = string.Join(",", tagIds.Select((_, i) => $"@Tag{i}"));
            cmd.CommandText = $@"SELECT DISTINCT fe.Id, fe.VolumeSerial, fe.FileIdHigh, fe.FileIdLow, fe.Path, fe.Name, fe.Extension,
                                fe.IsDirectory, fe.Size, fe.ModifiedAt, fe.CreatedAt, fe.UpdatedAt, fe.State
                                FROM FileEntries fe
                                INNER JOIN FileTags ft ON fe.Id = ft.FileEntryId
                                WHERE ft.TagId IN ({placeholders}) AND fe.State = 0
                                ORDER BY fe.UpdatedAt DESC";
        }

        for (int i = 0; i < tagIds.Count; i++)
            cmd.Parameters.AddWithValue($"@Tag{i}", tagIds[i]);

        using var reader = cmd.ExecuteReader();
        while (reader.Read())
            entries.Add(ReadEntry(reader));
        return entries;
    }

    public List<FileEntry> Search(string? keyword, string? extension, DateTime? fromDate, DateTime? toDate,
        string sortBy = "UpdatedAt", bool desc = true)
    {
        var entries = new List<FileEntry>();
        var conn = _db.GetConnection();
        using var cmd = conn.CreateCommand();

        var conditions = new List<string> { "fe.State = 0" };
        if (!string.IsNullOrWhiteSpace(keyword))
        {
            conditions.Add("(fe.Name LIKE @Keyword OR fe.Path LIKE @Keyword)");
            cmd.Parameters.AddWithValue("@Keyword", $"%{keyword}%");
        }
        if (!string.IsNullOrWhiteSpace(extension))
        {
            conditions.Add("fe.Extension = @Extension");
            cmd.Parameters.AddWithValue("@Extension", extension.StartsWith('.') ? extension : $".{extension}");
        }
        if (fromDate.HasValue)
        {
            conditions.Add("fe.ModifiedAt >= @FromDate");
            cmd.Parameters.AddWithValue("@FromDate", fromDate.Value.ToString("O"));
        }
        if (toDate.HasValue)
        {
            conditions.Add("fe.ModifiedAt <= @ToDate");
            cmd.Parameters.AddWithValue("@ToDate", toDate.Value.ToString("O"));
        }

        var sortColumn = sortBy switch
        {
            "Name" => "fe.Name",
            "Size" => "fe.Size",
            "ModifiedAt" => "fe.ModifiedAt",
            _ => "fe.UpdatedAt"
        };
        var direction = desc ? "DESC" : "ASC";

        cmd.CommandText = $@"SELECT fe.Id, fe.VolumeSerial, fe.FileIdHigh, fe.FileIdLow, fe.Path, fe.Name, fe.Extension,
                            fe.IsDirectory, fe.Size, fe.ModifiedAt, fe.CreatedAt, fe.UpdatedAt, fe.State
                            FROM FileEntries fe
                            WHERE {string.Join(" AND ", conditions)}
                            ORDER BY {sortColumn} {direction}";

        using var reader = cmd.ExecuteReader();
        while (reader.Read())
            entries.Add(ReadEntry(reader));
        return entries;
    }

    public FileEntry Create(string path, long volumeSerial, long fileIdHigh, long fileIdLow,
        string name, string extension, bool isDirectory, long size, DateTime? modifiedAt)
    {
        var conn = _db.GetConnection();
        using var cmd = conn.CreateCommand();
        var now = DateTime.Now.ToString("O");
        cmd.CommandText = @"INSERT INTO FileEntries (VolumeSerial, FileIdHigh, FileIdLow, Path, Name, Extension,
                            IsDirectory, Size, ModifiedAt, CreatedAt, UpdatedAt, State)
                            VALUES (@Vol, @IdH, @IdL, @Path, @Name, @Ext, @IsDir, @Size, @Mod, @Now, @Now, 0);
                            SELECT last_insert_rowid();";
        cmd.Parameters.AddWithValue("@Vol", volumeSerial);
        cmd.Parameters.AddWithValue("@IdH", fileIdHigh);
        cmd.Parameters.AddWithValue("@IdL", fileIdLow);
        cmd.Parameters.AddWithValue("@Path", path);
        cmd.Parameters.AddWithValue("@Name", name);
        cmd.Parameters.AddWithValue("@Ext", extension);
        cmd.Parameters.AddWithValue("@IsDir", isDirectory ? 1 : 0);
        cmd.Parameters.AddWithValue("@Size", size);
        cmd.Parameters.AddWithValue("@Mod", modifiedAt?.ToString("O") ?? (object)DBNull.Value);
        cmd.Parameters.AddWithValue("@Now", now);
        var id = (long)cmd.ExecuteScalar()!;
        return GetById(id)!;
    }

    public void UpdatePath(long id, string newPath)
    {
        var conn = _db.GetConnection();
        using var cmd = conn.CreateCommand();
        cmd.CommandText = "UPDATE FileEntries SET Path=@Path, UpdatedAt=@Now WHERE Id=@Id";
        cmd.Parameters.AddWithValue("@Id", id);
        cmd.Parameters.AddWithValue("@Path", newPath);
        cmd.Parameters.AddWithValue("@Now", DateTime.Now.ToString("O"));
        cmd.ExecuteNonQuery();
    }

    public void SetState(long id, FileEntryState state)
    {
        var conn = _db.GetConnection();
        using var cmd = conn.CreateCommand();
        cmd.CommandText = "UPDATE FileEntries SET State=@State, UpdatedAt=@Now WHERE Id=@Id";
        cmd.Parameters.AddWithValue("@Id", id);
        cmd.Parameters.AddWithValue("@State", (int)state);
        cmd.Parameters.AddWithValue("@Now", DateTime.Now.ToString("O"));
        cmd.ExecuteNonQuery();
    }

    public void Delete(long id)
    {
        var conn = _db.GetConnection();
        using var cmd = conn.CreateCommand();
        cmd.CommandText = "DELETE FROM FileEntries WHERE Id=@Id";
        cmd.Parameters.AddWithValue("@Id", id);
        cmd.ExecuteNonQuery();
    }

    public void DeleteByState(FileEntryState state)
    {
        var conn = _db.GetConnection();
        using var cmd = conn.CreateCommand();
        cmd.CommandText = "DELETE FROM FileEntries WHERE State=@State";
        cmd.Parameters.AddWithValue("@State", (int)state);
        cmd.ExecuteNonQuery();
    }

    public List<FileEntry> GetByState(FileEntryState state)
    {
        var entries = new List<FileEntry>();
        var conn = _db.GetConnection();
        using var cmd = conn.CreateCommand();
        cmd.CommandText = @"SELECT Id, VolumeSerial, FileIdHigh, FileIdLow, Path, Name, Extension, IsDirectory, Size,
                            ModifiedAt, CreatedAt, UpdatedAt, State FROM FileEntries WHERE State=@State";
        cmd.Parameters.AddWithValue("@State", (int)state);
        using var reader = cmd.ExecuteReader();
        while (reader.Read())
            entries.Add(ReadEntry(reader));
        return entries;
    }

    public int GetCountByTagId(long tagId)
    {
        var conn = _db.GetConnection();
        using var cmd = conn.CreateCommand();
        cmd.CommandText = "SELECT COUNT(*) FROM FileTags WHERE TagId=@TagId";
        cmd.Parameters.AddWithValue("@TagId", tagId);
        return Convert.ToInt32((long)cmd.ExecuteScalar()!);
    }

    public List<Tag> GetTagsForEntry(long fileEntryId)
    {
        var tags = new List<Tag>();
        var conn = _db.GetConnection();
        using var cmd = conn.CreateCommand();
        cmd.CommandText = @"SELECT t.Id, t.Name, t.Color, t.Remark, t.GroupId, t.ParentId,
                            t.IsFavorite, t.UseCount, t.LastUsedAt, t.SortOrder, t.CreatedAt, 0
                            FROM Tags t INNER JOIN FileTags ft ON t.Id = ft.TagId
                            WHERE ft.FileEntryId = @EntryId ORDER BY t.Name";
        cmd.Parameters.AddWithValue("@EntryId", fileEntryId);
        using var reader = cmd.ExecuteReader();
        while (reader.Read())
            tags.Add(TagRepositoryReadHelper.ReadTag(reader));
        return tags;
    }

    public void AddTag(long fileEntryId, long tagId)
    {
        var conn = _db.GetConnection();
        using var cmd = conn.CreateCommand();
        cmd.CommandText = "INSERT OR IGNORE INTO FileTags (FileEntryId, TagId) VALUES (@EntryId, @TagId)";
        cmd.Parameters.AddWithValue("@EntryId", fileEntryId);
        cmd.Parameters.AddWithValue("@TagId", tagId);
        cmd.ExecuteNonQuery();
    }

    public void RemoveTag(long fileEntryId, long tagId)
    {
        var conn = _db.GetConnection();
        using var cmd = conn.CreateCommand();
        cmd.CommandText = "DELETE FROM FileTags WHERE FileEntryId=@EntryId AND TagId=@TagId";
        cmd.Parameters.AddWithValue("@EntryId", fileEntryId);
        cmd.Parameters.AddWithValue("@TagId", tagId);
        cmd.ExecuteNonQuery();
    }

    public void RemoveAllTags(long fileEntryId)
    {
        var conn = _db.GetConnection();
        using var cmd = conn.CreateCommand();
        cmd.CommandText = "DELETE FROM FileTags WHERE FileEntryId=@EntryId";
        cmd.Parameters.AddWithValue("@EntryId", fileEntryId);
        cmd.ExecuteNonQuery();
    }

    public void SetTags(long fileEntryId, List<long> tagIds)
    {
        var conn = _db.GetConnection();
        using var txn = conn.BeginTransaction();
        try
        {
            using var delCmd = conn.CreateCommand();
            delCmd.Transaction = txn;
            delCmd.CommandText = "DELETE FROM FileTags WHERE FileEntryId=@EntryId";
            delCmd.Parameters.AddWithValue("@EntryId", fileEntryId);
            delCmd.ExecuteNonQuery();

            foreach (var tagId in tagIds)
            {
                using var insCmd = conn.CreateCommand();
                insCmd.Transaction = txn;
                insCmd.CommandText = "INSERT OR IGNORE INTO FileTags (FileEntryId, TagId) VALUES (@EntryId, @TagId)";
                insCmd.Parameters.AddWithValue("@EntryId", fileEntryId);
                insCmd.Parameters.AddWithValue("@TagId", tagId);
                insCmd.ExecuteNonQuery();
            }
            txn.Commit();
        }
        catch
        {
            txn.Rollback();
            throw;
        }
    }

    public int GetTotalCount()
    {
        var conn = _db.GetConnection();
        using var cmd = conn.CreateCommand();
        cmd.CommandText = "SELECT COUNT(*) FROM FileEntries WHERE State=0";
        return Convert.ToInt32((long)cmd.ExecuteScalar()!);
    }

    private static FileEntry ReadEntry(SqliteDataReader reader)
    {
        return new FileEntry
        {
            Id = reader.GetInt64(0),
            VolumeSerial = reader.GetInt64(1),
            FileIdHigh = reader.GetInt64(2),
            FileIdLow = reader.GetInt64(3),
            Path = reader.GetString(4),
            Name = reader.GetString(5),
            Extension = reader.IsDBNull(6) ? "" : reader.GetString(6),
            IsDirectory = reader.GetInt32(7) == 1,
            Size = reader.GetInt64(8),
            ModifiedAt = reader.IsDBNull(9) ? null : reader.GetString(9),
            CreatedAt = reader.GetString(10),
            UpdatedAt = reader.GetString(11),
            State = (FileEntryState)reader.GetInt32(12)
        };
    }
}

// Helper to avoid code duplication with TagRepository
internal static class TagRepositoryReadHelper
{
    public static Tag ReadTag(SqliteDataReader reader)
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
