using Microsoft.Extensions.Logging.Abstractions;
using RatioMaster.Services;

namespace RatioMaster.App.Tests;

public sealed class ResilienceTests : IDisposable
{
    private readonly TempDirectory _dir = new();

    public void Dispose() => _dir.Dispose();

    [Fact]
    public void A_corrupt_data_file_is_moved_aside_with_its_content_intact()
    {
        var path = _dir.File("data.json");
        File.WriteAllText(path, "{ truncated");

        var kept = CorruptFile.MoveAside(path);

        Assert.NotNull(kept);
        Assert.False(File.Exists(path));
        Assert.Equal("{ truncated", File.ReadAllText(kept));
        Assert.Contains("data.json.corrupt-", kept);
    }

    [Fact]
    public void Moving_aside_a_missing_file_does_not_throw()
    {
        Assert.Null(CorruptFile.MoveAside(_dir.File("absent.json")));
    }

    [Fact]
    public void A_corrupt_torrent_list_is_kept_and_not_overwritten_by_the_next_save()
    {
        var library = new TorrentLibrary(NullLogger<TorrentLibrary>.Instance, _dir.Path);
        File.WriteAllText(Path.Combine(_dir.Path, "torrents.json"), "[ {broken");

        Assert.Empty(library.LoadAll());
        library.Save([]);

        var kept = Assert.Single(Directory.GetFiles(_dir.Path, "torrents.json.corrupt-*"));
        Assert.Equal("[ {broken", File.ReadAllText(kept));
        Assert.Equal("[]", File.ReadAllText(Path.Combine(_dir.Path, "torrents.json")).Replace(" ", string.Empty).Replace("\r", string.Empty).Replace("\n", string.Empty));
    }

    [Fact]
    public void Corrupt_settings_are_kept_before_the_defaults_are_saved_over_them()
    {
        var path = _dir.File("settings.json");
        File.WriteAllText(path, "{ nope");

        var service = new SettingsService(NullLogger<SettingsService>.Instance, path, _dir.File("legacy.json"));
        service.Save();

        var kept = Assert.Single(Directory.GetFiles(_dir.Path, "settings.json.corrupt-*"));
        Assert.Equal("{ nope", File.ReadAllText(kept));
        Assert.Contains("qBittorrent 5.2.4", File.ReadAllText(path));
    }

    [Fact]
    public void Importing_an_empty_path_is_an_argument_error_not_a_crash_of_the_caller()
    {
        var library = new TorrentLibrary(NullLogger<TorrentLibrary>.Instance, _dir.Path);

        Assert.Throws<ArgumentException>(() => library.Import(string.Empty));
        Assert.Throws<ArgumentException>(() => library.Import("   "));
    }

    [Fact]
    public void The_crash_log_records_the_source_and_the_exception()
    {
        var path = _dir.File("logs/crash.log");

        CrashLog.Write("ui", new InvalidOperationException("boom"), path);
        CrashLog.Write("task", new IOException("disk"), path);

        var text = File.ReadAllText(path);
        Assert.Contains("[ui]", text);
        Assert.Contains("InvalidOperationException: boom", text);
        Assert.Contains("[task]", text);
        Assert.Contains("disk", text);
    }

    [Fact]
    public void The_crash_log_does_not_grow_without_limit()
    {
        var path = _dir.File("crash.log");
        File.WriteAllText(path, new string('x', 600 * 1024));

        CrashLog.Write("ui", new InvalidOperationException("fresh"), path);

        var text = File.ReadAllText(path);
        Assert.Contains("fresh", text);
        Assert.True(text.Length < 100 * 1024);
    }

    [Fact]
    public void Writing_the_crash_log_never_throws()
    {
        CrashLog.Write("ui", new InvalidOperationException("x"), Path.Combine(_dir.Path, "bad\0name", "crash.log"));
    }

    [Theory]
    [InlineData(@"C:\Users\me\AppData\Local\RatioMaster\update\2.1.0\extracted\RatioMaster\", @"C:\Users\me\AppData\Local\RatioMaster\update", true)]
    [InlineData(@"c:\users\me\appdata\local\ratiomaster\update\2.1.0\extracted\ratiomaster", @"C:\Users\me\AppData\Local\RatioMaster\update", true)]
    [InlineData(@"C:\Tools\RatioMaster\", @"C:\Users\me\AppData\Local\RatioMaster\update", false)]
    [InlineData(@"C:\Users\me\AppData\Local\RatioMaster\update-evil\x\", @"C:\Users\me\AppData\Local\RatioMaster\update", false)]
    [InlineData(@"C:\Users\me\AppData\Local\RatioMaster\update", @"C:\Users\me\AppData\Local\RatioMaster\update", false)]
    public void Only_a_copy_unpacked_in_the_staging_folder_may_replace_the_installation(string baseDirectory, string stagingRoot, bool expected)
    {
        Assert.Equal(expected, UpdateApplier.IsStagedCopy(baseDirectory, stagingRoot));
    }
}
