using System.Collections.ObjectModel;
using System.ComponentModel;
using System.Runtime.CompilerServices;
using System.Windows;
using System.Windows.Input;
using TagFlow.App;
using TagFlow.App.Services;
using TagFlow.Core.Models;
using TagFlow.Core.Services;

namespace TagFlow.App.ViewModels;

public class MainViewModel : INotifyPropertyChanged
{
    private readonly TagService _tagService;
    private readonly FileTagService _fileTagService;
    private readonly BackupService _backupService;
    private readonly OperationLogService _logService;
    private readonly AppSettingService _settingService;

    public MainViewModel(TagService tagService, FileTagService fileTagService,
        BackupService backupService, OperationLogService logService, AppSettingService settingService)
    {
        _tagService = tagService;
        _fileTagService = fileTagService;
        _backupService = backupService;
        _logService = logService;
        _settingService = settingService;

        InitializeCommands();
    }

    #region Properties

    // Tags
    public ObservableCollection<TagViewModel> Tags { get; } = new();
    public ObservableCollection<TagGroup> TagGroups { get; } = new();
    public ObservableCollection<TagViewModel> FavoriteTags { get; } = new();

    // Files
    public ObservableCollection<FileEntryViewModel> Files { get; } = new();

    // Folder tree
    public ObservableCollection<FolderNode> DirectoryTree { get; } = new();
    private FolderNode? _selectedFolder;

    // 已跟踪文件路径 -> VM 映射，供浏览磁盘文件夹时复用（含标签）
    private readonly Dictionary<string, FileEntryViewModel> _trackedByPath
        = new(StringComparer.OrdinalIgnoreCase);
    public FolderNode? SelectedFolder
    {
        get => _selectedFolder;
        set
        {
            _selectedFolder = value;
            // 选中根节点“全部文件”时 FullPath 为空，显示全部
            OnPropertyChanged();
            if (value != null) OnFolderSelected(value);
        }
    }

    // Tag search/filter
    private string _tagSearchText = "";
    public string TagSearchText
    {
        get => _tagSearchText;
        set { _tagSearchText = value; OnPropertyChanged(); FilterTags(); }
    }

    private string _fileSearchText = "";
    public string FileSearchText
    {
        get => _fileSearchText;
        set { _fileSearchText = value; OnPropertyChanged(); SearchFiles(); }
    }

    // Selected items
    private TagViewModel? _selectedTag;
    public TagViewModel? SelectedTag
    {
        get => _selectedTag;
        set { _selectedTag = value; OnPropertyChanged(); if (value != null) FilterByTag(value); }
    }

    private FileEntryViewModel? _selectedFile;
    public FileEntryViewModel? SelectedFile
    {
        get => _selectedFile;
        set { _selectedFile = value; OnPropertyChanged(); OnPropertyChanged(nameof(HasSelectedFile)); }
    }

    public bool HasSelectedFile => _selectedFile != null;

    // Status
    private string _statusText = "就绪";
    public string StatusText { get => _statusText; set { _statusText = value; OnPropertyChanged(); } }

    private int _tagCount;
    public int TagCount { get => _tagCount; set { _tagCount = value; OnPropertyChanged(); } }

    private int _fileCount;
    public int FileCount { get => _fileCount; set { _fileCount = value; OnPropertyChanged(); } }

    // New tag editor
    private string _newTagName = "";
    public string NewTagName { get => _newTagName; set { _newTagName = value; OnPropertyChanged(); } }

    private string _newTagColor = "#4F8EF7";
    public string NewTagColor { get => _newTagColor; set { _newTagColor = value; OnPropertyChanged(); } }

    private string _tagResultMessage = "";
    public string TagResultMessage { get => _tagResultMessage; set { _tagResultMessage = value; OnPropertyChanged(); } }

    // Tag editor dialog properties
    private bool _isTagEditorOpen;
    public bool IsTagEditorOpen { get => _isTagEditorOpen; set { _isTagEditorOpen = value; OnPropertyChanged(); } }

    private List<string> _pendingTagPaths = new();

    private string _tagEditorNewTagName = "";
    public string TagEditorNewTagName { get => _tagEditorNewTagName; set { _tagEditorNewTagName = value; OnPropertyChanged(); } }

    public List<string> PendingTagPaths => _pendingTagPaths;

    #endregion

    #region Commands

