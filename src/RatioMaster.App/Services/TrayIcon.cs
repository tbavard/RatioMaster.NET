using System.Runtime.InteropServices;

namespace RatioMaster.Services;

/// <summary>A notification area icon with a small context menu, attached to a window through subclassing.</summary>
public sealed partial class TrayIcon : IDisposable
{
    private const uint CallbackMessage = 0x8001;
    private const uint WmLButtonUp = 0x0202;
    private const uint WmLButtonDoubleClick = 0x0203;
    private const uint WmRButtonUp = 0x0205;
    private const uint WmNull = 0;
    private const uint NifMessage = 0x1;
    private const uint NifIcon = 0x2;
    private const uint NifTip = 0x4;
    private const uint NifInfo = 0x10;
    private const uint NiifInfo = 0x1;
    private const uint NiifWarning = 0x2;
    private const uint NinBalloonUserClick = 0x0405;
    private const uint NimAdd = 0;
    private const uint NimModify = 1;
    private const uint NimDelete = 2;
    private const uint MfString = 0;
    private const uint TpmRightButton = 0x2;
    private const uint TpmReturnCmd = 0x100;
    private const int OpenCommand = 1;
    private const int ExitCommand = 2;

    private readonly IntPtr _window;
    private readonly string _tooltip;
    private readonly SubclassProc _procedure;
    private readonly uint _taskbarCreated;
    private IntPtr _icon;
    private bool _visible;
    private bool _disposed;

    public TrayIcon(IntPtr window, string iconPath, string tooltip)
    {
        _window = window;
        _tooltip = tooltip;
        _procedure = WindowProcedure;
        _taskbarCreated = RegisterWindowMessage("TaskbarCreated");

        var size = GetSystemMetrics(49);
        _icon = LoadImage(IntPtr.Zero, iconPath, 1, size, size, 0x10);
        SetWindowSubclass(window, _procedure, (UIntPtr)1, UIntPtr.Zero);
    }

    public event Action? OpenRequested;

    public event Action? ExitRequested;

    public void Show()
    {
        if (_visible || _disposed)
        {
            return;
        }

        var data = CreateData();
        _visible = ShellNotifyIcon(NimAdd, ref data);
    }

    /// <summary>Shows a Windows notification from the icon; nothing happens while the icon is hidden. A click opens the window.</summary>
    public bool Notify(string title, string text, bool warning)
    {
        if (!_visible || _disposed)
        {
            return false;
        }

        var data = CreateData();
        data.uFlags = NifInfo;
        data.szInfoTitle = title.Length > 63 ? title[..63] : title;
        data.szInfo = text.Length > 255 ? text[..255] : text;
        data.dwInfoFlags = warning ? NiifWarning : NiifInfo;
        return ShellNotifyIcon(NimModify, ref data);
    }

    public void Hide()
    {
        if (!_visible)
        {
            return;
        }

        var data = CreateData();
        ShellNotifyIcon(NimDelete, ref data);
        _visible = false;
    }

    public void Dispose()
    {
        if (_disposed)
        {
            return;
        }

        Hide();
        _disposed = true;
        RemoveWindowSubclass(_window, _procedure, (UIntPtr)1);
        if (_icon != IntPtr.Zero)
        {
            DestroyIcon(_icon);
            _icon = IntPtr.Zero;
        }
    }

    private NotifyIconData CreateData() => new()
    {
        cbSize = (uint)Marshal.SizeOf<NotifyIconData>(),
        hWnd = _window,
        uID = 1,
        uFlags = NifMessage | NifIcon | NifTip,
        uCallbackMessage = CallbackMessage,
        hIcon = _icon,
        szTip = _tooltip,
        szInfo = string.Empty,
        szInfoTitle = string.Empty,
    };

    private IntPtr WindowProcedure(IntPtr window, uint message, IntPtr wParam, IntPtr lParam, UIntPtr id, UIntPtr reference)
    {
        if (message == CallbackMessage)
        {
            switch ((uint)(lParam.ToInt64() & 0xFFFF))
            {
                case WmLButtonUp:
                case WmLButtonDoubleClick:
                case NinBalloonUserClick:
                    OpenRequested?.Invoke();
                    break;
                case WmRButtonUp:
                    ShowMenu();
                    break;
            }

            return IntPtr.Zero;
        }

        if (_taskbarCreated != 0 && message == _taskbarCreated && _visible)
        {
            _visible = false;
            Show();
        }

        return DefSubclassProc(window, message, wParam, lParam);
    }

