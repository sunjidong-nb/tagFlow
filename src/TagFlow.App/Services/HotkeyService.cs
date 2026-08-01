using System.Runtime.InteropServices;
using System.Windows.Input;

namespace TagFlow.App.Services;

public class HotkeyService : IDisposable
{
    private const int WM_HOTKEY = 0x0312;
    private const int MOD_CONTROL = 0x0002;
    private const int MOD_SHIFT = 0x0004;
    private const int MOD_ALT = 0x0001;

    private readonly Dictionary<int, Action> _hotkeys = new();
    private int _currentId = 1;
    private IntPtr _hwnd;
    private bool _disposed;

    [DllImport("user32.dll")]
    private static extern bool RegisterHotKey(IntPtr hWnd, int id, uint fsModifiers, uint vk);

    [DllImport("user32.dll")]
    private static extern bool UnregisterHotKey(IntPtr hWnd, int id);

    public void Initialize(IntPtr hwnd)
    {
        _hwnd = hwnd;
        var source = System.Windows.Interop.HwndSource.FromHwnd(hwnd);
        source?.AddHook(WndProc);

        // Register default hotkey: Ctrl+Shift+T
        RegisterHotKey(KeyInterop.VirtualKeyFromKey(Key.T), MOD_CONTROL | MOD_SHIFT,
            () => System.Windows.Application.Current.Dispatcher.Invoke(() =>
            {
                if (System.Windows.Application.Current is App app)
                    app.ShowMainWindow();
            }));
    }

    public bool RegisterHotKey(int vk, uint modifiers, Action callback)
    {
        var id = _currentId++;
        if (RegisterHotKey(_hwnd, id, modifiers, (uint)vk))
        {
            _hotkeys[id] = callback;
            return true;
        }
        return false;
    }

    public void UnregisterHotKey(int id)
    {
        UnregisterHotKey(_hwnd, id);
        _hotkeys.Remove(id);
    }

    private IntPtr WndProc(IntPtr hwnd, int msg, IntPtr wParam, IntPtr lParam, ref bool handled)
    {
        if (msg == WM_HOTKEY)
        {
            var id = wParam.ToInt32();
            if (_hotkeys.TryGetValue(id, out var callback))
            {
                callback();
                handled = true;
            }
        }
        return IntPtr.Zero;
    }

    public void Dispose()
    {
        if (_disposed) return;
        _disposed = true;
        foreach (var id in _hotkeys.Keys)
            UnregisterHotKey(_hwnd, id);
        _hotkeys.Clear();
    }
}
