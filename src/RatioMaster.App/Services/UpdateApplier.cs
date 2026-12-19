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

    private static readonly TimeSpan StartGrace = TimeSpan.FromSeconds(15);
    private static readonly TimeSpan StartTimeout = TimeSpan.FromSeconds(90);
    private static readonly string[] BinaryExtensions = [".dll", ".exe", ".pri", ".winmd", ".pdb", ".mui", ".xbf", ".json"];

    public static string StagingRoot => Path.Combine(
        Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "RatioMaster", "update");

    public static string LogPath => Path.Combine(
        Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "RatioMaster", "update.log");

    /// <summary>Written before the new version starts; the new version deletes it once its window is shown.</summary>
    public static string PendingMarkerPath => Path.Combine(
        Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "RatioMaster", "update-pending");

    /// <summary>Starts the binaries of the staged copy directly, without its launcher.</summary>
    public static ProcessStartInfo CreateStartInfo(string stagedDirectory, string targetDirectory, int processId)
    {
        var binaries = Path.Combine(stagedDirectory, UpdateEnvironment.AppFolderName);
        if (!File.Exists(Path.Combine(binaries, ExecutableName)))
        {
            binaries = stagedDirectory;
        }

        var info = new ProcessStartInfo(Path.Combine(binaries, ExecutableName))
        {
            WorkingDirectory = binaries,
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

        var target = Path.TrimEndingDirectorySeparator(Path.GetFullPath(request.TargetDirectory));
        if (UpdateEnvironment.WhyCannotUpdate(target) is { } reason)
        {
            Log($"Ignored an update request for {target}: {reason}");
            if (WaitForExit(request.ProcessId))
            {
                StartApplication(Path.Combine(target, ExecutableName));
            }

            return true;
        }

        // Behind a launcher, the whole package (launcher and "app" folder) replaces the installation.
        var source = UpdateEnvironment.PackageRoot(AppContext.BaseDirectory);
        Log($"Applying the update from {source} to {target}");
        WriteMarker();
        Apply(
            source,
            target,
            () => WaitForExit(request.ProcessId),
            StartApplication,
            Log,
            confirmStart: () => WaitForNewVersion(target));
        return true;
    }

    /// <summary>Called by every version once its window is shown: an installer waiting for it can end.</summary>
    public static void ConfirmStarted()
    {
        try
        {
            File.Delete(PendingMarkerPath);
        }
        catch (Exception ex) when (IsFileSystemError(ex))
        {
        }
    }

    /// <summary>
    /// Tells whether a file of the installed folder belongs to the application (it is replaced) or to the user
    /// (it stays). <paramref name="relativePath"/> is relative to the installed folder.
    /// </summary>
    public static bool IsApplicationFile(string relativePath, string source)
    {
        var separator = relativePath.IndexOfAny([Path.DirectorySeparatorChar, Path.AltDirectorySeparatorChar]);
        return relativePath.Equals(ExecutableName, StringComparison.OrdinalIgnoreCase)
            || (separator > 0 && relativePath[..separator].Equals(UpdateEnvironment.AppFolderName, StringComparison.OrdinalIgnoreCase))
            || File.Exists(Path.Combine(source, relativePath))
            || File.Exists(Path.Combine(source, UpdateEnvironment.AppFolderName, relativePath))
            || BinaryExtensions.Contains(Path.GetExtension(relativePath), StringComparer.OrdinalIgnoreCase);
    }

    /// <summary>
    /// Replaces the application files of <paramref name="target"/> with a copy of <paramref name="source"/>; the user's
    /// own files stay where they are. The previous version is kept next to it until the new one has started, and is put
    /// back when the copy fails or when <paramref name="confirmStart"/> says the new version did not start.
    /// </summary>
    public static bool Apply(
        string source,
        string target,
        Func<bool> waitForExit,
        Action<string> start,
        Action<string> log,
        int attempts = 40,
        TimeSpan? retryDelay = null,
        Func<bool>? confirmStart = null)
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

        // Files are moved one by one: the folder itself is often held open (OneDrive, Explorer, antivirus),
        // which makes renaming it fail while the files inside can still be moved.
        var moved = new List<(string Installed, string Saved)>();
        var delay = retryDelay ?? TimeSpan.FromMilliseconds(500);
        if (!MoveFiles(target, backup, relative => IsApplicationFile(relative, source), moved, attempts, delay, log))
        {
            log("The installed files could not be moved. The update was not applied.");
            if (MoveBack(target, moved, log))
            {
                TryDelete(backup);
            }

            start(targetExecutable);
            return false;
        }

        var copied = new List<string>();
        try
        {
            CopyDirectory(source, target, copied);
            VerifyCopy(source, target);
        }
        catch (Exception ex) when (IsFileSystemError(ex))
        {
            log($"The update failed: {ex.Message}. Restoring the previous version.");
            Restore(target, backup, copied, moved, start, log);
            return false;
        }

        log("The update was applied.");
        start(targetExecutable);
        if (confirmStart is not null && !confirmStart())
        {
            log("The new version did not start. Restoring the previous version.");
            Restore(target, backup, copied, moved, start, log);
            return false;
        }

        return true;
    }

    /// <summary>Removes the leftovers of an update once the new version runs.</summary>
    public static async Task CleanUpAsync()
    {
        TryDelete(UpdateEnvironment.InstallDirectory + BackupSuffix);

        // The installer may still run from the staging folder for a moment.
        await Task.Delay(TimeSpan.FromSeconds(10)).ConfigureAwait(false);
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

    private static void Restore(
        string target,
        string backup,
        List<string> copied,
        List<(string Installed, string Saved)> moved,
        Action<string> start,
        Action<string> log)
    {
        foreach (var file in copied)
        {
            try
            {
                File.Delete(file);
            }
            catch (Exception ex) when (IsFileSystemError(ex))
            {
                log($"Could not remove {file}: {ex.Message}");
            }
        }

        if (!MoveBack(target, moved, log))
        {
            log($"The previous version could not be fully restored. It remains in {backup}.");
            return;
        }

        TryDelete(backup);
        start(Path.Combine(target, ExecutableName));
    }

    /// <summary>An antivirus may remove a file as soon as it is written: every file of the package must be there, whole.</summary>
    private static void VerifyCopy(string source, string target)
    {
        foreach (var file in Directory.GetFiles(source, "*", SearchOption.AllDirectories))
        {
            var relative = Path.GetRelativePath(source, file);
            var copy = new FileInfo(Path.Combine(target, relative));
            if (!copy.Exists || copy.Length != new FileInfo(file).Length)
            {
                throw new IOException($"{relative} is missing after the copy.");
            }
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

    private static void WriteMarker()
    {
        try
        {
            Directory.CreateDirectory(Path.GetDirectoryName(PendingMarkerPath)!);
            File.WriteAllText(PendingMarkerPath, string.Empty);
        }
        catch (Exception ex) when (IsFileSystemError(ex))
        {
            Log($"The update marker could not be written: {ex.Message}");
        }
    }

    /// <summary>
    /// Waits for the new version to show its window. It failed when nothing runs from the installed folder after a
    /// grace period; a version that runs but is slow to show up is kept.
    /// </summary>
    private static bool WaitForNewVersion(string target)
    {
        if (!File.Exists(PendingMarkerPath))
        {
            return true;
        }

        var watch = Stopwatch.StartNew();
        while (watch.Elapsed < StartTimeout)
        {
            Thread.Sleep(500);
            if (!File.Exists(PendingMarkerPath))
            {
                return true;
            }

            if (watch.Elapsed > StartGrace && !IsRunningFrom(target))
            {
                ConfirmStarted();
                return false;
            }
        }

        ConfirmStarted();
        return IsRunningFrom(target);
    }

    /// <summary>The binaries count, not the launcher: it stays open while it shows that the application cannot start.</summary>
    private static bool IsRunningFrom(string directory)
    {
        var binaries = Path.Combine(directory, UpdateEnvironment.AppFolderName);
        var prefix = Path.TrimEndingDirectorySeparator(Directory.Exists(binaries) ? binaries : directory) + Path.DirectorySeparatorChar;
        foreach (var process in Process.GetProcessesByName(Path.GetFileNameWithoutExtension(ExecutableName)))
        {
            using (process)
            {
                try
                {
                    if (process.MainModule?.FileName is { } path && path.StartsWith(prefix, StringComparison.OrdinalIgnoreCase))
                    {
                        return true;
                    }
                }
                catch (Exception ex) when (ex is System.ComponentModel.Win32Exception or InvalidOperationException)
                {
                }
            }
        }

        return false;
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

    private static bool MoveFiles(
        string target,
        string backup,
        Func<string, bool> belongsToApplication,
        List<(string Installed, string Saved)> moved,
        int attempts,
        TimeSpan delay,
        Action<string> log)
    {
        try
        {
            Directory.CreateDirectory(backup);
            foreach (var file in Directory.GetFiles(target, "*", SearchOption.AllDirectories))
            {
                var relative = Path.GetRelativePath(target, file);
                if (!belongsToApplication(relative))
                {
                    continue;
                }

                var saved = Path.Combine(backup, relative);
                Directory.CreateDirectory(Path.GetDirectoryName(saved)!);
                if (!Retry(() => File.Move(file, saved), attempts, delay, log))
                {
                    return false;
                }

                moved.Add((file, saved));
            }
        }
        catch (Exception ex) when (IsFileSystemError(ex))
        {
            log($"Giving up: {ex.Message}");
            return false;
        }

        RemoveEmptyDirectories(target);
        return true;
    }

    private static bool MoveBack(string target, List<(string Installed, string Saved)> moved, Action<string> log)
    {
        var restored = true;
        foreach (var (installed, saved) in moved)
        {
            try
            {
                Directory.CreateDirectory(Path.GetDirectoryName(installed)!);
                File.Move(saved, installed, overwrite: true);
            }
            catch (Exception ex) when (IsFileSystemError(ex))
            {
                log($"Could not restore {installed}: {ex.Message}");
                restored = false;
            }
        }

        RemoveEmptyDirectories(target);
        return restored;
    }

    private static void RemoveEmptyDirectories(string root)
    {
        try
        {
            foreach (var directory in Directory.GetDirectories(root, "*", SearchOption.AllDirectories).OrderByDescending(d => d.Length))
            {
                if (!Directory.EnumerateFileSystemEntries(directory).Any())
                {
                    Directory.Delete(directory);
                }
            }
        }
        catch (Exception ex) when (IsFileSystemError(ex))
        {
        }
    }

    private static void CopyDirectory(string source, string destination, List<string> copied)
    {
        Directory.CreateDirectory(destination);
        foreach (var file in Directory.GetFiles(source))
        {
            var copy = Path.Combine(destination, Path.GetFileName(file));
            copied.Add(copy);
            File.Copy(file, copy, overwrite: true);
        }

        foreach (var directory in Directory.GetDirectories(source))
        {
            CopyDirectory(directory, Path.Combine(destination, Path.GetFileName(directory)), copied);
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