    public ICommand CreateTagCommand { get; private set; } = null!;
    public ICommand DeleteTagCommand { get; private set; } = null!;
    public ICommand ToggleFavoriteCommand { get; private set; } = null!;
    public ICommand ClearEmptyTagsCommand { get; private set; } = null!;
    public ICommand AddFilesCommand { get; private set; } = null!;
    public ICommand RemoveTagFromFileCommand { get; private set; } = null!;
    public ICommand ClearFileTagsCommand { get; private set; } = null!;
    public ICommand OpenFileCommand { get; private set; } = null!;
    public ICommand OpenFolderCommand { get; private set; } = null!;
    public ICommand RefreshDataCommand { get; private set; } = null!;
    public ICommand BackupCommand { get; private set; } = null!;
    public ICommand RestoreCommand { get; private set; } = null!;
    public ICommand ExportCommand { get; private set; } = null!;
    public ICommand ValidateFilesCommand { get; private set; } = null!;
    public ICommand SettingsCommand { get; private set; } = null!;
    public ICommand TagEditorAddTagCommand { get; private set; } = null!;
    public ICommand TagEditorCreateTagCommand { get; private set; } = null!;
    public ICommand RefreshFilesCommand { get; private set; } = null!;

    // ListView item context menu
    public ICommand AddTagToFileCommand { get; private set; } = null!;
    public ICommand OpenFileItemCommand { get; private set; } = null!;
    public ICommand OpenFolderItemCommand { get; private set; } = null!;
    public ICommand ClearTagsForFileCommand { get; private set; } = null!;

    // Tag suggestion list for autocomplete
    public ObservableCollection<TagViewModel> TagSuggestions { get; } = new();

    private void InitializeCommands()
    {
        CreateTagCommand = new RelayCommand(CreateTag, () => !string.IsNullOrWhiteSpace(NewTagName));
        DeleteTagCommand = new RelayCommand<TagViewModel>(DeleteTag);
        ToggleFavoriteCommand = new RelayCommand<TagViewModel>(ToggleFavorite);
        ClearEmptyTagsCommand = new RelayCommand(ClearEmptyTags);
        AddFilesCommand = new RelayCommand(AddFiles);
        RemoveTagFromFileCommand = new RelayCommand<TagViewModel>(RemoveTagFromFile);
        ClearFileTagsCommand = new RelayCommand(ClearSelectedFileTags);
        OpenFileCommand = new RelayCommand(OpenSelectedFile, () => HasSelectedFile);
        OpenFolderCommand = new RelayCommand(OpenSelectedFileLocation, () => HasSelectedFile);
        RefreshDataCommand = new RelayCommand(RefreshAll);
        BackupCommand = new RelayCommand(BackupData);
        RestoreCommand = new RelayCommand(RestoreData);
        ExportCommand = new RelayCommand(ExportData);
        ValidateFilesCommand = new RelayCommand(ValidateFiles);
        SettingsCommand = new RelayCommand(OpenSettings);
        TagEditorAddTagCommand = new RelayCommand<TagViewModel>(TagEditorAddTag);
        TagEditorCreateTagCommand = new RelayCommand(TagEditorCreateTag);
        RefreshFilesCommand = new RelayCommand(RefreshFilesList);

        AddTagToFileCommand = new RelayCommand<FileEntryViewModel>(AddTagToFile);
        OpenFileItemCommand = new RelayCommand<FileEntryViewModel>(OpenFileItem);
        OpenFolderItemCommand = new RelayCommand<FileEntryViewModel>(OpenFolderItem);
        ClearTagsForFileCommand = new RelayCommand<FileEntryViewModel>(ClearTagsForFile);
    }

    #endregion

    #region Core Methods

    public void RefreshAll()
    {
        RefreshTags();
        RefreshGroups();
        RefreshFavorites();
        RefreshFiles();
        BuildDirectoryTree();
        StatusText = $"标签: {_tagCount} | 文件: {_fileCount}";
    }

    public void RefreshTags()
    {
        Tags.Clear();
        var tags = string.IsNullOrWhiteSpace(TagSearchText)
            ? _tagService.GetAllTags()
            : _tagService.SearchTags(TagSearchText);

        foreach (var t in tags)
            Tags.Add(new TagViewModel(t));
        TagCount = tags.Count;
    }

    public void RefreshGroups()
    {
        TagGroups.Clear();
        foreach (var g in _tagService.GetAllGroups())
            TagGroups.Add(g);
    }

    public void RefreshFavorites()
    {
        FavoriteTags.Clear();
        foreach (var t in _tagService.GetFavorites())
            FavoriteTags.Add(new TagViewModel(t));
    }

    private bool _fileViewRequested;

