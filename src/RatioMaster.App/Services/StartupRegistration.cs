using Microsoft.Win32;

namespace RatioMaster.Services;

/// <summary>Starts RatioMaster when the user signs in, through the "Run" key of the current user (no administrator rights needed).</summary>
public static class StartupRegistration
{
    public const string MinimizedArgument = "--minimized";
    private const string RunKey = @"Software\Microsoft\Windows\CurrentVersion\Run";
    private const string ValueName = "RatioMaster";

    /// <summary>The command written in the registry: the executable the user sees (the launcher when there is one).</summary>
    public static string Command(string installDirectory) =>
        $"\"{Path.Combine(installDirectory, UpdateApplier.ExecutableName)}\" {MinimizedArgument}";

    /// <summary>Adds or removes the entry. Returns false when the registry could not be changed.</summary>
    public static bool Apply(bool enabled, string installDirectory)
    {
        try
        {
            using var key = Registry.CurrentUser.CreateSubKey(RunKey, writable: true);
            if (enabled)
            {
                key.SetValue(ValueName, Command(installDirectory), RegistryValueKind.String);
            }
            else if (key.GetValue(ValueName) is not null)
            {
                key.DeleteValue(ValueName, throwOnMissingValue: false);
            }

            return true;
        }
        catch (Exception ex) when (ex is UnauthorizedAccessException or System.Security.SecurityException or IOException)
        {
            return false;
        }
    }

    public static bool StartedMinimized(IReadOnlyList<string> arguments) =>
        arguments.Skip(1).Contains(MinimizedArgument, StringComparer.OrdinalIgnoreCase);
}
