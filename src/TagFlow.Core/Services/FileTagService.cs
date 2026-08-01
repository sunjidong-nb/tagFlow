using TagFlow.Core.Data;
using TagFlow.Core.Interop;
using TagFlow.Core.Models;

namespace TagFlow.Core.Services;

public class FileTagService
{
    private readonly FileEntryRepository _fileRepo;
    private readonly TagRepository _tagRepo;
    private readonly FileIdentityService _identityService;

    public FileTagService(FileEntryRepository fileRepo, TagRepository tagRepo, FileIdentityService identityService)
    {
        _fileRepo = fileRepo;
        _tagRepo = tagRepo;
        _identityService = identityService;
    }

    /// <summary>Get or create a file entry for a path</summary>
    public FileEntry GetOrCreateEntry(string path)
    {
        var absPath = Path.GetFullPath(path);
        var existing = _fileRepo.GetByPath(absPath);
        if (existing != null) return existing;

        // Try to find by NTFS identity (file may have been moved)
        var identity = _identityService.TryGetIdentity(absPath);
        if (identity.IsValid)
        {
            var idParts = ParseIdentity(identity);
            var byId = _fileRepo.GetByFileIdentity(idParts.Vol, idParts.IdH, idParts.IdL);
            if (byId != null)
            {
                // Update path since file was moved/renamed
                _fileRepo.UpdatePath(byId.Id, absPath);
                return _fileRepo.GetById(byId.Id)!;
            }
        }

        // Create new entry
        var isDir = Directory.Exists(absPath);
        var name = Path.GetFileName(absPath);
        var ext = (isDir ? "" : Path.GetExtension(absPath) ?? "").ToLowerInvariant();
        long size = 0;
        DateTime? mod = null;
        if (!isDir)
        {
            try
            {
                var fi = new FileInfo(absPath);
                if (fi.Exists)
                {
                    size = fi.Length;
                    mod = fi.LastWriteTime;
                }
            }
            catch { }
        }

        long vol = 0, idH = 0, idL = 0;
        if (identity.IsValid)
        {
            var idParts = ParseIdentity(identity);
            vol = idParts.Vol;
            idH = idParts.IdH;
            idL = idParts.IdL;
        }

        return _fileRepo.Create(absPath, vol, idH, idL, name, ext, isDir, size, mod);
    }

    public FileEntry? GetEntry(string path)
    {
        return _fileRepo.GetByPath(Path.GetFullPath(path));
    }

    public FileEntry? GetEntryById(long id) => _fileRepo.GetById(id);

    public List<Tag> GetTags(string path)
    {
        var entry = GetEntry(path);
        return entry != null ? _fileRepo.GetTagsForEntry(entry.Id) : new List<Tag>();
    }

    public List<Tag> GetTagsForEntry(long entryId) => _fileRepo.GetTagsForEntry(entryId);

    /// <summary>Add tags to a file/folder</summary>
    public void AddTags(string path, List<long> tagIds)
    {
        var entry = GetOrCreateEntry(path);
        foreach (var tagId in tagIds)
        {
            _fileRepo.AddTag(entry.Id, tagId);
            _tagRepo.IncrementUseCount(tagId);
        }
    }

    /// <summary>Remove a specific tag from a file</summary>
    public void RemoveTag(string path, long tagId)
    {
        var entry = GetEntry(path);
        if (entry != null)
            _fileRepo.RemoveTag(entry.Id, tagId);
    }

    /// <summary>Remove all tags from a file</summary>
    public void ClearTags(string path)
    {
        var entry = GetEntry(path);
        if (entry != null)
            _fileRepo.RemoveAllTags(entry.Id);
    }

    /// <summary>Set exact tags for a file (replace all)</summary>
    public void SetTags(string path, List<long> tagIds)
    {
        var entry = GetOrCreateEntry(path);
        _fileRepo.SetTags(entry.Id, tagIds);
        foreach (var tagId in tagIds)
            _tagRepo.IncrementUseCount(tagId);
    }