    public void RefreshFiles()
    {
        Files.Clear();
        _trackedByPath.Clear();
        if (!_fileViewRequested) { FileCount = 0; return; }
        var files = _fileTagService.SearchFiles(
            string.IsNullOrWhiteSpace(FileSearchText) ? null : FileSearchText,
            null, null, null, "UpdatedAt", true);

        foreach (var f in files)
        {
            var vm = new FileEntryViewModel(f);
            vm.Tags = _fileTagService.GetTagsForEntry(f.Id)
                .Select(t => new TagViewModel(t)).ToList();
            Files.Add(vm);
            if (!string.IsNullOrWhiteSpace(f.Path)) _trackedByPath[f.Path] = vm;
        }
        FileCount = files.Count;
    }

    #region Folder Tree

    /// <summary>
    /// 构建文件夹树：根节点“全部文件”列出所有已跟踪文件；其下以本机所有就绪盘符为根，
    /// 子目录在展开时延迟加载，从而能浏览整个文件系统。
    /// </summary>
    private void BuildDirectoryTree()
    {
        DirectoryTree.Clear();
        DirectoryTree.Add(new FolderNode { Name = "全部文件", FullPath = "", IsAllFiles = true });

        try
        {
            foreach (var drive in System.IO.DriveInfo.GetDrives())
            {
                if (!drive.IsReady) continue;
                var driveNode = new FolderNode
                {
                    Name = drive.Name.TrimEnd('\\'),
                    FullPath = drive.RootDirectory.FullName,
                    IsDrive = true
                };
                // 占位子节点使 TreeView 显示展开箭头，首次展开后再真实加载
                driveNode.Children.Add(new FolderNode
                {
                    Name = FolderNode.PlaceholderName,
                    FullPath = drive.RootDirectory.FullName
                });
                DirectoryTree.Add(driveNode);
            }
        }
        catch { /* 获取盘符失败，忽略 */ }
    }

    /// <summary>
    /// 沿路径逐级（延迟）加载目录树节点，返回从盘符根到目标路径的节点链。
    /// 供右侧列表双击文件夹下钻时，联动左侧树展开并选中对应节点。
    /// </summary>
    public List<FolderNode>? EnsureFolderChain(string path)
    {
        if (string.IsNullOrEmpty(path)) return null;
        var root = System.IO.Path.GetPathRoot(path);
        if (string.IsNullOrEmpty(root)) return null;
        var driveNode = DirectoryTree.FirstOrDefault(n => string.Equals(n.FullPath, root, StringComparison.OrdinalIgnoreCase));
        if (driveNode == null) return null;

        var chain = new List<FolderNode> { driveNode };
        var rest = path.Length > root.Length ? path.Substring(root.Length).TrimStart('\\') : "";
        if (string.IsNullOrEmpty(rest)) return chain;

        var current = driveNode;
        foreach (var seg in rest.Split(new[] { '\\' }, StringSplitOptions.RemoveEmptyEntries))
        {
            current.LoadChildrenIfNeeded();
            var child = current.Children.FirstOrDefault(c => string.Equals(c.Name, seg, StringComparison.OrdinalIgnoreCase));
            if (child == null) return null;
            chain.Add(child);
            current = child;
        }
        return chain;
    }

    /// <summary>
    /// 选中目录树节点时：
    /// - “全部文件”/空路径：列出所有已跟踪文件；
    /// - 具体盘符或文件夹：枚举该目录在磁盘上的直接子目录与文件（已跟踪的复用带标签的 VM）。
    /// </summary>
    private void OnFolderSelected(FolderNode node)
    {
        _fileViewRequested = true;
        if (node.IsAllFiles || string.IsNullOrEmpty(node.FullPath))
        {
            RefreshFiles();
            return;
        }

        Files.Clear();

        // 直接子目录（在右侧也列出，便于继续浏览与打标签）
        foreach (var dir in EnumerateDirectories(node.FullPath))
            Files.Add(CreateDirectoryVm(dir));

        // 直接文件：已跟踪则复用 VM（含标签），否则由磁盘信息构建
        foreach (var file in EnumerateFiles(node.FullPath))
        {
            if (_trackedByPath.TryGetValue(file, out var vm))
                Files.Add(vm);
            else
                Files.Add(CreateFileVmFromDisk(file));
        }

        FileCount = Files.Count;
        StatusText = $"文件夹: {node.FullPath}（{FileCount} 项）";
        SelectedFile = null;
    }

    private static IEnumerable<string> EnumerateDirectories(string folder)
    {
        try { return System.IO.Directory.EnumerateDirectories(folder); }
        catch { return Enumerable.Empty<string>(); }
    }

