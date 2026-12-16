using System.Diagnostics;

namespace RatioMaster.Services;

/// <summary>What the new version needs to know to replace the old one.</summary>
public sealed record UpdateRequest(int ProcessId, string TargetDirectory);

/// <summary>
/// Replaces the installed application with a freshly downloaded copy. It runs from the new copy,
/// started with "--apply-update", after the old process has exited, so no file is locked.
/// </summary>
public static class UpdateApplier
{
    public const string Argument = "--apply-update";
    public const string ExecutableName = "RatioMaster.exe";
    public const string BackupSuffix = ".update-backup";

    public static string StagingRoot => Path.Combine(
        Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "RatioMaster", "update");

    public static string LogPath => Path.Combine(
        Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "RatioMaster", "update.log");

    public static ProcessStartInfo CreateStartInfo(string stagedDirectory, string targetDirectory, int processId)
    {
        var info = new ProcessStartInfo(Path.Combine(stagedDirectory, ExecutableName))
        {
            WorkingDirectory = stagedDirectory,
            UseShellExecute = false,
        };
        info.ArgumentList.Add(Argument);
        info.ArgumentList.Add("--pid");
        info.ArgumentList.Add(processId.ToString(System.Globalization.CultureInfo.InvariantCulture));
        info.ArgumentList.Add("--target");
        info.ArgumentList.Add(targetDirectory);
        return info;
    }

    /// <summary>Reads the command line of the process (first item: the executable path).</summary>
    public static bool TryParse(IReadOnlyList<string> arguments, out UpdateRequest? request)
    {
        request = null;
        if (!arguments.Skip(1).Contains(Argument, StringComparer.Ordinal))
        {
            return false;
        }

        string? Value(string name)
        {
            var index = arguments.ToList().IndexOf(name);
            return index >= 0 && index + 1 < arguments.Count ? arguments[index + 1] : null;
        }

        if (!int.TryParse(Value("--pid"), out var processId) || Value("--target") is not { Length: > 0 } target)
        {
            return false;
        }

        request = new UpdateRequest(processId, target);
        return true;
    }

    /// <summary>Only a copy unpacked in the staging folder may replace the installation.</summary>
    public static bool IsStagedCopy(string baseDirectory, string stagingRoot)
    {
        var root = Path.TrimEndingDirectorySeparator(Path.GetFullPath(stagingRoot)) + Path.DirectorySeparatorChar;
        return Path.GetFullPath(baseDirectory).StartsWith(root, StringComparison.OrdinalIgnoreCase);
    }

    /// <summary>Entry point of the "--apply-update" mode. Returns true when the command line asked for it.</summary>
    public static bool RunFromCommandLine(IReadOnlyList<string> arguments)
    {
        if (!TryParse(arguments, out var request) || request is null)
        {
            return false;
        }

        if (!IsStagedCopy(AppContext.BaseDirectory, StagingRoot))
        {
            Log("Ignored an update request: this copy does not run from the staging folder.");
            return false;
        }

        Log($"Applying the update from {AppContext.BaseDirectory} to {request.TargetDirectory}");
        Apply(AppContext.BaseDirectory, request.TargetDirectory, () => WaitForExit(request.ProcessId), StartApplication, Log);
        return true;
    }

