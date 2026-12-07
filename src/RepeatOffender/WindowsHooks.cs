using System.ComponentModel;
using System.Runtime.InteropServices;
using System.Text;
using Avalonia;
using RepeatOffender.Core;

namespace RepeatOffender;

// The Windows bits Avalonia doesn't cover: a hidden message-only window that hears about
// clipboard changes and global hotkeys, and a hook that says which window has the focus.
// Created on the UI thread, whose message loop delivers all of it.
internal sealed class WindowsHooks : IDisposable
{
    private const uint WmClipboardUpdate = 0x031D, WmHotkey = 0x0312;
    private const uint EventSystemForeground = 3, WineventOutOfContext = 0;
    private const uint ModNoRepeat = 0x4000;
    private static readonly IntPtr HwndMessage = new(-3);

    // Password managers mark secrets with these so clipboard tools leave them alone.
    public static readonly string[] PrivateFormats = ["ExcludeClipboardContentFromMonitorProcessing", "Clipboard Viewer Ignore"];
    public const string HistoryFormat = "CanIncludeInClipboardHistory";

    public event Action? ClipboardChanged;
    public event Action<int>? HotkeyPressed;
    public event Action<string>? ForegroundChanged;

    // Held so the GC can't collect the callbacks while Windows still calls them.
    private readonly WndProc _windowProc;
    private readonly WinEventProc _foregroundProc;
    private readonly IntPtr _window;
    private readonly IntPtr _foregroundHook;

    public WindowsHooks()
    {
        _windowProc = OnMessage;
        _foregroundProc = OnForeground;
        var instance = GetModuleHandle(null);
        var windowClass = new WndClassEx
        {
            Size = (uint)Marshal.SizeOf<WndClassEx>(),
            WndProc = Marshal.GetFunctionPointerForDelegate(_windowProc),
            Instance = instance,
            ClassName = "RepeatOffenderHooks"
        };
        RegisterClassEx(ref windowClass);
        _window = CreateWindowEx(0, "RepeatOffenderHooks", "", 0, 0, 0, 0, 0, HwndMessage, IntPtr.Zero, instance, IntPtr.Zero);
        if (_window == IntPtr.Zero) throw new Win32Exception();
        AddClipboardFormatListener(_window);
        _foregroundHook = SetWinEventHook(EventSystemForeground, EventSystemForeground, IntPtr.Zero, _foregroundProc, 0, 0, WineventOutOfContext);
    }

    // False when the gesture doesn't parse or another program already has it.
    public bool RegisterHotkey(int id, string? gesture)
    {
        UnregisterHotKey(_window, id);
        return Hotkey.TryParse(gesture, out var modifiers, out var key) && RegisterHotKey(_window, id, modifiers | ModNoRepeat, key);
    }

    public void UnregisterHotkey(int id) => UnregisterHotKey(_window, id);

    public bool ClipboardIsPrivate()
    {
        if (PrivateFormats.Any(f => IsClipboardFormatAvailable(RegisterClipboardFormat(f)))) return true;
        var history = RegisterClipboardFormat(HistoryFormat);
        if (!IsClipboardFormatAvailable(history)) return false;
        // A zero means "keep me out of clipboard history". If it can't be read, assume the worst.
        if (!OpenClipboard(_window)) return true;
        try
        {
            var data = GetClipboardData(history);
            var value = GlobalLock(data);
            if (value == IntPtr.Zero) return true;
            try { return Marshal.ReadInt32(value) == 0; }
            finally { GlobalUnlock(data); }
        }
        finally { CloseClipboard(); }
    }

    public static PixelPoint CursorPosition() => GetCursorPos(out var point) ? new PixelPoint(point.X, point.Y) : default;

    public static string ForegroundTitle() => WindowTitle(GetForegroundWindow());

    private IntPtr OnMessage(IntPtr window, uint message, IntPtr wParam, IntPtr lParam)
    {
        if (message == WmClipboardUpdate) ClipboardChanged?.Invoke();
        else if (message == WmHotkey) HotkeyPressed?.Invoke((int)wParam);
        return DefWindowProc(window, message, wParam, lParam);
    }