    private static IEnumerable<string> EnumerateFiles(string folder)
    {
        try { return System.IO.Directory.EnumerateFiles(folder); }
        catch { return Enumerable.Empty<string>(); }
    }

    private static FileEntryViewModel CreateDirectoryVm(string dirPath)
    {
        var di = new System.IO.DirectoryInfo(dirPath);
        return new FileEntryViewModel
        {
            Id = -1,
            Path = dirPath,
            Name = di.Name,
            IsDirectory = true,
            Size = 0,
            ModifiedAt = di.LastWriteTime.ToString("yyyy-MM-dd HH:mm:ss")
        };
    }

    private static FileEntryViewModel CreateFileVmFromDisk(string filePath)
    {
        var fi = new System.IO.FileInfo(filePath);
        var entry = new FileEntry
        {
            Id = -1,
            Path = filePath,
            Name = fi.Name,
            Extension = fi.Extension,
            IsDirectory = false,
            Size = fi.Exists ? fi.Length : 0,
            ModifiedAt = fi.Exists ? fi.LastWriteTime.ToString("yyyy-MM-dd HH:mm:ss") : ""
        };
        return new FileEntryViewModel(entry);
    }

    #endregion

    #region Context Menu Actions (ListView items)

    public void AddTagToFile(FileEntryViewModel? item)
    {
        if (item == null) return;
        SelectedFile = item;
        ShowTagEditorForFiles(new List<string> { item.Path });
    }

    public void OpenFileItem(FileEntryViewModel? item)
    {
        if (item == null) return;
        SelectedFile = item;
        OpenSelectedFile();
    }

    public void OpenFolderItem(FileEntryViewModel? item)
    {
        if (item == null) return;
        SelectedFile = item;
        OpenSelectedFileLocation();
    }

    public void ClearTagsForFile(FileEntryViewModel? item)
    {
        if (item == null) return;
        SelectedFile = item;
        var result = MessageBox.Show(
            $"确定清除「{item.Name}」的所有标签吗？",
            "清除标签", MessageBoxButton.YesNo, MessageBoxImage.Question);
        if (result == MessageBoxResult.Yes)
        {
            _fileTagService.ClearTags(item.Path);
            _logService.Log("FileTag", "ClearTags", $"清除 {item.Name} 的所有标签");
            RefreshAll();
            StatusText = $"已清除「{item.Name}」的所有标签";
        }
    }



    #endregion

    private void FilterByTag(TagViewModel tag)
    {
        Files.Clear();
        var files = _fileTagService.GetFilesByTag(tag.Id);
        foreach (var f in files)
        {
            var vm = new FileEntryViewModel(f);
            vm.Tags = _fileTagService.GetTagsForEntry(f.Id)
                .Select(t => new TagViewModel(t)).ToList();
            Files.Add(vm);
        }
        FileCount = files.Count;
        StatusText = $"标签「{tag.Name}」: {FileCount} 个文件";
    }

    private void FilterTags()
    {
        RefreshTags();
        StatusText = $"找到 {TagCount} 个标签";
    }

    private void SearchFiles()
    {
        _fileViewRequested = true;
        if (SelectedTag != null)
        {
            // Combine tag filter with text search
            var tagFiles = _fileTagService.GetFilesByTag(SelectedTag.Id);
            Files.Clear();
            var keyword = FileSearchText?.ToLower() ?? "";
            foreach (var f in tagFiles)
            {
                if (string.IsNullOrWhiteSpace(keyword) ||
                    f.Name.ToLower().Contains(keyword) ||
                    f.Path.ToLower().Contains(keyword))
                {
                    var vm = new FileEntryViewModel(f);
                    vm.Tags = _fileTagService.GetTagsForEntry(f.Id)
                        .Select(t => new TagViewModel(t)).ToList();
                    Files.Add(vm);
                }
            }
        }
        else
        {
            RefreshFiles();
        }
        StatusText = $"显示 {Files.Count} 个文件";
    }

    #endregion

    #region Command Handlers

    private void CreateTag()
    {
        if (string.IsNullOrWhiteSpace(NewTagName)) return;

        try
        {
            var tag = _tagService.CreateTagIfNotExists(NewTagName.Trim(), NewTagColor);
            if (tag == null) return;
            NewTagName = "";
            RefreshAll();
            _logService.Log("Tag", "Create", $"创建标签: {tag.Name}");
            StatusText = $"标签「{tag.Name}」已创建";
        }
        catch (Exception ex)
        {
            StatusText = $"创建标签失败: {ex.Message}";
        }
    }

