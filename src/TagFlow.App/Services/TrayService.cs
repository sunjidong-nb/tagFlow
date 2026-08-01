using System.Runtime.InteropServices;
using TagFlow.Core.Services;
using Microsoft.Extensions.DependencyInjection;

namespace TagFlow.App.Services;

public class TrayService : IDisposable
{
    private readonly IServiceProvider _services;
    private uint _taskbarRestartMessage;
    private bool _disposed;
    private IntPtr _iconHandle;

    // P/Invoke for Shell_NotifyIcon
    [DllImport("shell32.dll", CharSet = CharSet.Auto)]
    private static extern bool Shell_NotifyIcon(uint dwMessage, ref NOTIFYICONDATA lpData);

    [DllImport("user32.dll", CharSet = CharSet.Auto)]
    private static extern IntPtr LoadIcon(IntPtr hInstance, IntPtr lpIconName);

    [DllImport("user32.dll")]
    private static extern bool DestroyIcon(IntPtr hIcon);

    [DllImport("gdi32.dll")]
    private static extern IntPtr CreateSolidBrush(uint crColor);

    [DllImport("gdi32.dll")]
    private static extern IntPtr CreatePen(int fnPenStyle, int nWidth, uint crColor);

    [DllImport("gdi32.dll")]
    private static extern IntPtr CreateCompatibleDC(IntPtr hdc);

    [DllImport("gdi32.dll")]
    private static extern IntPtr CreateCompatibleBitmap(IntPtr hdc, int cx, int cy);

    [DllImport("gdi32.dll")]
    private static extern IntPtr SelectObject(IntPtr hdc, IntPtr h);

    [DllImport("gdi32.dll")]
    private static extern bool Rectangle(IntPtr hdc, int left, int top, int right, int bottom);

    [DllImport("gdi32.dll")]
    private static extern bool Ellipse(IntPtr hdc, int left, int top, int right, int bottom);

    [DllImport("gdi32.dll")]
    private static extern bool DeleteObject(IntPtr h);

    [DllImport("gdi32.dll")]
    private static extern bool DeleteDC(IntPtr hdc);

    [DllImport("gdi32.dll")]
    private static extern bool SetBkMode(IntPtr hdc, int mode);

    [DllImport("gdi32.dll")]
    private static extern IntPtr GetStockObject(int fnObject);

    [DllImport("user32.dll")]
    private static extern bool DrawIconEx(IntPtr hdc, int x, int y, IntPtr hIcon, int cx, int cy, uint istepIfAniCur, IntPtr hbrFlickerFreeDraw, uint diFlags);

    private const int NIM_ADD = 0;
    private const int NIM_MODIFY = 1;
    private const int NIM_DELETE = 2;
    private const int NIM_SETVERSION = 4;
    private const int NIF_MESSAGE = 1;
    private const int NIF_ICON = 2;
    private const int NIF_TIP = 4;
    private const int NIF_INFO = 0x10;
    private const int NIF_GUID = 0x20;
    private const int NIIF_INFO = 1;
    private const int NIIF_WARNING = 2;
    private const int NIIF_ERROR = 3;
    private const int NIN_BALLOONSHOW = 0x402;
    private const int NIN_BALLOONHIDE = 0x403;
    private const int NIN_BALLOONTIMEOUT = 0x404;
    private const int NIN_BALLOONUSERCLICK = 0x405;
    private const uint WM_APP = 0x8000;
    private const int WM_USER = 0x400;
    private const int WM_TRAYICON = WM_USER + 1;
    private const int WM_LBUTTONDBLCLK = 0x0203;
    private const int WM_RBUTTONUP = 0x0205;
    private const int WM_COMMAND = 0x111;
    private const int TPM_RIGHTBUTTON = 2;
    private const int TRANSPARENT = 1;
    private const int WHITE_BRUSH = 0;
    private const int DI_NORMAL = 0x0003;
    private const int IDI_APPLICATION = 32512;