    private void OnForeground(IntPtr hook, uint eventType, IntPtr window, int objectId, int childId, uint thread, uint time) =>
        ForegroundChanged?.Invoke(WindowTitle(window));

    private static string WindowTitle(IntPtr window)
    {
        var title = new StringBuilder(256);
        GetWindowText(window, title, title.Capacity);
        return title.ToString();
    }

    public void Dispose()
    {
        UnhookWinEvent(_foregroundHook);
        RemoveClipboardFormatListener(_window);
        DestroyWindow(_window);
    }

    private delegate IntPtr WndProc(IntPtr window, uint message, IntPtr wParam, IntPtr lParam);
    private delegate void WinEventProc(IntPtr hook, uint eventType, IntPtr window, int objectId, int childId, uint thread, uint time);

    [StructLayout(LayoutKind.Sequential, CharSet = CharSet.Unicode)]
    private struct WndClassEx
    {
        public uint Size, Style;
        public IntPtr WndProc;
        public int ClassExtra, WindowExtra;
        public IntPtr Instance, Icon, Cursor, Background;
        public string? MenuName;
        public string ClassName;
        public IntPtr SmallIcon;
    }

    private struct Point { public int X, Y; }

    [DllImport("user32.dll", CharSet = CharSet.Unicode, EntryPoint = "RegisterClassExW")]
    private static extern ushort RegisterClassEx(ref WndClassEx windowClass);
    [DllImport("user32.dll", CharSet = CharSet.Unicode, EntryPoint = "CreateWindowExW", SetLastError = true)]
    private static extern IntPtr CreateWindowEx(uint exStyle, string className, string windowName, uint style,
        int x, int y, int width, int height, IntPtr parent, IntPtr menu, IntPtr instance, IntPtr param);
    [DllImport("user32.dll", EntryPoint = "DefWindowProcW")]
    private static extern IntPtr DefWindowProc(IntPtr window, uint message, IntPtr wParam, IntPtr lParam);
    [DllImport("user32.dll")]
    private static extern bool DestroyWindow(IntPtr window);
    [DllImport("kernel32.dll", CharSet = CharSet.Unicode, EntryPoint = "GetModuleHandleW")]
    private static extern IntPtr GetModuleHandle(string? module);
    [DllImport("user32.dll")]
    private static extern bool AddClipboardFormatListener(IntPtr window);
    [DllImport("user32.dll")]
    private static extern bool RemoveClipboardFormatListener(IntPtr window);
    [DllImport("user32.dll")]
    private static extern bool RegisterHotKey(IntPtr window, int id, uint modifiers, uint key);
    [DllImport("user32.dll")]
    private static extern bool UnregisterHotKey(IntPtr window, int id);
    [DllImport("user32.dll")]
    private static extern IntPtr SetWinEventHook(uint eventMin, uint eventMax, IntPtr module, WinEventProc callback, uint process, uint thread, uint flags);
    [DllImport("user32.dll")]
    private static extern bool UnhookWinEvent(IntPtr hook);
    [DllImport("user32.dll")]
    private static extern IntPtr GetForegroundWindow();
    [DllImport("user32.dll", CharSet = CharSet.Unicode, EntryPoint = "GetWindowTextW")]
    private static extern int GetWindowText(IntPtr window, StringBuilder text, int maxCount);
    [DllImport("user32.dll")]
    private static extern bool GetCursorPos(out Point point);
    [DllImport("user32.dll", CharSet = CharSet.Unicode, EntryPoint = "RegisterClipboardFormatW")]
    private static extern uint RegisterClipboardFormat(string name);
    [DllImport("user32.dll")]
    private static extern bool IsClipboardFormatAvailable(uint format);
    [DllImport("user32.dll")]
    private static extern bool OpenClipboard(IntPtr owner);
    [DllImport("user32.dll")]
    private static extern bool CloseClipboard();
    [DllImport("user32.dll")]
    private static extern IntPtr GetClipboardData(uint format);
    [DllImport("kernel32.dll")]
    private static extern IntPtr GlobalLock(IntPtr memory);
    [DllImport("kernel32.dll")]
    private static extern bool GlobalUnlock(IntPtr memory);
}
