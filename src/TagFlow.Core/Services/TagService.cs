using TagFlow.Core.Data;
using TagFlow.Core.Models;

namespace TagFlow.Core.Services;

public class TagService
{
    private readonly TagRepository _tagRepo;
    private readonly TagGroupRepository _groupRepo;
    private readonly FileEntryRepository _fileRepo;

    public TagService(TagRepository tagRepo, TagGroupRepository groupRepo, FileEntryRepository fileRepo)
    {
        _tagRepo = tagRepo;
        _groupRepo = groupRepo;
        _fileRepo = fileRepo;
    }

    // Tag CRUD
    public List<Tag> GetAllTags() => _tagRepo.GetAll();
    public List<Tag> GetTagsByGroup(long? groupId) => _tagRepo.GetByGroup(groupId);
    public Tag? GetTag(long id) => _tagRepo.GetById(id);
    public List<Tag> SearchTags(string keyword) => _tagRepo.Search(keyword);
    public List<Tag> GetEmptyTags() => _tagRepo.GetEmptyTags();
    public List<Tag> GetFavorites() => _tagRepo.GetFavorites();
    public List<Tag> GetFrequentlyUsed(int limit = 10) => _tagRepo.GetFrequentlyUsed(limit);

    public Tag CreateTag(string name, string? color = null, long? groupId = null, long? parentId = null)
    {
        color ??= TagColors.NextDefault();
        return _tagRepo.Create(name, color, "", groupId, parentId);
    }

    public Tag? CreateTagIfNotExists(string name, string? color = null)
    {
        var existing = _tagRepo.GetByName(name);
        if (existing != null) return existing;
        color ??= TagColors.NextDefault();
        return _tagRepo.Create(name, color);
    }

    public void UpdateTag(Tag tag) => _tagRepo.Update(tag);
    public void RenameTag(long id, string newName)
    {
        var tag = _tagRepo.GetById(id);
        if (tag != null)
        {
            tag.Name = newName;
            _tagRepo.Update(tag);
        }
    }
    public void SetTagColor(long id, string color)
    {
        var tag = _tagRepo.GetById(id);
        if (tag != null)
        {
            tag.Color = color;
            _tagRepo.Update(tag);
        }
    }
    public void ToggleFavorite(long id)
    {
        var tag = _tagRepo.GetById(id);
        if (tag != null)
        {
            tag.IsFavorite = !tag.IsFavorite;
            _tagRepo.Update(tag);
        }
    }
    public void DeleteTag(long id, bool unbindFiles = true)
    {
        if (unbindFiles)
        {
            // Remove all file-tag associations for this tag
            var entries = _fileRepo.GetByTagId(id);
            foreach (var entry in entries)
                _fileRepo.RemoveTag(entry.Id, id);
        }
        _tagRepo.Delete(id);
    }

    public void DeleteEmptyTags()
    {
        foreach (var tag in _tagRepo.GetEmptyTags())
            _tagRepo.Delete(tag.Id);
    }

    // TagGroup CRUD
    public List<TagGroup> GetAllGroups() => _groupRepo.GetAll();
    public TagGroup CreateGroup(string name) => _groupRepo.Create(name);
    public void UpdateGroup(TagGroup group) => _groupRepo.Update(group);
    public void DeleteGroup(long id) => _groupRepo.Delete(id);

    // Auto-complete tags
    public List<Tag> GetSuggestions(string input, int limit = 8)
    {
        if (string.IsNullOrWhiteSpace(input))
            return GetFrequentlyUsed(limit);

        return _tagRepo.Search(input)
            .OrderByDescending(t => t.UseCount)
            .Take(limit)
            .ToList();
    }

    public void RecordTagUsage(long tagId) => _tagRepo.IncrementUseCount(tagId);
}
