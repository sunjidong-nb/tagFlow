using Microsoft.Win32;

namespace TagFlow.Core.Services;

/// <summary>
/// Manages Windows Explorer right-click context menu integration.
/// Uses registry-based approach for simplicity and reliability.
/// </summary>
public class ShellIntegrationService
{
    private const string FileShellKey = @"*\shell\TagFlow";
    private const string DirectoryShellKey = @"Directory\shell\TagFlow";
    private const string DirectoryBgShellKey = @"Directory\Background\shell\TagFlow";

    /// <summary>Check if shell integration is installed</summary>
    public bool IsInstalled()
    {
        try
        {
            using var key = Registry.ClassesRoot.OpenSubKey(FileShellKey);
            return key != null;
        }
        catch { return false; }
    }

    /// <summary>Install shell integration (requires admin on some systems)</summary>
    public bool Install()
    {
        try
        {
            var exePath = Environment.ProcessPath ?? Path.Combine(
                AppDomain.CurrentDomain.BaseDirectory, "TagFlow.exe");

            InstallMenu(FileShellKey, exePath, "标签管理");
            InstallMenu(DirectoryShellKey, exePath, "标签管理");
            InstallMenu(DirectoryBgShellKey, exePath, "标签管理");

            return true;
        }
        catch (UnauthorizedAccessException)
        {
            // Requires admin - try HKCU instead
            return InstallCurrentUser();
        }
    }

    private bool InstallCurrentUser()
    {
        try
        {
            var exePath = Environment.ProcessPath ?? Path.Combine(
                AppDomain.CurrentDomain.BaseDirectory, "TagFlow.exe");

            InstallMenuHkcu(FileShellKey, exePath, "标签管理");
            InstallMenuHkcu(DirectoryShellKey, exePath, "标签管理");
            InstallMenuHkcu(DirectoryBgShellKey, exePath, "标签管理");

            return true;
        }
        catch { return false; }
    }

    private static void InstallMenu(string keyPath, string exePath, string menuText)
    {
        using var key = Registry.ClassesRoot.CreateSubKey(keyPath);
        key.SetValue(null, menuText);
        key.SetValue("Icon", $"\"{exePath}\",0");

        using var cmdKey = key.CreateSubKey("command");
        cmdKey.SetValue(null, $"\"{exePath}\" tag \"%1\"");
    }

    private static void InstallMenuHkcu(string keyPath, string exePath, string menuText)
    {
        using var key = Registry.CurrentUser.CreateSubKey(
            $@"Software\Classes\{keyPath}");
        key.SetValue(null, menuText);
        key.SetValue("Icon", $"\"{exePath}\",0");

        using var cmdKey = key.CreateSubKey("command");
        cmdKey.SetValue(null, $"\"{exePath}\" tag \"%1\"");
    }

    /// <summary>Uninstall shell integration</summary>
    public bool Uninstall()
    {
        try
        {
            Registry.ClassesRoot.DeleteSubKeyTree(FileShellKey + @"\command", false);
            Registry.ClassesRoot.DeleteSubKeyTree(FileShellKey, false);
            Registry.ClassesRoot.DeleteSubKeyTree(DirectoryShellKey + @"\command", false);
            Registry.ClassesRoot.DeleteSubKeyTree(DirectoryShellKey, false);
            Registry.ClassesRoot.DeleteSubKeyTree(DirectoryBgShellKey + @"\command", false);
            Registry.ClassesRoot.DeleteSubKeyTree(DirectoryBgShellKey, false);

            // Also try HKCU
            try
            {
                Registry.CurrentUser.DeleteSubKeyTree(
                    $@"Software\Classes\{FileShellKey}\command", false);
                Registry.CurrentUser.DeleteSubKeyTree(
                    $@"Software\Classes\{FileShellKey}", false);
                Registry.CurrentUser.DeleteSubKeyTree(
                    $@"Software\Classes\{DirectoryShellKey}\command", false);
                Registry.CurrentUser.DeleteSubKeyTree(
                    $@"Software\Classes\{DirectoryShellKey}", false);
                Registry.CurrentUser.DeleteSubKeyTree(
                    $@"Software\Classes\{DirectoryBgShellKey}\command", false);
                Registry.CurrentUser.DeleteSubKeyTree(
                    $@"Software\Classes\{DirectoryBgShellKey}", false);
            }
            catch { }

            return true;
        }
        catch { return false; }
    }
}
