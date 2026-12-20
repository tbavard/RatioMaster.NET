using RatioMaster.Services;

namespace RatioMaster.App.Tests;

public sealed class UpdateApplierTests : IDisposable
{
    private readonly TempDirectory _dir = new();

    public void Dispose() => _dir.Dispose();

    private string Folder(string name, params (string Path, string Content)[] files)
    {
        var folder = _dir.File(name);
        Directory.CreateDirectory(folder);
        foreach (var (path, content) in files)
        {
            var full = Path.Combine(folder, path);
            Directory.CreateDirectory(Path.GetDirectoryName(full)!);
            File.WriteAllText(full, content);
        }

        return folder;
    }

    private string InstalledApp() => Folder(
        "install",
        ("RatioMaster.exe", "old exe"),
        ("RatioMaster.dll", "old dll"),
        ("stale-library.dll", "removed in the new version"),
        ("Assets/Main.ico", "old icon"));

    private string NewApp() => Folder(
        "staged",
        ("RatioMaster.exe", "new exe"),
        ("RatioMaster.dll", "new dll"),
        ("Assets/Main.ico", "new icon"),
        ("Assets/Added.png", "new asset"));

    private static bool Apply(
        string source,
        string target,
        Func<bool> wait,
        List<string> started,
        List<string> log,
        int attempts = 3,
        Func<bool>? confirmStart = null) =>
        UpdateApplier.Apply(source, target, wait, started.Add, log.Add, attempts, TimeSpan.FromMilliseconds(5), confirmStart);

    private static string Package(TempDirectory dir, string name)
    {
        var folder = dir.File(name);
        foreach (var (path, content) in new[]
        {
            ("RatioMaster.exe", "launcher"),
            ("app/RatioMaster.exe", "new exe"),
            ("app/RatioMaster.dll", "new dll"),
            ("app/Assets/Main.ico", "new icon"),
        })
        {
            var full = Path.Combine(folder, path);
            Directory.CreateDirectory(Path.GetDirectoryName(full)!);
            File.WriteAllText(full, content);
        }

        return folder;
    }

    [Fact]
    public void The_files_of_the_user_stay_in_the_installed_folder()
    {
        var target = Folder(
            "install",
            ("RatioMaster.exe", "old exe"),
            ("RatioMaster.dll", "old dll"),
            ("stale-library.dll", "removed in the new version"),
            ("Assets/Main.ico", "old icon"),
            ("fr-FR/Microsoft.ui.xaml.dll.mui", "old resource"),
            ("my torrents/linux.torrent", "torrent of the user"),
            ("notes.txt", "notes of the user"));

        Assert.True(Apply(Package(_dir, "staged-package"), target, () => true, [], []));

        Assert.Equal("torrent of the user", File.ReadAllText(Path.Combine(target, "my torrents", "linux.torrent")));
        Assert.Equal("notes of the user", File.ReadAllText(Path.Combine(target, "notes.txt")));
        Assert.Equal("launcher", File.ReadAllText(Path.Combine(target, "RatioMaster.exe")));
        Assert.False(File.Exists(Path.Combine(target, "stale-library.dll")));
        Assert.False(Directory.Exists(Path.Combine(target, "fr-FR")));
        Assert.False(Directory.Exists(Path.Combine(target, "Assets")));
        Assert.False(File.Exists(Path.Combine(target + UpdateApplier.BackupSuffix, "notes.txt")));
    }

    [Fact]
    public void Restores_the_previous_version_when_the_new_one_does_not_start()
    {
        var target = Folder("install", ("RatioMaster.exe", "old exe"), ("RatioMaster.dll", "old dll"), ("notes.txt", "notes"));
        var started = new List<string>();
        var log = new List<string>();

        var applied = Apply(Package(_dir, "staged-package"), target, () => true, started, log, confirmStart: () => false);

        Assert.False(applied);
        Assert.Equal("old exe", File.ReadAllText(Path.Combine(target, "RatioMaster.exe")));
        Assert.Equal("old dll", File.ReadAllText(Path.Combine(target, "RatioMaster.dll")));
        Assert.Equal("notes", File.ReadAllText(Path.Combine(target, "notes.txt")));
        Assert.False(Directory.Exists(Path.Combine(target, "app")));
        Assert.False(Directory.Exists(target + UpdateApplier.BackupSuffix));
        Assert.Equal([Path.Combine(target, "RatioMaster.exe"), Path.Combine(target, "RatioMaster.exe")], started);
        Assert.Contains(log, line => line.Contains("did not start"));
    }

    [Fact]
    public void Keeps_the_new_version_once_it_has_started()
    {
        var target = Folder("install", ("RatioMaster.exe", "old exe"), ("RatioMaster.dll", "old dll"));

        Assert.True(Apply(Package(_dir, "staged-package"), target, () => true, [], [], confirmStart: () => true));

        Assert.Equal("new dll", File.ReadAllText(Path.Combine(target, "app", "RatioMaster.dll")));
    }