    /// <summary>Add tags to multiple files</summary>
    public int AddTagsBatch(List<string> paths, List<long> tagIds)
    {
        int count = 0;
        foreach (var path in paths)
        {
            try
            {
                AddTags(path, tagIds);
                count++;
            }
            catch { /* skip inaccessible files */ }
        }
        return count;
    }

    /// <summary>Remove a tag from multiple files</summary>
    public int RemoveTagBatch(List<string> paths, long tagId)
    {
        int count = 0;
        foreach (var path in paths)
        {
            try
            {
                RemoveTag(path, tagId);
                count++;
            }
            catch { }
        }
        return count;
    }

    /// <summary>Clear all tags from multiple files</summary>
    public int ClearTagsBatch(List<string> paths)
    {
        int count = 0;
        foreach (var path in paths)
        {
            try
            {
                ClearTags(path);
                count++;
            }
            catch { }
        }
        return count;
    }

    /// <summary>Get files by tag</summary>
    public List<FileEntry> GetFilesByTag(long tagId) => _fileRepo.GetByTagId(tagId);

    /// <summary>Get files by multiple tags</summary>
    public List<FileEntry> GetFilesByTags(List<long> tagIds, bool intersect = true)
        => _fileRepo.GetByTagIds(tagIds, intersect);

    /// <summary>Search files with conditions</summary>
    public List<FileEntry> SearchFiles(string? keyword, string? extension = null,
        DateTime? fromDate = null, DateTime? toDate = null,
        string sortBy = "UpdatedAt", bool desc = true)
        => _fileRepo.Search(keyword, extension, fromDate, toDate, sortBy, desc);

    /// <summary>Mark file as deleted (moved to recycle bin)</summary>
    public void MarkAsRecycled(string path)
    {
        var entry = _fileRepo.GetByPath(path);
        if (entry != null)
            _fileRepo.SetState(entry.Id, FileEntryState.Recycled);
    }

    /// <summary>Restore file from recycle bin</summary>
    public void RestoreFromRecycled(string path)
    {
        var entry = _fileRepo.GetByPath(path);
        if (entry != null)
            _fileRepo.SetState(entry.Id, FileEntryState.Normal);
    }

    /// <summary>Permanently delete file entry</summary>
    public void PermanentlyDelete(string path)
    {
        var entry = _fileRepo.GetByPath(path);
        if (entry != null)
            _fileRepo.Delete(entry.Id);
    }

    /// <summary>Sync file path changes (called when files are moved/renamed)</summary>
    public void SyncPathChange(string oldPath, string newPath)
    {
        var entry = _fileRepo.GetByPath(oldPath);
        if (entry != null)
        {
            _fileRepo.UpdatePath(entry.Id, Path.GetFullPath(newPath));
        }
    }

    /// <summary>Get total tracked file count</summary>
    public int GetTotalFileCount() => _fileRepo.GetTotalCount();

    /// <summary>Validate that paths still exist, mark missing ones</summary>
    public int ValidateFiles()
    {
        var allFiles = _fileRepo.Search(null, null, null, null, "UpdatedAt", false);
        int missing = 0;
        foreach (var entry in allFiles)
        {
            if (!File.Exists(entry.Path) && !Directory.Exists(entry.Path))
            {
                // Try to resolve by NTFS identity
                var identity = _identityService.TryGetIdentity(entry.Path);
                if (identity.IsValid)
                {
                    var resolved = _identityService.TryResolvePath(identity);
                    if (resolved != null && (File.Exists(resolved) || Directory.Exists(resolved)))
                    {
                        _fileRepo.UpdatePath(entry.Id, resolved);
                        continue;
                    }
                }
                _fileRepo.SetState(entry.Id, FileEntryState.Missing);
                missing++;
            }
        }
        return missing;
    }