    private void ShowMenu()
    {
        var menu = CreatePopupMenu();
        try
        {
            AppendMenu(menu, MfString, OpenCommand, "Open RatioMaster");
            AppendMenu(menu, MfString, ExitCommand, "Exit");

            GetCursorPos(out var point);
            SetForegroundWindow(_window);
            var command = TrackPopupMenu(menu, TpmReturnCmd | TpmRightButton, point.X, point.Y, 0, _window, IntPtr.Zero);
            PostMessage(_window, WmNull, IntPtr.Zero, IntPtr.Zero);

            if (command == OpenCommand)
            {
                OpenRequested?.Invoke();
            }
            else if (command == ExitCommand)
            {
                ExitRequested?.Invoke();
            }
        }
        finally
        {
            DestroyMenu(menu);
        }
    }

    private delegate IntPtr SubclassProc(IntPtr window, uint message, IntPtr wParam, IntPtr lParam, UIntPtr id, UIntPtr reference);

    [StructLayout(LayoutKind.Sequential, CharSet = CharSet.Unicode)]
    private struct NotifyIconData
    {
        public uint cbSize;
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
        public uint uTimeoutOrVersion;
        [MarshalAs(UnmanagedType.ByValTStr, SizeConst = 64)]
        public string szInfoTitle;
        public uint dwInfoFlags;
        public Guid guidItem;
        public IntPtr hBalloonIcon;
    }

    [StructLayout(LayoutKind.Sequential)]
    private struct Point
    {
        public int X;
        public int Y;
    }

    // Kept as DllImport: LibraryImport cannot marshal a structure holding fixed-size strings, or a delegate.
#pragma warning disable SYSLIB1054
    [DllImport("shell32.dll", EntryPoint = "Shell_NotifyIconW", CharSet = CharSet.Unicode)]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static extern bool ShellNotifyIcon(uint message, ref NotifyIconData data);

    [DllImport("comctl32.dll")]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static extern bool SetWindowSubclass(IntPtr window, SubclassProc procedure, UIntPtr id, UIntPtr reference);

    [DllImport("comctl32.dll")]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static extern bool RemoveWindowSubclass(IntPtr window, SubclassProc procedure, UIntPtr id);
#pragma warning restore SYSLIB1054

    [LibraryImport("comctl32.dll")]
    private static partial IntPtr DefSubclassProc(IntPtr window, uint message, IntPtr wParam, IntPtr lParam);

    [LibraryImport("user32.dll", EntryPoint = "RegisterWindowMessageW", StringMarshalling = StringMarshalling.Utf16)]
    private static partial uint RegisterWindowMessage(string name);

    [LibraryImport("user32.dll")]
    private static partial int GetSystemMetrics(int index);

    [LibraryImport("user32.dll", EntryPoint = "LoadImageW", StringMarshalling = StringMarshalling.Utf16)]
    private static partial IntPtr LoadImage(IntPtr instance, string name, uint type, int width, int height, uint flags);

    [LibraryImport("user32.dll")]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static partial bool DestroyIcon(IntPtr icon);

    [LibraryImport("user32.dll")]
    private static partial IntPtr CreatePopupMenu();

    [LibraryImport("user32.dll", EntryPoint = "AppendMenuW", StringMarshalling = StringMarshalling.Utf16)]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static partial bool AppendMenu(IntPtr menu, uint flags, nuint id, string text);

    [LibraryImport("user32.dll")]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static partial bool DestroyMenu(IntPtr menu);

    [LibraryImport("user32.dll")]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static partial bool GetCursorPos(out Point point);

    [LibraryImport("user32.dll")]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static partial bool SetForegroundWindow(IntPtr window);

    [LibraryImport("user32.dll")]
    private static partial int TrackPopupMenu(IntPtr menu, uint flags, int x, int y, int reserved, IntPtr window, IntPtr rect);

    [LibraryImport("user32.dll", EntryPoint = "PostMessageW")]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static partial bool PostMessage(IntPtr window, uint message, IntPtr wParam, IntPtr lParam);
}