    private void DeleteTag(TagViewModel? tag)
    {
        if (tag == null) return;
        var result = MessageBox.Show(
            $"确定删除标签「{tag.Name}」吗？\n将同时解绑所有关联文件。",
            "删除标签", MessageBoxButton.YesNo, MessageBoxImage.Warning);
        if (result == MessageBoxResult.Yes)
        {
            _tagService.DeleteTag(tag.Id, true);
            _logService.Log("Tag", "Delete", $"删除标签: {tag.Name}");
            RefreshAll();
            StatusText = $"标签「{tag.Name}」已删除";
        }
    }

    private void ToggleFavorite(TagViewModel? tag)
    {
        if (tag == null) return;
        _tagService.ToggleFavorite(tag.Id);
        RefreshAll();
    }

    private void ClearEmptyTags()
    {
        var empty = _tagService.GetEmptyTags();
        if (empty.Count == 0)
        {
            StatusText = "没有空标签";
            return;
        }
        var result = MessageBox.Show(
            $"找到 {empty.Count} 个空标签，确定全部删除吗？",
            "清理空标签", MessageBoxButton.YesNo, MessageBoxImage.Question);
        if (result == MessageBoxResult.Yes)
        {
            _tagService.DeleteEmptyTags();
            _logService.Log("Tag", "ClearEmpty", $"清理了 {empty.Count} 个空标签");
            RefreshAll();
            StatusText = $"已清理 {empty.Count} 个空标签";
        }
    }

    private void AddFiles()
    {
        var dlg = new Microsoft.Win32.OpenFileDialog
        {
            Title = "选择要打标的文件或文件夹",
            Multiselect = true,
            Filter = "所有文件|*.*"
        };

        if (dlg.ShowDialog() == true)
        {
            var paths = dlg.FileNames.ToList();
            ShowTagEditorForFiles(paths);
        }
    }

    public void ShowTagEditorForFiles(List<string> paths)
    {
        _pendingTagPaths = paths;
        IsTagEditorOpen = true;
        TagResultMessage = $"已选择 {paths.Count} 个文件/文件夹";
        UpdateTagSuggestions("");
    }

    public void UpdateTagSuggestions(string input)
    {
        TagSuggestions.Clear();
        var tags = _tagService.GetSuggestions(input, 10);
        foreach (var t in tags)
            TagSuggestions.Add(new TagViewModel(t));
    }

    private void TagEditorAddTag(TagViewModel? tag)
    {
        if (tag == null || _pendingTagPaths.Count == 0) return;

        int count = _fileTagService.AddTagsBatch(_pendingTagPaths, new List<long> { tag.Id });
        _tagService.RecordTagUsage(tag.Id);
        _logService.Log("FileTag", "AddTag", $"为 {count} 个文件添加标签: {tag.Name}");

        IsTagEditorOpen = false;
        _pendingTagPaths.Clear();
        RefreshAll();
        StatusText = $"已为 {count} 个文件添加标签「{tag.Name}」";
    }

    private void TagEditorCreateTag()
    {
        if (string.IsNullOrWhiteSpace(TagEditorNewTagName) || _pendingTagPaths.Count == 0) return;

        var name = TagEditorNewTagName.Trim();
        var tag = _tagService.CreateTagIfNotExists(name, NewTagColor);
        if (tag == null) return;

        int count = _fileTagService.AddTagsBatch(_pendingTagPaths, new List<long> { tag.Id });
        _tagService.RecordTagUsage(tag.Id);
        _logService.Log("FileTag", "CreateAndAddTag", $"为 {count} 个文件添加新标签: {tag.Name}");

        IsTagEditorOpen = false;
        _pendingTagPaths.Clear();
        TagEditorNewTagName = "";
        RefreshAll();
        StatusText = $"已创建并添加标签「{tag.Name}」到 {count} 个文件";
    }

    public void CloseTagEditor()
    {
        IsTagEditorOpen = false;
        _pendingTagPaths.Clear();
    }

    private void RemoveTagFromFile(TagViewModel? tag)
    {
        if (tag == null || SelectedFile == null) return;
        _fileTagService.RemoveTag(SelectedFile.Path, tag.Id);
        _logService.Log("FileTag", "RemoveTag", $"移除标签 {tag.Name} from {SelectedFile.Name}");
        RefreshAll();
        StatusText = $"已移除标签「{tag.Name}」";
    }

