using System.Runtime.InteropServices;

namespace RatioMaster.Services;

/// <summary>
/// Tells when Windows ends the session (log off, restart, shut down). The window does not get a Closing event then,
/// and the process is killed shortly after, so this is the last chance to save.
/// </summary>
public sealed partial class SessionEndWatcher : IDisposable
{
    private const uint QueryEndSession = 0x0011;
    private const uint EndSession = 0x0016;
    private static readonly UIntPtr SubclassId = 2;

    private readonly IntPtr _window;
    private readonly SubclassProc _procedure;
    private readonly Action _ending;
    private bool _disposed;

    public SessionEndWatcher(IntPtr window, Action ending)
    {
        _window = window;
        _ending = ending;
        _procedure = OnMessage;
        SetWindowSubclass(window, _procedure, SubclassId, UIntPtr.Zero);
    }

    public void Dispose()
    {
        if (!_disposed)
        {
            _disposed = true;
            RemoveWindowSubclass(_window, _procedure, SubclassId);
        }
    }

    private IntPtr OnMessage(IntPtr window, uint message, IntPtr wParam, IntPtr lParam, UIntPtr id, UIntPtr reference)
    {
        if (message == QueryEndSession || (message == EndSession && wParam != IntPtr.Zero))
        {
            try
            {
                _ending();
            }
            catch (Exception ex) when (ex is not OutOfMemoryException)
            {
                CrashLog.Write("session end", ex);
            }
        }

        return DefSubclassProc(window, message, wParam, lParam);
    }

    private delegate IntPtr SubclassProc(IntPtr window, uint message, IntPtr wParam, IntPtr lParam, UIntPtr id, UIntPtr reference);

    // Kept as DllImport: LibraryImport cannot marshal a delegate.
#pragma warning disable SYSLIB1054
    [DllImport("comctl32.dll")]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static extern bool SetWindowSubclass(IntPtr window, SubclassProc procedure, UIntPtr id, UIntPtr reference);

    [DllImport("comctl32.dll")]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static extern bool RemoveWindowSubclass(IntPtr window, SubclassProc procedure, UIntPtr id);
#pragma warning restore SYSLIB1054

    [LibraryImport("comctl32.dll")]
    private static partial IntPtr DefSubclassProc(IntPtr window, uint message, IntPtr wParam, IntPtr lParam);
}
