using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using Microsoft.Extensions.DependencyInjection;
using TagFlow.App.Services;
using TagFlow.App.ViewModels;
using TagFlow.Core.Data;
using TagFlow.Core.Models;
using TagFlow.Core.Services;

namespace TagFlow.App;

public partial class MainWindow : Window
{
    private readonly MainViewModel _viewModel;
    private IntPtr _handle;

    public MainWindow()
    {
        var services = App.Services;
        _viewModel = new MainViewModel(
            services.GetRequiredService<TagService>(),
            services.GetRequiredService<FileTagService>(),
            services.GetRequiredService<BackupService>(),
            services.GetRequiredService<OperationLogService>(),
            services.GetRequiredService<AppSettingService>());

        DataContext = _viewModel;
        InitializeComponent();
        Loaded += OnLoaded;
    }

    private void OnLoaded(object sender, RoutedEventArgs e)
    {
        _viewModel.RefreshAll();

        // Get window handle for hotkey and tray
        _handle = new System.Windows.Interop.WindowInteropHelper(this).Handle;

        // Initialize hotkey
        var hotkeyService = App.Services.GetRequiredService<HotkeyService>();
        hotkeyService.Initialize(_handle);

        // Initialize tray icon
        var trayService = App.Services.GetRequiredService<TrayService>();
        trayService.Initialize(_handle);

        // Hook WndProc for tray messages
        var source = System.Windows.Interop.HwndSource.FromHwnd(_handle);
        source?.AddHook(WndProcHook);
    }

    private IntPtr WndProcHook(IntPtr hwnd, int msg, IntPtr wParam, IntPtr lParam, ref bool handled)
    {
        var trayService = App.Services.GetRequiredService<TrayService>();
        trayService.HandleMessage(hwnd, msg, wParam, lParam, ref handled);
        return IntPtr.Zero;
    }

    public void ShowTagEditorForFiles(List<string> paths)
    {
        _viewModel.ShowTagEditorForFiles(paths);
    }

    #region Event Handlers

    private void TagItem_Click(object sender, MouseButtonEventArgs e)
    {
        if (sender is FrameworkElement element && element.DataContext is TagViewModel tag)
        {
            _viewModel.SelectedTag = tag;
        }
    }

    private void FileList_SelectionChanged(object sender, SelectionChangedEventArgs e)
    {
        if (sender is System.Windows.Controls.ListView lv)
            _viewModel.SelectedFile = lv.SelectedItem as FileEntryViewModel;
    }

    private void FileList_DoubleClick(object sender, MouseButtonEventArgs e)
    {
        var item = _viewModel.SelectedFile;
        if (item == null) return;
        if (item.IsDirectory)
            NavigateIntoFolder(item.Path); // 双击文件夹：右侧下钻 + 左侧树联动
        else
            _viewModel.OpenFileCommand.Execute(null);
    }

    /// <summary>进入指定文件夹：右侧列表加载该目录内容，并联动展开/选中左侧树。</summary>
    private void NavigateIntoFolder(string folderPath)
    {
        var chain = _viewModel.EnsureFolderChain(folderPath);
        if (chain == null || chain.Count == 0) return;
        _viewModel.SelectedFolder = chain[chain.Count - 1]; // 触发 OnFolderSelected 刷新右侧列表
        SyncTreeToChain(chain);
    }

    /// <summary>沿节点链逐级展开 TreeView 并最终选中目标节点。</summary>
    private void SyncTreeToChain(IReadOnlyList<FolderNode> chain)
    {
        ItemsControl current = FolderTree;
        TreeViewItem? last = null;
        foreach (var node in chain)
        {
            var container = current.ItemContainerGenerator.ContainerFromItem(node) as TreeViewItem;
            if (container == null)
            {
                current.UpdateLayout();
                container = current.ItemContainerGenerator.ContainerFromItem(node) as TreeViewItem;
            }
            if (container == null) return;
            container.IsExpanded = true;
            container.UpdateLayout();
            last = container;
            current = container;
        }
        if (last != null)
        {
            last.IsSelected = true;
            last.BringIntoView();
        }
    }

    private void FolderTree_SelectedItemChanged(object sender, RoutedPropertyChangedEventArgs<object> e)
    {
        if (e.NewValue is FolderNode node)
            _viewModel.SelectedFolder = node;
    }

    private void FolderTree_Expanded(object sender, RoutedEventArgs e)
    {
        if (e.OriginalSource is TreeViewItem tvi && tvi.DataContext is FolderNode node)
            node.LoadChildrenIfNeeded();
    }

    private void TagEditorSearch_TextChanged(object sender, TextChangedEventArgs e)
    {
        if (sender is System.Windows.Controls.TextBox tb)
            _viewModel.UpdateTagSuggestions(tb.Text);
    }

