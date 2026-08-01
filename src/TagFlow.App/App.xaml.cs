using System.Diagnostics;
using System.IO;
using System.IO.Pipes;
using System.Windows;
using System.Windows.Threading;
using Microsoft.Extensions.DependencyInjection;
using TagFlow.App.Services;
using TagFlow.Core.Data;
using TagFlow.Core.Services;

namespace TagFlow.App;

public partial class App : Application
{
    private IServiceProvider _services = null!;
    private Mutex? _singleInstanceMutex;
    private TrayService _trayService = null!;
    private const string AppMutexName = "TagFlow_SingleInstance_6A8F3B2C";

    private void OnStartup(object sender, StartupEventArgs e)
    {
        // Single instance check
        _singleInstanceMutex = new Mutex(true, AppMutexName, out bool isFirst);
        if (!isFirst)
        {
            var args = e.Args.Length > 0 ? string.Join("|", e.Args) : "show";
            SendToExistingInstance(args);
            Shutdown();
            return;
        }

        // Configure services
        var dbPath = System.IO.Path.Combine(
            Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),
            "TagFlow", "tagflow.db");

        var services = new ServiceCollection();
        ConfigureServices(services, dbPath);
        _services = services.BuildServiceProvider();

        // Initialize database
        _services.GetRequiredService<DatabaseService>().Initialize();

        // Set up tray icon (will be initialized when first window is loaded)
        _trayService = new TrayService(_services);

        // Handle unhandled exceptions
        DispatcherUnhandledException += (_, ex) =>
        {
            LogException(ex.Exception);
            ex.Handled = true;
        };
        AppDomain.CurrentDomain.UnhandledException += (_, ex) =>
        {
            LogException(ex.ExceptionObject as Exception ?? new Exception(ex.ExceptionObject?.ToString()));
        };

        // Start named pipe server for IPC
        _ = Task.Run(StartPipeServer);

        // Auto backup scheduler
        StartAutoBackupScheduler();

        // Process command line args
        ProcessCommandLine(e.Args);

        // Show main window
        if (e.Args.Length == 0 || (e.Args.Length == 1 && e.Args[0].ToLowerInvariant() == "show"))
        {
            ShowMainWindow();
        }
    }

    private void ConfigureServices(ServiceCollection services, string dbPath)
    {
        // Data layer
        var db = new DatabaseService(dbPath);
        services.AddSingleton(db);
        services.AddSingleton<TagRepository>();
        services.AddSingleton<TagGroupRepository>();
        services.AddSingleton<FileEntryRepository>();

        // Services
        services.AddSingleton<FileIdentityService>();
        services.AddSingleton<TagService>();
        services.AddSingleton<FileTagService>();
        services.AddSingleton<BackupService>(sp => new BackupService(db, dbPath));
        services.AddSingleton<OperationLogService>();
        services.AddSingleton<AppSettingService>();
        services.AddSingleton<ShellIntegrationService>();

        // UI Services
        services.AddSingleton<HotkeyService>();
    }

    public static IServiceProvider Services =>
        ((App)Current)._services;

    public void ShowMainWindow()
    {
        Dispatcher.Invoke(() =>
        {
            var window = new MainWindow();
            window.Show();
            window.Activate();
            if (window.WindowState == WindowState.Minimized)
                window.WindowState = WindowState.Normal;
        });
    }

    private void ProcessCommandLine(string[] args)
    {
        if (args.Length == 0) return;

        var cmd = args[0].ToLowerInvariant();
        var paths = args.Skip(1).Where(System.IO.File.Exists).ToList();

        switch (cmd)
        {
            case "show":
                ShowMainWindow();
                break;
            case "tag":
                Dispatcher.Invoke(() =>
                {
                    ShowMainWindow();
                    // The window will need to handle tag editor for these paths
                    // This is handled via a subsequent call pattern
                });
                break;
        }
    }

    private void StartPipeServer()
    {
        while (true)
        {
            try
            {
                using var server = new NamedPipeServerStream("TagFlow_IPC",
                    PipeDirection.In, 1, PipeTransmissionMode.Byte, PipeOptions.Asynchronous);
                server.WaitForConnection();

                using var reader = new StreamReader(server);
                var message = reader.ReadToEnd();
                Dispatcher.Invoke(() => HandleIpcMessage(message));
            }
            catch (Exception ex)
            {
                Debug.WriteLine($"Pipe server error: {ex.Message}");
            }
        }
    }

    private void HandleIpcMessage(string message)
    {
        var args = message.Split('|');
        ProcessCommandLine(args);
    }

    private static void SendToExistingInstance(string message)
    {
        try
        {
            using var client = new NamedPipeClientStream(".", "TagFlow_IPC", PipeDirection.Out);
            client.Connect(1000);
            using var writer = new StreamWriter(client) { AutoFlush = true };
            writer.Write(message);
        }
        catch { /* Existing instance not ready */ }
    }

    private void StartAutoBackupScheduler()
    {
        var settingService = _services.GetRequiredService<AppSettingService>();

        if (!settingService.GetBool("AutoBackupEnabled", false)) return;

        _ = Task.Run(async () =>
        {
            while (true)
            {
                await Task.Delay(TimeSpan.FromHours(1));
                var now = DateTime.Now;
                var lastBackup = settingService.Get("LastAutoBackup");
                var lastDate = lastBackup != null ? DateTime.Parse(lastBackup) : DateTime.MinValue;

                if (now.Date > lastDate.Date)
                {
                    try
                    {
                        var backupService = _services.GetRequiredService<BackupService>();
                        backupService.AutoBackup();
                        settingService.Set("LastAutoBackup", now.ToString("O"));

                        var logService = _services.GetRequiredService<OperationLogService>();
                        logService.Log("Backup", "AutoBackup", "自动备份完成");
                    }
                    catch { }
                }
            }
        });
    }

    private void LogException(Exception ex)
    {
        try
        {
            var logService = _services.GetService<OperationLogService>();
            logService?.Log("Error", "UnhandledException", ex.ToString(), false);
        }
        catch { }
    }

    private void OnExit(object sender, ExitEventArgs e)
    {
        _trayService?.Dispose();
        _singleInstanceMutex?.Dispose();
    }
}