    [Theory]
    [InlineData("RatioMaster.exe", true)]
    [InlineData(@"app\anything.txt", true)]
    [InlineData("RatioMaster.dll", true)]
    [InlineData(@"Assets\Main.ico", true)]
    [InlineData("Microsoft.WindowsAppRuntime.dll", true)]
    [InlineData(@"fr-FR\Microsoft.ui.xaml.dll.mui", true)]
    [InlineData("RatioMaster.deps.json", true)]
    [InlineData("linux.torrent", false)]
    [InlineData(@"my files\notes.txt", false)]
    [InlineData("application.txt", false)]
    public void Tells_application_files_from_the_files_of_the_user(string relativePath, bool expected)
    {
        var source = Package(_dir, "source-" + Guid.NewGuid().ToString("N"));

        Assert.Equal(expected, UpdateApplier.IsApplicationFile(relativePath, source));
    }

    [Fact]
    public void Only_a_copy_in_the_staging_folder_may_apply_an_update()
    {
        Assert.True(UpdateApplier.IsStagedCopy(@"C:\Users\me\AppData\Local\RatioMaster\update\2.3.0\extracted\RatioMaster\app\", @"C:\Users\me\AppData\Local\RatioMaster\update"));
        Assert.False(UpdateApplier.IsStagedCopy(@"C:\Users\me\AppData\Local\RatioMaster\update-evil\RatioMaster\", @"C:\Users\me\AppData\Local\RatioMaster\update"));
        Assert.False(UpdateApplier.IsStagedCopy(@"C:\Tools\RatioMaster\app\", @"C:\Users\me\AppData\Local\RatioMaster\update"));
    }

    [Fact]
    public void Replaces_the_installation_with_the_new_version_and_keeps_a_backup()
    {
        var target = InstalledApp();
        var started = new List<string>();

        var applied = Apply(NewApp(), target, () => true, started, []);

        Assert.True(applied);
        Assert.Equal("new exe", File.ReadAllText(Path.Combine(target, "RatioMaster.exe")));
        Assert.Equal("new icon", File.ReadAllText(Path.Combine(target, "Assets", "Main.ico")));
        Assert.True(File.Exists(Path.Combine(target, "Assets", "Added.png")));
        Assert.False(File.Exists(Path.Combine(target, "stale-library.dll")));
        Assert.Equal("old exe", File.ReadAllText(Path.Combine(target + UpdateApplier.BackupSuffix, "RatioMaster.exe")));
        Assert.Equal([Path.Combine(target, "RatioMaster.exe")], started);
    }

    [Fact]
    public void Updates_a_folder_that_another_program_keeps_open()
    {
        var target = InstalledApp();

        using (FolderHandle.Open(target))
        {
            Assert.True(Apply(NewApp(), target, () => true, [], []));
        }

        Assert.Equal("new exe", File.ReadAllText(Path.Combine(target, "RatioMaster.exe")));
        Assert.True(File.Exists(Path.Combine(target, "Assets", "Added.png")));
        Assert.False(File.Exists(Path.Combine(target, "stale-library.dll")));
        Assert.Equal("old dll", File.ReadAllText(Path.Combine(target + UpdateApplier.BackupSuffix, "RatioMaster.dll")));
    }

    [Fact]
    public void Turns_a_flat_installation_into_a_launcher_and_an_app_folder()
    {
        var target = InstalledApp();
        var source = Folder(
            "staged-package",
            ("RatioMaster.exe", "launcher"),
            ("app/RatioMaster.exe", "new exe"),
            ("app/RatioMaster.dll", "new dll"),
            ("app/Assets/Main.ico", "new icon"));

        Assert.True(Apply(source, target, () => true, [], []));

        Assert.Equal(["RatioMaster.exe"], Directory.GetFiles(target).Select(Path.GetFileName));
        Assert.Equal([Path.Combine(target, "app")], Directory.GetDirectories(target));
        Assert.Equal("launcher", File.ReadAllText(Path.Combine(target, "RatioMaster.exe")));
        Assert.Equal("new dll", File.ReadAllText(Path.Combine(target, "app", "RatioMaster.dll")));
        Assert.Null(UpdateEnvironment.WhyCannotUpdate(target));
        Assert.Equal(target, UpdateEnvironment.PackageRoot(Path.Combine(target, "app") + Path.DirectorySeparatorChar));
    }

    [Fact]
    public void The_installer_starts_the_staged_binaries_without_their_launcher()
    {
        var staged = Folder("staged-package", ("RatioMaster.exe", "launcher"), ("app/RatioMaster.exe", "new exe"));

        var info = UpdateApplier.CreateStartInfo(staged, @"C:\Tools\RatioMaster", 1);

        Assert.Equal(Path.Combine(staged, "app", "RatioMaster.exe"), info.FileName);
        Assert.Equal(Path.Combine(staged, "app"), info.WorkingDirectory);
    }

    [Fact]
    public void A_previous_backup_is_replaced()
    {
        var target = InstalledApp();
        Folder("install" + UpdateApplier.BackupSuffix, ("RatioMaster.exe", "very old"), ("junk.txt", "junk"));

        Assert.True(Apply(NewApp(), target, () => true, [], []));

        Assert.False(File.Exists(Path.Combine(target + UpdateApplier.BackupSuffix, "junk.txt")));
        Assert.Equal("old exe", File.ReadAllText(Path.Combine(target + UpdateApplier.BackupSuffix, "RatioMaster.exe")));
    }

    [Fact]
    public void Does_nothing_when_the_old_process_never_exits()
    {
        var target = InstalledApp();
        var started = new List<string>();
        var log = new List<string>();

        var applied = Apply(NewApp(), target, () => false, started, log);

        Assert.False(applied);
        Assert.Equal("old exe", File.ReadAllText(Path.Combine(target, "RatioMaster.exe")));
        Assert.False(Directory.Exists(target + UpdateApplier.BackupSuffix));
        Assert.Empty(started);
        Assert.Contains(log, line => line.Contains("did not close"));
    }

    [Fact]
    public void Restores_the_previous_version_when_the_copy_fails()
    {
        var target = InstalledApp();
        var source = NewApp();
        var started = new List<string>();
        var log = new List<string>();

        using (new FileStream(Path.Combine(source, "RatioMaster.dll"), FileMode.Open, FileAccess.ReadWrite, FileShare.None))
        {
            var applied = Apply(source, target, () => true, started, log);

            Assert.False(applied);
        }

        Assert.Equal("old exe", File.ReadAllText(Path.Combine(target, "RatioMaster.exe")));
        Assert.Equal("old dll", File.ReadAllText(Path.Combine(target, "RatioMaster.dll")));
        Assert.True(File.Exists(Path.Combine(target, "stale-library.dll")));
        Assert.False(Directory.Exists(target + UpdateApplier.BackupSuffix));
        Assert.Equal([Path.Combine(target, "RatioMaster.exe")], started);
        Assert.Contains(log, line => line.Contains("Restoring"));
    }

    [Fact]
    public void Leaves_the_installation_untouched_when_it_cannot_be_moved()
    {
        var target = InstalledApp();
        var started = new List<string>();
        var log = new List<string>();

        using (new FileStream(Path.Combine(target, "RatioMaster.dll"), FileMode.Open, FileAccess.ReadWrite, FileShare.None))
        {
            var applied = Apply(NewApp(), target, () => true, started, log, attempts: 2);

            Assert.False(applied);
        }

        Assert.Equal("old exe", File.ReadAllText(Path.Combine(target, "RatioMaster.exe")));
        Assert.False(Directory.Exists(target + UpdateApplier.BackupSuffix));
        Assert.Equal([Path.Combine(target, "RatioMaster.exe")], started);
        Assert.Contains(log, line => line.Contains("could not be moved"));
    }

    [Fact]
    public void Reads_the_command_line_written_by_CreateStartInfo()
    {
        var staged = Folder("staged with spaces", ("RatioMaster.exe", "x"));
        var info = UpdateApplier.CreateStartInfo(staged, @"C:\Program Files\My Tools\RatioMaster", 4242);
        var arguments = new[] { info.FileName }.Concat(info.ArgumentList).ToList();

        Assert.Equal(Path.Combine(staged, "RatioMaster.exe"), info.FileName);
        Assert.True(UpdateApplier.TryParse(arguments, out var request));
        Assert.Equal(4242, request!.ProcessId);
        Assert.Equal(@"C:\Program Files\My Tools\RatioMaster", request.TargetDirectory);
        Assert.False(info.UseShellExecute);
    }

    [Theory]
    [InlineData("RatioMaster.exe")]
    [InlineData("RatioMaster.exe", "--pid", "5", "--target", "C:\\x")]
    [InlineData("RatioMaster.exe", "--apply-update", "--target", "C:\\x")]
    [InlineData("RatioMaster.exe", "--apply-update", "--pid", "abc", "--target", "C:\\x")]
    [InlineData("RatioMaster.exe", "--apply-update", "--pid", "5")]
    [InlineData("RatioMaster.exe", "--apply-update", "--pid", "5", "--target")]
    public void Ignores_command_lines_that_are_not_a_complete_update_request(params string[] arguments)
    {
        Assert.False(UpdateApplier.TryParse(arguments, out var request));
        Assert.Null(request);
    }

    [Fact]
    public void The_executable_path_alone_is_never_a_request()
    {
        Assert.False(UpdateApplier.TryParse(["--apply-update"], out _));
    }
}

/// <summary>Holds a folder open the way OneDrive or Explorer do: it cannot be renamed, its files can still move.</summary>
internal static partial class FolderHandle
{
    private const uint FileListDirectory = 0x1;
    private const uint ShareReadWrite = 0x1 | 0x2;
    private const uint OpenExisting = 3;
    private const uint BackupSemantics = 0x02000000;

    public static Microsoft.Win32.SafeHandles.SafeFileHandle Open(string path)
    {
        var handle = CreateFile(path, FileListDirectory, ShareReadWrite, IntPtr.Zero, OpenExisting, BackupSemantics, IntPtr.Zero);
        Assert.False(handle.IsInvalid);
        return handle;
    }

    [System.Runtime.InteropServices.LibraryImport("kernel32.dll", EntryPoint = "CreateFileW", StringMarshalling = System.Runtime.InteropServices.StringMarshalling.Utf16, SetLastError = true)]
    private static partial Microsoft.Win32.SafeHandles.SafeFileHandle CreateFile(
        string name, uint access, uint share, IntPtr security, uint disposition, uint flags, IntPtr template);
}

public sealed class UpdateEnvironmentTests : IDisposable
{
    private readonly TempDirectory _dir = new();

    public void Dispose() => _dir.Dispose();

    private string Install(string relativePath = "RatioMaster", bool withLibrary = true)
    {
        var folder = _dir.File(relativePath);
        Directory.CreateDirectory(folder);
        File.WriteAllText(Path.Combine(folder, "RatioMaster.exe"), "exe");
        if (withLibrary)
        {
            File.WriteAllText(Path.Combine(folder, "RatioMaster.dll"), "dll");
        }

        return folder;
    }

    [Theory]
    [InlineData(@"C:\src\RatioMaster.App\bin\x64\Debug\net10.0-windows10.0.19041.0", true)]
    [InlineData(@"C:\src\RatioMaster.App\bin\Release\net10.0", true)]
    [InlineData(@"C:\src\RatioMaster.App\BIN\debug", true)]
    [InlineData(@"C:\Tools\RatioMaster", false)]
    [InlineData(@"C:\Program Files\RatioMaster", false)]
    [InlineData(@"C:\binaries\Debug\RatioMaster", false)]
    public void Recognizes_build_folders(string path, bool expected)
    {
        Assert.Equal(expected, UpdateEnvironment.IsDevelopmentFolder(path));
    }

    [Fact]
    public void A_regular_writable_installation_can_be_updated()
    {
        Assert.Null(UpdateEnvironment.WhyCannotUpdate(Install()));
    }

    [Fact]
    public void An_installation_with_a_launcher_can_be_updated()
    {
        var root = _dir.File("Launched");
        Directory.CreateDirectory(Path.Combine(root, "app"));
        File.WriteAllText(Path.Combine(root, "RatioMaster.exe"), "launcher");
        File.WriteAllText(Path.Combine(root, "app", "RatioMaster.exe"), "exe");
        File.WriteAllText(Path.Combine(root, "app", "RatioMaster.dll"), "dll");

        Assert.Equal(root, UpdateEnvironment.PackageRoot(Path.Combine(root, "app")));
        Assert.Null(UpdateEnvironment.WhyCannotUpdate(root));
    }

    [Fact]
    public void Binaries_without_a_launcher_are_their_own_installation()
    {
        var flat = Install();
        var nested = Install(Path.Combine("Other", "app"));

        Assert.Equal(flat, UpdateEnvironment.PackageRoot(flat));
        Assert.Equal(nested, UpdateEnvironment.PackageRoot(nested));
    }

    [Fact]
    public void A_trailing_separator_is_accepted()
    {
        Assert.Null(UpdateEnvironment.WhyCannotUpdate(Install() + Path.DirectorySeparatorChar));
    }

    [Fact]
    public void A_build_folder_cannot_be_updated()
    {
        var reason = UpdateEnvironment.WhyCannotUpdate(Install(Path.Combine("bin", "Debug", "app")));

        Assert.Contains("build folder", reason);
    }

    [Fact]
    public void A_folder_that_is_not_an_installation_cannot_be_updated()
    {
        Assert.Contains("does not look like", UpdateEnvironment.WhyCannotUpdate(Install(withLibrary: false)));
        Assert.Contains("does not look like", UpdateEnvironment.WhyCannotUpdate(_dir.File("missing")));
    }

    [Fact]
    public void Unwritable_or_missing_folders_are_reported()
    {
        Assert.False(UpdateEnvironment.CanWrite(_dir.File("does-not-exist")));
        Assert.True(UpdateEnvironment.CanWrite(_dir.Path));
        Assert.Empty(Directory.GetFiles(_dir.Path));
    }
}
