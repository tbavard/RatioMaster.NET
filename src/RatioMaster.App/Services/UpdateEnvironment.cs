namespace RatioMaster.Services;

/// <summary>Decides whether this copy of the application can replace itself.</summary>
public static class UpdateEnvironment
{
    private const int MaxFiles = 5000;

    public static string InstallDirectory => Path.TrimEndingDirectorySeparator(AppContext.BaseDirectory);

    /// <summary>Returns null when the installed folder can be updated in place, otherwise the reason it cannot.</summary>
    public static string? WhyCannotUpdate(string installDirectory)
    {
        var directory = Path.TrimEndingDirectorySeparator(Path.GetFullPath(installDirectory));
        if (IsDevelopmentFolder(directory))
        {
            return "This copy runs from a build folder.";
        }

        if (!File.Exists(Path.Combine(directory, UpdateApplier.ExecutableName)) || !File.Exists(Path.Combine(directory, "RatioMaster.dll")))
        {
            return "This folder does not look like a RatioMaster installation.";
        }

        var parent = Path.GetDirectoryName(directory);
        if (parent is null || !CanWrite(directory) || !CanWrite(parent))
        {
            return "RatioMaster is installed in a folder that needs administrator rights.";
        }

        if (Directory.EnumerateFiles(directory, "*", SearchOption.AllDirectories).Take(MaxFiles + 1).Count() > MaxFiles)
        {
            return "This folder contains many unrelated files.";
        }

        return null;
    }

    public static bool IsDevelopmentFolder(string directory)
    {
        var parts = directory.Split(Path.DirectorySeparatorChar, Path.AltDirectorySeparatorChar);
        for (var i = 0; i < parts.Length - 1; i++)
        {
            if (parts[i].Equals("bin", StringComparison.OrdinalIgnoreCase)
                && parts[i + 1] is var next
                && (next.Equals("Debug", StringComparison.OrdinalIgnoreCase) || next.Equals("Release", StringComparison.OrdinalIgnoreCase)
                    || next.Equals("x64", StringComparison.OrdinalIgnoreCase) || next.Equals("ARM64", StringComparison.OrdinalIgnoreCase)))
            {
                return true;
            }
        }

        return false;
    }

    public static bool CanWrite(string directory)
    {
        try
        {
            var probe = Path.Combine(directory, ".write-test-" + Guid.NewGuid().ToString("N"));
            File.WriteAllBytes(probe, []);
            File.Delete(probe);
            return true;
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            return false;
        }
    }
}
