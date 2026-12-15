using System.ComponentModel;
using System.Diagnostics;

namespace RatioMaster.Services;

public static class FileOpener
{
    /// <summary>Opens a file with its associated program, falling back to Notepad when there is none.</summary>
    public static void Open(string path)
    {
        try
        {
            Process.Start(new ProcessStartInfo(path) { UseShellExecute = true });
        }
        catch (Win32Exception)
        {
            Process.Start(new ProcessStartInfo("notepad.exe", $"\"{path}\"") { UseShellExecute = true });
        }
    }
}
