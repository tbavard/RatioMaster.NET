using System.ComponentModel;
using System.Diagnostics;
using System.Runtime.InteropServices;

namespace RatioMaster.Launcher;

/// <summary>
/// Starts the application kept in the "app" folder next to this file, so the installed folder shows a single
/// executable. The command line is passed on unchanged.
/// </summary>
public static partial class Program
{
    public const string AppFolderName = "app";
    public const string ExecutableName = "RatioMaster.exe";

    public static int Main(string[] args)
    {
        var folder = Path.Combine(AppContext.BaseDirectory, AppFolderName);
        var executable = Path.Combine(folder, ExecutableName);
        if (!File.Exists(executable))
        {
            Show($"{executable} is missing. Download RatioMaster again from its release page.");
            return 1;
        }

        var info = new ProcessStartInfo(executable)
        {
            WorkingDirectory = folder,
            UseShellExecute = false,
        };
        foreach (var argument in args)
        {
            info.ArgumentList.Add(argument);
        }

        try
        {
            Process.Start(info)?.Dispose();
            return 0;
        }
        catch (Exception ex) when (ex is Win32Exception or InvalidOperationException)
        {
            Show($"RatioMaster could not be started: {ex.Message}");
            return 1;
        }
    }

    private static void Show(string message) => MessageBox(IntPtr.Zero, message, "RatioMaster", 0x10);

    [LibraryImport("user32.dll", EntryPoint = "MessageBoxW", StringMarshalling = StringMarshalling.Utf16)]
    private static partial int MessageBox(IntPtr owner, string text, string caption, uint type);
}
