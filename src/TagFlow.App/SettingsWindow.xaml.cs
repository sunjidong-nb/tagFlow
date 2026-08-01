using System.Windows;
using Microsoft.Extensions.DependencyInjection;
using TagFlow.Core.Services;

namespace TagFlow.App
{
    public partial class SettingsWindow : Window
    {
        private readonly ShellIntegrationService _shell;
        private readonly AppSettingService _settings;

        public SettingsWindow()
        {
            InitializeComponent();
            _shell = App.Services.GetRequiredService<ShellIntegrationService>();
            _settings = App.Services.GetRequiredService<AppSettingService>();
            Loaded += OnLoaded;
        }

        private void OnLoaded(object? sender, RoutedEventArgs e)
        {
            ChkShellMenu.IsChecked = _shell.IsInstalled();
            ChkAutoStart.IsChecked = _settings.GetBool("AutoStart", false);
        }

        private void Save_Click(object sender, RoutedEventArgs e)
        {
            // 右键菜单：根据勾选状态安装/卸载资源管理器集成
            bool wantShell = ChkShellMenu.IsChecked == true;
            if (wantShell != _shell.IsInstalled())
            {
                if (wantShell)
                {
                    if (!_shell.Install())
                        System.Windows.MessageBox.Show(
                            "安装右键菜单失败，请以管理员身份运行程序后重试。", "设置失败",
                            MessageBoxButton.OK, MessageBoxImage.Warning);
                }
                else
                {
                    _shell.Uninstall();
                }
            }
            _settings.SetBool("EnableShellMenu", wantShell);

            // 开机自动启动
            bool wantAuto = ChkAutoStart.IsChecked == true;
            bool haveAuto = _settings.GetBool("AutoStart", false);
            if (wantAuto != haveAuto)
            {
                if (wantAuto)
                {
                    if (!AddAutoStart())
                        System.Windows.MessageBox.Show(
                            "设置开机启动失败，请以管理员身份运行后重试。", "设置失败",
                            MessageBoxButton.OK, MessageBoxImage.Warning);
                }
                else
                {
                    RemoveAutoStart();
                }
            }
            _settings.SetBool("AutoStart", wantAuto);

            DialogResult = true;
            Close();
        }

        private void Cancel_Click(object sender, RoutedEventArgs e)
        {
            DialogResult = false;
            Close();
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

        private static void RemoveAutoStart()
        {
            try
            {
                using var key = Microsoft.Win32.Registry.CurrentUser.OpenSubKey(
                    @"SOFTWARE\Microsoft\Windows\CurrentVersion\Run", true);
                key?.DeleteValue("TagFlow", false);
            }
            catch { }
        }
    }
}