    private void TagEditorTag_Click(object sender, MouseButtonEventArgs e)
    {
        if (sender is FrameworkElement element && element.DataContext is TagViewModel tag)
            _viewModel.TagEditorAddTagCommand.Execute(tag);
    }

    private void TagEditorNewTag_KeyDown(object sender, KeyEventArgs e)
    {
        if (e.Key == Key.Enter)
        {
            e.Handled = true;
            _viewModel.TagEditorCreateTagCommand.Execute(null);
        }
    }

    private void CloseTagEditor_Click(object sender, RoutedEventArgs e)
    {
        _viewModel.CloseTagEditor();
    }

    private void Favorite_Click(object sender, RoutedEventArgs e)
    {
        if (sender is MenuItem mi && mi.DataContext is TagViewModel tag)
            _viewModel.ToggleFavoriteCommand.Execute(tag);
    }

    private void Unfavorite_Click(object sender, RoutedEventArgs e)
    {
        if (sender is MenuItem mi && mi.DataContext is TagViewModel tag)
            _viewModel.ToggleFavoriteCommand.Execute(tag);
    }

    private void RenameTag_Click(object sender, RoutedEventArgs e)
    {
        if (sender is MenuItem mi && mi.DataContext is TagViewModel tag)
        {
            var dialog = new RenameTagDialog(tag.Name);
            dialog.Owner = this;
            if (dialog.ShowDialog() == true && !string.IsNullOrWhiteSpace(dialog.NewName) && dialog.NewName != tag.Name)
            {
                var tagService = App.Services.GetRequiredService<TagService>();
                tagService.RenameTag(tag.Id, dialog.NewName);
                _viewModel.RefreshAll();
            }
        }
    }

    private void ChangeColor_Click(object sender, RoutedEventArgs e)
    {
        if (sender is MenuItem mi && mi.DataContext is TagViewModel tag)
        {
            var current = TagColors.Palette.ToList().IndexOf(tag.Color);
            var next = TagColors.Palette[(current + 1) % TagColors.Palette.Length];
            var tagService = App.Services.GetRequiredService<TagService>();
            tagService.SetTagColor(tag.Id, next);
            _viewModel.RefreshAll();
        }
    }

    private void DeleteTag_Click(object sender, RoutedEventArgs e)
    {
        if (sender is MenuItem mi && mi.DataContext is TagViewModel tag)
            _viewModel.DeleteTagCommand.Execute(tag);
    }

    private void OnClosing(object? sender, System.ComponentModel.CancelEventArgs e)
    {
        // 点击关闭按钮直接退出程序，结束后台进程（OnExit 会释放托盘与互斥锁）
        e.Cancel = false;
        Application.Current.Shutdown();
    }

    // Menu bar handlers
    private void InstallShellMenu_Click(object sender, RoutedEventArgs e)
    {
        var shellService = App.Services.GetRequiredService<ShellIntegrationService>();
        if (shellService.IsInstalled())
        {
            if (System.Windows.MessageBox.Show(
                "当前已安装右键菜单，是否卸载？", "右键菜单集成",
                MessageBoxButton.YesNo, MessageBoxImage.Question) == MessageBoxResult.Yes)
            {
                shellService.Uninstall();
                System.Windows.MessageBox.Show("右键菜单已卸载。", "完成", MessageBoxButton.OK, MessageBoxImage.Information);
            }
        }
        else
        {
            if (shellService.Install())
                System.Windows.MessageBox.Show("右键菜单安装成功！\n您现在可以在文件/文件夹上右键进行标签管理。",
                    "安装完成", MessageBoxButton.OK, MessageBoxImage.Information);
            else
                System.Windows.MessageBox.Show("安装失败，请以管理员身份运行程序后重试。",
                    "安装失败", MessageBoxButton.OK, MessageBoxImage.Warning);
        }
    }

    private void ToggleAutoStart_Click(object sender, RoutedEventArgs e)
    {
        var settingService = App.Services.GetRequiredService<AppSettingService>();
        var isEnabled = settingService.GetBool("AutoStart", false);

        if (isEnabled)
        {
            RemoveAutoStart();
            settingService.SetBool("AutoStart", false);
            System.Windows.MessageBox.Show("已取消开机自动启动。", "开机启动");
        }
        else
        {
            if (AddAutoStart())
            {
                settingService.SetBool("AutoStart", true);
                System.Windows.MessageBox.Show("已启用开机自动启动。", "开机启动");
            }
            else
            {
                System.Windows.MessageBox.Show("设置开机启动失败，请以管理员身份运行后重试。", "设置失败",
                    MessageBoxButton.OK, MessageBoxImage.Warning);
            }
        }
    }