    [StructLayout(LayoutKind.Sequential, CharSet = CharSet.Auto)]
    private struct NOTIFYICONDATA
    {
        public int cbSize;
        public IntPtr hWnd;
        public uint uID;
        public uint uFlags;
        public uint uCallbackMessage;
        public IntPtr hIcon;
        [MarshalAs(UnmanagedType.ByValTStr, SizeConst = 128)]
        public string szTip;
        public uint dwState;
        public uint dwStateMask;
        [MarshalAs(UnmanagedType.ByValTStr, SizeConst = 256)]
        public string szInfo;
        public uint uVersionOrTimeout;
        [MarshalAs(UnmanagedType.ByValTStr, SizeConst = 64)]
        public string szInfoTitle;
        public uint dwInfoFlags;
        public Guid guidItem;
        public IntPtr hBalloonIcon;
    }

    [DllImport("user32.dll")]
    private static extern IntPtr CreatePopupMenu();

    [DllImport("user32.dll")]
    private static extern bool AppendMenu(IntPtr hMenu, uint uFlags, uint uIDNewItem, string lpNewItem);

    [DllImport("user32.dll")]
    private static extern bool TrackPopupMenu(IntPtr hMenu, uint uFlags, int x, int y, int nReserved, IntPtr hWnd, IntPtr prcRect);

    [DllImport("user32.dll")]
    private static extern bool DestroyMenu(IntPtr hMenu);

    [DllImport("user32.dll")]
    private static extern bool GetCursorPos(out POINT lpPoint);

    [DllImport("user32.dll")]
    private static extern bool SetForegroundWindow(IntPtr hWnd);

    [StructLayout(LayoutKind.Sequential)]
    private struct POINT
    {
        public int X;
        public int Y;
    }

    private const uint MF_STRING = 0;
    private const uint MF_SEPARATOR = 0x800;
    private const uint TPM_RIGHTALIGN = 0x8;
    private const uint TPM_BOTTOMALIGN = 0x20;

    private const uint CMD_SHOW = 1001;
    private const uint CMD_BACKUP = 1002;
    private const uint CMD_EXIT = 1003;

    public TrayService(IServiceProvider services)
    {
        _services = services;
    }

    public void Initialize(IntPtr hwnd)
    {
        _taskbarRestartMessage = RegisterWindowMessage("TaskbarCreated");

        // Create a simple icon programmatically
        _iconHandle = CreateTrayIcon();

        var nid = new NOTIFYICONDATA
        {
            cbSize = Marshal.SizeOf<NOTIFYICONDATA>(),
            hWnd = hwnd,
            uID = 1,
            uFlags = NIF_MESSAGE | NIF_ICON | NIF_TIP,
            uCallbackMessage = (uint)WM_TRAYICON,
            hIcon = _iconHandle,
            szTip = "TagFlow - 文件标签管理"
        };

        Shell_NotifyIcon(NIM_ADD, ref nid);
    }

    // Method to handle window messages for tray icon callback
    public bool HandleMessage(IntPtr hwnd, int msg, IntPtr wParam, IntPtr lParam, ref bool handled)
    {
        if (msg == _taskbarRestartMessage)
        {
            // Re-create tray icon after explorer restart
            Initialize(hwnd);
            handled = true;
            return true;
        }

        if (msg == WM_TRAYICON)
        {
            uint lParamU = (uint)(long)lParam;
            if (lParamU == WM_LBUTTONDBLCLK)
            {
                ShowMainWindow();
                handled = true;
            }
            else if (lParamU == WM_RBUTTONUP)
            {
                ShowContextMenu(hwnd);
                handled = true;
            }
            return true;
        }

        if (msg == WM_COMMAND)
        {
            uint cmdId = (uint)(long)wParam & 0xFFFF;
            switch (cmdId)
            {
                case CMD_SHOW:
                    ShowMainWindow();
                    break;
                case CMD_BACKUP:
                    DoBackup();
                    break;
                case CMD_EXIT:
                    Dispose();
                    System.Windows.Application.Current.Shutdown();
                    break;
            }
            handled = true;
            return true;
        }

        return false;
    }