    /// <summary>从磁盘重新读取所有正常条目的大小与修改时间，返回更新数量。</summary>
    public int RefreshMetadataFromDisk()
    {
        var entries = _fileRepo.Search(null, null, null, null, "UpdatedAt", false);
        int updated = 0;
        foreach (var entry in entries)
        {
            if (entry.State != FileEntryState.Normal) continue;
            try
            {
                string? newName = null;
                long newSize = 0;
                DateTime? newMod = null;
                if (entry.IsDirectory)
                {
                    var di = new DirectoryInfo(entry.Path);
                    if (!di.Exists) continue; // 不存在则保持原值，交由校验流程处理
                    newName = di.Name;
                    newMod = di.LastWriteTime;
                }
                else
                {
                    var fi = new FileInfo(entry.Path);
                    if (!fi.Exists) continue;
                    newName = fi.Name;
                    newSize = fi.Length;
                    newMod = fi.LastWriteTime;
                }

                var modStr = newMod?.ToString("O");
                if (entry.Size != newSize || entry.ModifiedAt != modStr || entry.Name != newName)
                {
                    _fileRepo.UpdateMetadata(entry.Id, newSize, modStr, newName!);
                    updated++;
                }
            }
            catch { }
        }
        return updated;
    }

    /// <summary>扫描已跟踪文件所在目录，发现并纳入新增的文件/文件夹。</summary>
    public int ScanTrackedDirectories()
    {
        var entries = _fileRepo.Search(null, null, null, null, "UpdatedAt", false);
        var dirs = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        foreach (var e in entries)
        {
            if (e.State != FileEntryState.Normal) continue;
            var dir = Path.GetDirectoryName(e.Path);
            if (!string.IsNullOrEmpty(dir)) dirs.Add(dir);
        }

        int added = 0;
        foreach (var dir in dirs)
        {
            if (!Directory.Exists(dir)) continue;
            added += ScanDirectoryInternal(dir, includeSubfolders: false);
        }
        return added;
    }

    /// <summary>扫描指定目录，将其中的文件与子文件夹纳入管理（已存在的跳过）。</summary>
    public int ScanDirectory(string folder, bool includeSubfolders)
    {
        if (!Directory.Exists(folder)) return 0;
        return ScanDirectoryInternal(folder, includeSubfolders);
    }

    private int ScanDirectoryInternal(string folder, bool includeSubfolders)
    {
        int added = 0;
        var option = includeSubfolders ? SearchOption.AllDirectories : SearchOption.TopDirectoryOnly;
        try
        {
            foreach (var f in Directory.EnumerateFiles(folder, "*", option))
            {
                var full = Path.GetFullPath(f);
                if (_fileRepo.GetByPath(full) == null)
                {
                    GetOrCreateEntry(full);
                    added++;
                }
            }
            foreach (var d in Directory.EnumerateDirectories(folder, "*", option))
            {
                var full = Path.GetFullPath(d);
                if (_fileRepo.GetByPath(full) == null)
                {
                    GetOrCreateEntry(full);
                    added++;
                }
            }
        }
        catch { }
        return added;
    }

    /// <summary>Parse FileIdentity into numeric components for DB storage</summary>
    private static (long Vol, long IdH, long IdL) ParseIdentity(FileIdentity identity)
    {
        long vol = 0;
        try
        {
            vol = long.Parse(identity.VolumeSerial, System.Globalization.NumberStyles.HexNumber);
        }
        catch { }

        long idH = 0, idL = 0;
        try
        {
            var fileId = identity.FileId.PadLeft(32, '0');
            if (fileId.Length > 16)
            {
                idH = long.Parse(fileId[..^16], System.Globalization.NumberStyles.HexNumber);
                idL = long.Parse(fileId[^16..], System.Globalization.NumberStyles.HexNumber);
            }
            else
            {
                idL = long.Parse(fileId, System.Globalization.NumberStyles.HexNumber);
            }
        }
        catch { }

        return (vol, idH, idL);
    }
}