    /// <summary>
    /// Swaps <paramref name="target"/> for a copy of <paramref name="source"/>. The previous version is kept
    /// next to it until the new one has started once. Returns false (after restoring the previous version) on failure.
    /// </summary>
    public static bool Apply(
        string source,
        string target,
        Func<bool> waitForExit,
        Action<string> start,
        Action<string> log,
        int attempts = 40,
        TimeSpan? retryDelay = null)
    {
        target = Path.TrimEndingDirectorySeparator(Path.GetFullPath(target));
        var backup = target + BackupSuffix;
        var targetExecutable = Path.Combine(target, ExecutableName);

        if (!waitForExit())
        {
            log("The application did not close in time. The update was not applied.");
            return false;
        }

        try
        {
            if (Directory.Exists(backup))
            {
                Directory.Delete(backup, recursive: true);
            }
        }
        catch (Exception ex) when (IsFileSystemError(ex))
        {
            log($"The previous backup could not be removed: {ex.Message}");
            start(targetExecutable);
            return false;
        }

        if (!Retry(() => Directory.Move(target, backup), attempts, retryDelay ?? TimeSpan.FromMilliseconds(500), log))
        {
            log("The installed folder could not be moved. The update was not applied.");
            start(targetExecutable);
            return false;
        }

        try
        {
            CopyDirectory(source, target);
            if (!File.Exists(targetExecutable))
            {
                throw new IOException($"{ExecutableName} is missing after the copy.");
            }
        }
        catch (Exception ex) when (IsFileSystemError(ex))
        {
            log($"The update failed: {ex.Message}. Restoring the previous version.");
            try
            {
                if (Directory.Exists(target))
                {
                    Directory.Delete(target, recursive: true);
                }

                Directory.Move(backup, target);
            }
            catch (Exception restore) when (IsFileSystemError(restore))
            {
                log($"The previous version could not be restored: {restore.Message}. It remains in {backup}.");
                return false;
            }

            start(targetExecutable);
            return false;
        }

        log("The update was applied.");
        start(targetExecutable);
        return true;
    }

    /// <summary>Removes the leftovers of an update once the new version runs.</summary>
    public static void CleanUp()
    {
        TryDelete(Path.TrimEndingDirectorySeparator(AppContext.BaseDirectory) + BackupSuffix);
        TryDelete(StagingRoot);
    }

    public static void Log(string message)
    {
        try
        {
            Directory.CreateDirectory(Path.GetDirectoryName(LogPath)!);
            File.AppendAllText(LogPath, $"{DateTime.Now:yyyy-MM-dd HH:mm:ss} {message}{Environment.NewLine}");
        }
        catch (Exception ex) when (IsFileSystemError(ex))
        {
        }
    }

    private static bool WaitForExit(int processId)
    {
        try
        {
            using var process = Process.GetProcessById(processId);
            return process.WaitForExit(TimeSpan.FromSeconds(90));
        }
        catch (ArgumentException)
        {
            return true;
        }
    }

    private static void StartApplication(string executable)
    {
        try
        {
            Process.Start(new ProcessStartInfo(executable)
            {
                WorkingDirectory = Path.GetDirectoryName(executable)!,
                UseShellExecute = false,
            });
        }
        catch (Exception ex) when (ex is System.ComponentModel.Win32Exception or InvalidOperationException)
        {
            Log($"The application could not be started: {ex.Message}");
        }
    }

    private static bool Retry(Action action, int attempts, TimeSpan delay, Action<string> log)
    {
        for (var attempt = 1; attempt <= attempts; attempt++)
        {
            try
            {
                action();
                return true;
            }
            catch (Exception ex) when (IsFileSystemError(ex))
            {
                if (attempt == attempts)
                {
                    log($"Giving up: {ex.Message}");
                    return false;
                }

                Thread.Sleep(delay);
            }
        }

        return false;
    }

    private static void CopyDirectory(string source, string destination)
    {
        Directory.CreateDirectory(destination);
        foreach (var file in Directory.GetFiles(source))
        {
            File.Copy(file, Path.Combine(destination, Path.GetFileName(file)), overwrite: true);
        }

        foreach (var directory in Directory.GetDirectories(source))
        {
            CopyDirectory(directory, Path.Combine(destination, Path.GetFileName(directory)));
        }
    }

    private static void TryDelete(string directory)
    {
        try
        {
            if (Directory.Exists(directory))
            {
                Directory.Delete(directory, recursive: true);
            }
        }
        catch (Exception ex) when (IsFileSystemError(ex))
        {
        }
    }

    private static bool IsFileSystemError(Exception ex) => ex is IOException or UnauthorizedAccessException;
}