    private void ShowContextMenu(IntPtr hwnd)
    {
        GetCursorPos(out var pt);
        SetForegroundWindow(hwnd);

        var menu = CreatePopupMenu();
        AppendMenu(menu, MF_STRING, CMD_SHOW, "显示主窗口");
        AppendMenu(menu, MF_SEPARATOR, 0, "");
        AppendMenu(menu, MF_STRING, CMD_BACKUP, "立即备份");
        AppendMenu(menu, MF_SEPARATOR, 0, "");
        AppendMenu(menu, MF_STRING, CMD_EXIT, "退出");

        TrackPopupMenu(menu, TPM_RIGHTBUTTON | TPM_RIGHTALIGN | TPM_BOTTOMALIGN,
            pt.X, pt.Y, 0, hwnd, IntPtr.Zero);
        DestroyMenu(menu);
    }

    private void ShowMainWindow()
    {
        if (System.Windows.Application.Current is App app)
        {
            app.Dispatcher.Invoke(() => app.ShowMainWindow());
        }
    }

    private void DoBackup()
    {
        try
        {
            var backupService = _services.GetRequiredService<BackupService>();
            backupService.AutoBackup();
            ShowBalloonTip("备份完成", "标签数据已自动备份", NIIF_INFO);
        }
        catch { }
    }

    public void ShowBalloonTip(string title, string text, int iconType)
    {
        var nid = new NOTIFYICONDATA
        {
            cbSize = Marshal.SizeOf<NOTIFYICONDATA>(),
            hWnd = IntPtr.Zero, // Will be set by the window handle
            uID = 1,
            uFlags = NIF_INFO,
            szInfoTitle = title,
            szInfo = text,
            dwInfoFlags = (uint)iconType,
            uVersionOrTimeout = 3000
        };

        Shell_NotifyIcon(NIM_MODIFY, ref nid);
    }

    [DllImport("user32.dll", CharSet = CharSet.Auto)]
    private static extern uint RegisterWindowMessage(string lpString);

    private static IntPtr CreateTrayIcon()
    {
        // Create a simple 32x32 icon using GDI
        var hdcScreen = IntPtr.Zero;
        var hdc = CreateCompatibleDC(hdcScreen);
        var hBitmap = CreateCompatibleBitmap(hdcScreen, 32, 32);
        var hOldBitmap = SelectObject(hdc, hBitmap);

        // Fill background
        var hBrush = CreateSolidBrush(0x00F78E4F); // Blue #4F8EF7 in BGR
        Rectangle(hdc, 0, 0, 32, 32);
        DeleteObject(hBrush);

        // Draw white border
        var hPen = CreatePen(0, 2, 0x00FFFFFF);
        SelectObject(hdc, hPen);
        Rectangle(hdc, 4, 6, 28, 24);
        DeleteObject(hPen);

        SelectObject(hdc, hOldBitmap);

        // Create icon from bitmap
        var hIcon = CreateIconFromBitmap(hdc, hBitmap);
        DeleteDC(hdc);
        DeleteObject(hBitmap);

        return hIcon != IntPtr.Zero ? hIcon : LoadIcon(IntPtr.Zero, (IntPtr)IDI_APPLICATION);
    }

    [DllImport("user32.dll")]
    private static extern IntPtr CreateIconIndirect(ref ICONINFO piconinfo);

    [StructLayout(LayoutKind.Sequential)]
    private struct ICONINFO
    {
        public bool fIcon;
        public int xHotspot;
        public int yHotspot;
        public IntPtr hbmMask;
        public IntPtr hbmColor;
    }

    private static IntPtr CreateIconFromBitmap(IntPtr hdc, IntPtr hBitmap)
    {
        var ii = new ICONINFO
        {
            fIcon = true,
            xHotspot = 0,
            yHotspot = 0,
            hbmMask = hBitmap,
            hbmColor = hBitmap
        };
        return CreateIconIndirect(ref ii);
    }

    public void Dispose()
    {
        if (_disposed) return;
        _disposed = true;

        var nid = new NOTIFYICONDATA { cbSize = Marshal.SizeOf<NOTIFYICONDATA>(), uID = 1 };
        Shell_NotifyIcon(NIM_DELETE, ref nid);

        if (_iconHandle != IntPtr.Zero)
        {
            DestroyIcon(_iconHandle);
            _iconHandle = IntPtr.Zero;
        }
    }
}