    private static bool AddAutoStart()
    {
        try
        {
            var exePath = System.Diagnostics.Process.GetCurrentProcess().MainModule?.FileName;
            if (exePath == null) return false;
            using var key = Microsoft.Win32.Registry.CurrentUser.OpenSubKey(
                @"SOFTWARE\Microsoft\Windows\CurrentVersion\Run", true);
            key?.SetValue("TagFlow", $"\"{exePath}\" hidetray");
            return true;
        }
        catch { return false; }
    }

    private static bool RemoveAutoStart()
    {
        try
        {
            using var key = Microsoft.Win32.Registry.CurrentUser.OpenSubKey(
                @"SOFTWARE\Microsoft\Windows\CurrentVersion\Run", true);
            key?.DeleteValue("TagFlow", false);
            return true;
        }
        catch { return false; }
    }

    private void About_Click(object sender, RoutedEventArgs e)
    {
        System.Windows.MessageBox.Show(
            "TagFlow v1.0.0\n\n文件文件夹标签管理桌⾯应用\n\n" +
            "快捷键: Ctrl+Shift+T 显示主窗口\n\n" +
            "点击左侧标签 -> 筛选文件\n" +
            "右键文件上的标签 -> 移除标签\n" +
            "双击文件 -> 打开",
            "关于 TagFlow", MessageBoxButton.OK, MessageBoxImage.Information);
    }

    private void FileTagChip_RightClick(object sender, MouseButtonEventArgs e)
    {
        if (sender is FrameworkElement element && element.Tag is TagViewModel tag)
        {
            e.Handled = true;
            // Find the parent file entry
            var fileEntry = FindParent<System.Windows.Controls.ListViewItem>(element)?.Content as FileEntryViewModel;
            if (fileEntry != null)
            {
                var result = System.Windows.MessageBox.Show(
                    $"确定从「{fileEntry.Name}」移除标签「{tag.Name}」吗？",
                    "移除标签", MessageBoxButton.YesNo, MessageBoxImage.Question);
                if (result == MessageBoxResult.Yes)
                {
                    _viewModel.SelectedFile = fileEntry;
                    _viewModel.RemoveTagFromFileCommand.Execute(tag);
                }
            }
        }
    }

    private static T? FindParent<T>(DependencyObject child) where T : DependencyObject
    {
        var parent = System.Windows.Media.VisualTreeHelper.GetParent(child);
        while (parent != null && parent is not T)
            parent = System.Windows.Media.VisualTreeHelper.GetParent(parent);
        return parent as T;
    }

    #endregion
}

/// <summary>Simple rename dialog</summary>
public class RenameTagDialog : Window
{
    public string NewName { get; private set; } = "";

    public RenameTagDialog(string currentName)
    {
        Title = "重命名标签";
        Width = 340;
        Height = 160;
        ResizeMode = ResizeMode.NoResize;
        WindowStartupLocation = WindowStartupLocation.CenterOwner;
        WindowStyle = WindowStyle.ToolWindow;

        var grid = new Grid { Margin = new Thickness(16) };
        grid.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
        grid.RowDefinitions.Add(new RowDefinition { Height = new GridLength(12) });
        grid.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });

        var label = new TextBlock
        {
            Text = "输入新标签名:",
            FontSize = 13,
            Margin = new Thickness(0, 0, 0, 4)
        };
        Grid.SetRow(label, 0);
        grid.Children.Add(label);

        var textBox = new System.Windows.Controls.TextBox
        {
            Text = currentName,
            FontSize = 13,
            Padding = new Thickness(8, 6, 8, 6),
            Margin = new Thickness(0, 0, 0, 8)
        };
        Grid.SetRow(textBox, 2);
        grid.Children.Add(textBox);

        var buttons = new StackPanel
        {
            Orientation = System.Windows.Controls.Orientation.Horizontal,
            HorizontalAlignment = System.Windows.HorizontalAlignment.Right,
            Margin = new Thickness(0, 8, 0, 0)
        };
        Grid.SetRow(buttons, 2);
        buttons.VerticalAlignment = VerticalAlignment.Bottom;

        var okBtn = new System.Windows.Controls.Button
        {
            Content = "确定",
            Width = 70,
            Height = 30,
            Margin = new Thickness(0, 0, 8, 0),
            IsDefault = true
        };
        okBtn.Click += (_, _) =>
        {
            NewName = textBox.Text.Trim();
            DialogResult = true;
        };
        buttons.Children.Add(okBtn);

        var cancelBtn = new System.Windows.Controls.Button { Content = "取消", Width = 70, Height = 30, IsCancel = true };
        cancelBtn.Click += (_, _) => DialogResult = false;
        buttons.Children.Add(cancelBtn);

        grid.Children.Add(buttons);
        Content = grid;

        Loaded += (_, _) =>
        {
            textBox.Focus();
            textBox.SelectAll();
        };
    }
}
