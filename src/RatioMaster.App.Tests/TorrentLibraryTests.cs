using Microsoft.Extensions.Logging.Abstractions;
using RatioMaster.Core.Torrents;
using RatioMaster.Services;

namespace RatioMaster.App.Tests;

public sealed class TorrentLibraryTests : IDisposable
{
    private readonly TempDirectory _root = new();

    public void Dispose() => _root.Dispose();

    private TorrentLibrary CreateLibrary() => new(NullLogger<TorrentLibrary>.Instance, _root.Path);

    [Theory]
    [InlineData(double.NaN, 0)]
    [InlineData(double.PositiveInfinity, 0)]
    [InlineData(-5, 0)]
    [InlineData(12.4, 12)]
    [InlineData(12.6, 13)]
    [InlineData(1e12, 100)]
    public void ToInt_turns_any_number_box_value_into_a_bounded_integer(double value, int expected)
    {
        Assert.Equal(expected, TorrentEntry.ToInt(value, 100));
    }

    [Fact]
    public void A_new_entry_starts_fully_downloaded()
    {
        Assert.Equal(100, new TorrentEntry().InitialPercent);
        Assert.Equal(100, new TorrentEntry().Normalized().InitialPercent);
    }

    [Fact]
    public void Normalized_replaces_invalid_values()
    {
        var entry = new TorrentEntry
        {
            InitialPercent = double.NaN,
            StopValue = double.PositiveInfinity,
            UploadRateKiB = -10,
            StopKindIndex = 99,
            CustomPort = 70000,
            CustomNumWant = -1,
            CustomPeerId = null!,
            TotalUploaded = -5,
        }.Normalized();

        Assert.Equal(0, entry.InitialPercent);
        Assert.Equal(0, entry.StopValue);
        Assert.Equal(0, entry.UploadRateKiB);
        Assert.Equal(7, entry.StopKindIndex);
        Assert.Equal(0, entry.TotalUploaded);
        Assert.Equal(65535, entry.CustomPort);
        Assert.Equal(0, entry.CustomNumWant);
        Assert.Equal(string.Empty, entry.CustomPeerId);
    }

    [Fact]
    public void Import_stores_a_private_copy_named_after_the_info_hash()
    {
        var library = CreateLibrary();
        var source = TestTorrent.Write(_root);

        var torrent = library.Import(source);

        Assert.True(File.Exists(Path.Combine(_root.Path, "torrents", torrent.InfoHashHex + ".torrent")));
        Assert.Equal("Sample.iso", torrent.Name);
    }

    [Fact]
    public void Import_rejects_files_that_are_not_torrents()
    {
        var path = _root.File("bad.torrent");
        File.WriteAllText(path, "not a torrent");

        Assert.Throws<TorrentFormatException>(() => CreateLibrary().Import(path));
    }

    [Fact]
    public void Entries_and_options_survive_a_restart()
    {
        var library = CreateLibrary();
        var torrent = library.Import(TestTorrent.Write(_root));
        library.Save([new TorrentEntry
        {
            InfoHash = torrent.InfoHashHex,
            ClientName = "BitComet 1.20",
            UploadRateKiB = 321,
            DownloadRateKiB = 12,
            InitialPercent = 40,
            StopKindIndex = 4,
            StopValue = 2048,
            CustomPeerId = "-BC0120-abc",
            CustomKey = "KEY",
            CustomPort = 51000,
            CustomNumWant = 99,
            TotalUploaded = 5_000_000_000,
            TotalDownloaded = 123,
            WasRunning = true,
        }]);

        var loaded = Assert.Single(CreateLibrary().LoadAll());

        Assert.Equal(torrent.InfoHashHex, loaded.Torrent.InfoHashHex);
        Assert.Equal("BitComet 1.20", loaded.Entry.ClientName);
        Assert.Equal(321, loaded.Entry.UploadRateKiB);
        Assert.Equal(40, loaded.Entry.InitialPercent);
        Assert.Equal(4, loaded.Entry.StopKindIndex);
        Assert.Equal(2048, loaded.Entry.StopValue);
        Assert.Equal("-BC0120-abc", loaded.Entry.CustomPeerId);
        Assert.Equal(51000, loaded.Entry.CustomPort);
        Assert.Equal(99, loaded.Entry.CustomNumWant);
        Assert.Equal(5_000_000_000, loaded.Entry.TotalUploaded);
        Assert.Equal(123, loaded.Entry.TotalDownloaded);
        Assert.True(loaded.Entry.WasRunning);
    }

    [Theory]
    [InlineData("", true)]
    [InlineData("-UT3600-%00%01abcdefghij", true)]
    [InlineData("-qB5240-abcdefghijkl", true)]
    [InlineData("-qB5240-short", false)]
    [InlineData("-qB5240-abcdefghijklmnop", false)]
    [InlineData("-qB5240-abcdefghijk%zz", false)]
    public void A_custom_peer_id_must_be_twenty_bytes(string peerId, bool accepted)
    {
        Assert.Equal(accepted, SessionFactory.CheckPeerId(peerId) is null);
    }

    [Fact]
    public void The_start_with_Windows_entry_runs_the_visible_executable_minimized()
    {
        Assert.Equal(@"""C:\Tools\RatioMaster\RatioMaster.exe"" --minimized", StartupRegistration.Command(@"C:\Tools\RatioMaster"));
        Assert.True(StartupRegistration.StartedMinimized(["RatioMaster.exe", "--minimized"]));
        Assert.False(StartupRegistration.StartedMinimized(["--minimized"]));
    }

    [Fact]
    public void Saving_values_cleared_in_the_interface_does_not_fail()
    {
        var library = CreateLibrary();
        var torrent = library.Import(TestTorrent.Write(_root));

        library.Save([new TorrentEntry { InfoHash = torrent.InfoHashHex, InitialPercent = double.NaN, StopValue = double.NaN }]);

        var loaded = Assert.Single(CreateLibrary().LoadAll());
        Assert.Equal(0, loaded.Entry.InitialPercent);
        Assert.Equal(0, loaded.Entry.StopValue);
    }

    [Fact]
    public void Entries_whose_file_disappeared_are_skipped()
    {
        var library = CreateLibrary();
        var torrent = library.Import(TestTorrent.Write(_root));
        library.Save([new TorrentEntry { InfoHash = torrent.InfoHashHex }, new TorrentEntry { InfoHash = "MISSING" }]);

        var loaded = Assert.Single(CreateLibrary().LoadAll());

        Assert.Equal(torrent.InfoHashHex, loaded.Entry.InfoHash);
    }

    [Fact]
    public void Delete_removes_the_stored_copy()
    {
        var library = CreateLibrary();
        var torrent = library.Import(TestTorrent.Write(_root));

        library.Delete(torrent.InfoHashHex);

        Assert.False(File.Exists(Path.Combine(_root.Path, "torrents", torrent.InfoHashHex + ".torrent")));
    }

    [Fact]
    public void A_corrupt_index_gives_an_empty_list()
    {
        File.WriteAllText(Path.Combine(_root.Path, "torrents.json"), "{ this is not json");

        Assert.Empty(CreateLibrary().LoadAll());
    }

    [Fact]
    public void Nothing_stored_gives_an_empty_list()
    {
        Assert.Empty(CreateLibrary().LoadAll());
    }
}