    private void ClearSelectedFileTags()
    {
        if (SelectedFile == null) return;
        var result = MessageBox.Show(
            $"确定清除「{SelectedFile.Name}」的所有标签吗？",
            "清除标签", MessageBoxButton.YesNo, MessageBoxImage.Question);
        if (result == MessageBoxResult.Yes)
        {
            _fileTagService.ClearTags(SelectedFile.Path);
            _logService.Log("FileTag", "ClearTags", $"清除 {SelectedFile.Name} 的所有标签");
            RefreshAll();
            StatusText = $"已清除「{SelectedFile.Name}」的所有标签";
        }
    }

    private void OpenSelectedFile()
    {
        if (SelectedFile == null) return;
        try
        {
            System.Diagnostics.Process.Start(new System.Diagnostics.ProcessStartInfo
            {
                FileName = SelectedFile.Path,
                UseShellExecute = true
            });
        }
        catch (Exception ex)
        {
            StatusText = $"无法打开: {ex.Message}";
        }
    }

    private void OpenSelectedFileLocation()
    {
        if (SelectedFile == null) return;
        try
        {
            var dir = SelectedFile.IsDirectory ? SelectedFile.Path : System.IO.Path.GetDirectoryName(SelectedFile.Path);
            if (dir != null)
                System.Diagnostics.Process.Start("explorer.exe", $"/select,\"{SelectedFile.Path}\"");
        }
        catch (Exception ex)
        {
            StatusText = $"无法打开位置: {ex.Message}";
        }
    }

    private void BackupData()
    {
        var dlg = new Microsoft.Win32.SaveFileDialog
        {
            Title = "选择备份文件保存位置",
            Filter = "标签数据库|*.db",
            FileName = $"TagFlow_Backup_{DateTime.Now:yyyyMMdd_HHmmss}.db"
        };

        if (dlg.ShowDialog() == true)
        {
            try
            {
                var path = _backupService.Backup(dlg.FileName);
                _logService.Log("Backup", "ManualBackup", $"备份到: {path}");
                StatusText = $"备份已保存到: {path}";
                MessageBox.Show($"备份成功！\n{path}", "备份完成", MessageBoxButton.OK, MessageBoxImage.Information);
            }
            catch (Exception ex)
            {
                StatusText = $"备份失败: {ex.Message}";
            }
        }
    }

    private void RestoreData()
    {
        var dlg = new Microsoft.Win32.OpenFileDialog
        {
            Title = "选择备份文件",
            Filter = "标签数据库|*.db"
        };

        if (dlg.ShowDialog() == true)
        {
            var result = MessageBox.Show(
                "恢复将覆盖当前所有标签数据，确定继续吗？",
                "恢复数据", MessageBoxButton.YesNo, MessageBoxImage.Warning);

            if (result == MessageBoxResult.Yes)
            {
                try
                {
                    _backupService.Restore(dlg.FileName);
                    _logService.Log("Backup", "Restore", $"从 {dlg.FileName} 恢复");
                    RefreshAll();
                    StatusText = "数据已恢复";
                    MessageBox.Show("数据恢复成功！", "恢复完成", MessageBoxButton.OK, MessageBoxImage.Information);
                }
                catch (Exception ex)
                {
                    StatusText = $"恢复失败: {ex.Message}";
                }
            }
        }
    }

    private void ExportData()
    {
        var dlg = new Microsoft.Win32.SaveFileDialog
        {
            Title = "导出数据",
            Filter = "文本文件|*.txt",
            FileName = $"TagFlow_Export_{DateTime.Now:yyyyMMdd_HHmmss}.txt"
        };

        if (dlg.ShowDialog() == true)
        {
            try
            {
                var path = _backupService.ExportToTxt(dlg.FileName);
                _logService.Log("Export", "Txt", $"导出到: {path}");
                StatusText = $"数据已导出到: {path}";
                MessageBox.Show($"导出成功！\n{path}", "导出完成", MessageBoxButton.OK, MessageBoxImage.Information);
            }
            catch (Exception ex)
            {
                StatusText = $"导出失败: {ex.Message}";
            }
        }
    }

    private void ValidateFiles()
    {
        StatusText = "正在校验文件...";
        _ = Task.Run(() =>
        {
            int missing = _fileTagService.ValidateFiles();
            Application.Current.Dispatcher.Invoke(() =>
            {
                RefreshAll();
                StatusText = missing > 0
                    ? $"校验完成，{missing} 个文件路径已失效"
                    : "校验完成，所有文件正常";
            });
        });
    }

    private void OpenSettings()
    {
        var dlg = new SettingsWindow { Owner = System.Windows.Application.Current.MainWindow };
        dlg.ShowDialog();
    }

    /// <summary>刷新文件列表：从磁盘重读元数据并扫描已跟踪目录发现新文件。</summary>
    private void RefreshFilesList()
    {
        _fileViewRequested = true;
        StatusText = "正在刷新文件列表…";
        Task.Run(() =>
        {
            try
            {
                int updated = _fileTagService.RefreshMetadataFromDisk();
                int added = _fileTagService.ScanTrackedDirectories();
                Application.Current.Dispatcher.Invoke(() =>
                {
                    RefreshAll();
                    StatusText = $"已刷新：更新 {updated} 项元数据，发现 {added} 个新文件";
                });
            }
            catch (Exception ex)
            {
                Application.Current.Dispatcher.Invoke(() =>
                {
                    StatusText = "刷新失败：" + ex.Message;
                });
            }
        });
    }

    #endregion

    #region INotifyPropertyChanged

    public event PropertyChangedEventHandler? PropertyChanged;
    protected void OnPropertyChanged([CallerMemberName] string? name = null)
        => PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(name));

    #endregion
}

public class TagViewModel
{
    public long Id { get; set; }
    public string Name { get; set; } = "";
    public string Color { get; set; } = "#4F8EF7";
    public string Remark { get; set; } = "";
    public long? GroupId { get; set; }
    public long? ParentId { get; set; }
    public bool IsFavorite { get; set; }
    public int UseCount { get; set; }
    public int BindingCount { get; set; }
    public string? LastUsedAt { get; set; }

    public string DisplayText => string.IsNullOrEmpty(LastUsedAt)
        ? Name
        : $"{Name} (使用 {UseCount} 次)";

    public TagViewModel() { }

    public TagViewModel(Tag tag)
    {
        Id = tag.Id;
        Name = tag.Name;
        Color = tag.Color;
        Remark = tag.Remark;
        GroupId = tag.GroupId;
        ParentId = tag.ParentId;
        IsFavorite = tag.IsFavorite;
        UseCount = (int)tag.UseCount;
        BindingCount = tag.BindingCount;
        LastUsedAt = tag.LastUsedAt;
    }
}

public class FileEntryViewModel
{
    public long Id { get; set; }
    public string Path { get; set; } = "";
    public string Name { get; set; } = "";
    public string Extension { get; set; } = "";
    public bool IsDirectory { get; set; }
    public long Size { get; set; }
    public string? ModifiedAt { get; set; }
    public List<TagViewModel> Tags { get; set; } = new();

    private static readonly Dictionary<string, string> TypeMap = new(StringComparer.OrdinalIgnoreCase)
    {
        {".txt","文本文档"}, {".log","日志文件"}, {".md","Markdown 文档"},
        {".doc","Word 文档"}, {".docx","Word 文档"}, {".xls","Excel 表格"}, {".xlsx","Excel 表格"},
        {".ppt","PPT 演示"}, {".pptx","PPT 演示"}, {".pdf","PDF 文档"},
        {".png","图片"}, {".jpg","图片"}, {".jpeg","图片"}, {".gif","图片"}, {".bmp","图片"}, {".webp","图片"},
        {".mp3","音频"}, {".wav","音频"}, {".flac","音频"},
        {".mp4","视频"}, {".mkv","视频"}, {".avi","视频"}, {".mov","视频"},
        {".zip","压缩包"}, {".rar","压缩包"}, {".7z","压缩包"},
        {".cs","C# 源码"}, {".py","Python 源码"}, {".js","JavaScript"}, {".ts","TypeScript"},
        {".json","JSON 数据"}, {".xml","XML 数据"}, {".html","网页"}, {".css","样式表"},
        {".exe","程序"}, {".dll","程序库"}, {".lnk","快捷方式"}, {".ini","配置文件"}
    };

    public string SizeDisplay => IsDirectory ? "文件夹" : FormatSize(Size);
    public string TypeDisplay => IsDirectory ? "[文件夹]" : Extension;
    public string Directory => string.IsNullOrEmpty(Path) ? "" : System.IO.Path.GetDirectoryName(Path) ?? "";
    public string TypeDescription => IsDirectory
        ? "文件夹"
        : (TypeMap.TryGetValue(Extension, out var d) ? d : (string.IsNullOrEmpty(Extension) ? "文件" : Extension.TrimStart('.').ToUpper() + " 文件"));
    public string ModifiedDisplay
    {
        get
        {
            if (string.IsNullOrEmpty(ModifiedAt)) return "";
            if (DateTime.TryParse(ModifiedAt, out var dt))
                return dt.ToString("yyyy-MM-dd HH:mm");
            return ModifiedAt;
        }
    }

    public FileEntryViewModel() { }

    public FileEntryViewModel(FileEntry entry)
    {
        Id = entry.Id;
        Path = entry.Path;
        Name = NormalizeName(entry.Name, entry.Path);
        Extension = entry.Extension;
        IsDirectory = entry.IsDirectory;
        Size = entry.Size;
        ModifiedAt = entry.ModifiedAt;
    }

    /// <summary>
    /// 保证显示用的文件名有效：当数据层 Name 为空或异常（如误存类型全名）时，
    /// 回退到从 Path 提取的文件名，避免出现“TagFlow.App...FileEntryViewModel”这类文本。
    /// </summary>
    private static string NormalizeName(string name, string path)
    {
        if (!string.IsNullOrWhiteSpace(name) && name.IndexOf("ViewModel", StringComparison.OrdinalIgnoreCase) < 0)
            return name;
        if (!string.IsNullOrWhiteSpace(path))
            return System.IO.Path.GetFileName(path);
        return name ?? "";
    }

    public override string ToString() => string.IsNullOrWhiteSpace(Name) ? Path : Name;

    private static string FormatSize(long size)
    {
        if (size == 0) return "";
        string[] units = { "B", "KB", "MB", "GB", "TB" };
        int i = 0;
        double d = size;
        while (d >= 1024 && i < units.Length - 1) { d /= 1024; i++; }
        return $"{d:F1} {units[i]}";
    }
}

/// <summary>目录树节点，按文件夹层级组织，用于右侧文件夹树导航。支持延迟加载子目录。</summary>
public class FolderNode
{
    public const string PlaceholderName = "…";

    public string Name { get; set; } = "";
    public string FullPath { get; set; } = "";
    public bool IsDrive { get; set; }
    public bool IsAllFiles { get; set; }
    public bool IsPlaceholder => string.Equals(Name, PlaceholderName, StringComparison.Ordinal);
    public ObservableCollection<FolderNode> Children { get; } = new();

    private bool _childrenLoaded;

    /// <summary>首次展开时枚举直接子目录（延迟加载，避免一次性扫描整个文件系统）。</summary>
    public void LoadChildrenIfNeeded()
    {
        if (_childrenLoaded) return;
        _childrenLoaded = true;
        Children.Clear(); // 移除占位节点
        if (IsAllFiles || string.IsNullOrEmpty(FullPath)) return;
        try
        {
            foreach (var dir in System.IO.Directory.EnumerateDirectories(FullPath))
            {
                try
                {
                    var di = new System.IO.DirectoryInfo(dir);
                    if ((di.Attributes & System.IO.FileAttributes.Hidden) != 0) continue;
                    if ((di.Attributes & System.IO.FileAttributes.System) != 0) continue;
                    var child = new FolderNode { Name = di.Name, FullPath = di.FullName };
                    // 为子节点也添加占位，使其可继续展开 —— 支持无限层级下钻
                    child.Children.Add(new FolderNode { Name = FolderNode.PlaceholderName, FullPath = child.FullPath });
                    Children.Add(child);
                }
                catch { /* 无权限等，跳过该目录 */ }
            }
        }
        catch { /* 根目录无权限，忽略 */ }
    }
}

public class RelayCommand : ICommand
{
    private readonly Action _execute;
    private readonly Func<bool>? _canExecute;

    public RelayCommand(Action execute, Func<bool>? canExecute = null)
    {
        _execute = execute;
        _canExecute = canExecute;
    }

    public event EventHandler? CanExecuteChanged
    {
        add => CommandManager.RequerySuggested += value;
        remove => CommandManager.RequerySuggested -= value;
    }

    public bool CanExecute(object? parameter) => _canExecute?.Invoke() ?? true;
    public void Execute(object? parameter) => _execute();
}

public class RelayCommand<T> : ICommand
{
    private readonly Action<T?> _execute;
    private readonly Func<T?, bool>? _canExecute;

    public RelayCommand(Action<T?> execute, Func<T?, bool>? canExecute = null)
    {
        _execute = execute;
        _canExecute = canExecute;
    }

    public event EventHandler? CanExecuteChanged
    {
        add => CommandManager.RequerySuggested += value;
        remove => CommandManager.RequerySuggested -= value;
    }

    public bool CanExecute(object? parameter) => _canExecute?.Invoke((T?)parameter) ?? true;
    public void Execute(object? parameter) => _execute((T?)parameter);
}
