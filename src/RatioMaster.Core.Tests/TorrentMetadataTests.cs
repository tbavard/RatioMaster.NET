using System.Security.Cryptography;
using System.Text;
using RatioMaster.Core.Bencode;
using RatioMaster.Core.Torrents;

namespace RatioMaster.Core.Tests;

public class TorrentMetadataTests
{
    private static readonly byte[] Pieces = new byte[40];

    private static byte[] Latin1(string text) => Encoding.Latin1.GetBytes(text);

    private static byte[] Join(params byte[][] parts) => parts.SelectMany(part => part).ToArray();

    private static byte[] SingleFileInfo(string name = "movie.mkv", long length = 1000) =>
        Join(Latin1($"d6:lengthi{length}e4:name{name.Length}:{name}12:piece lengthi16384e6:pieces40:"), Pieces, Latin1("e"));

    private static byte[] Torrent(byte[] info, string extra = "8:announce25:http://t.example/announce") =>
        Join(Latin1("d" + extra + "4:info"), info, Latin1("e"));

    [Fact]
    public void Reads_a_single_file_torrent()
    {
        var torrent = TorrentMetadata.Parse(Torrent(SingleFileInfo()));

        Assert.Equal("movie.mkv", torrent.Name);
        Assert.Equal(1000, torrent.TotalLength);
        Assert.Equal(16384, torrent.PieceLength);
        Assert.Equal(2, torrent.PieceCount);
        Assert.Equal("http://t.example/announce", torrent.Announce.AbsoluteUri);
        Assert.Single(torrent.Files);
        Assert.False(torrent.IsPrivate);
    }

    [Fact]
    public void Info_hash_is_the_sha1_of_the_original_info_bytes()
    {
        var info = SingleFileInfo();
        var torrent = TorrentMetadata.Parse(Torrent(info));

        Assert.Equal(SHA1.HashData(info), torrent.InfoHash);
        Assert.Equal(40, torrent.InfoHashHex.Length);
    }

    [Fact]
    public void Info_hash_ignores_key_ordering_normalisation()
    {
        var info = Join(Latin1("d4:name1:a6:lengthi5e12:piece lengthi16384e6:pieces20:"), new byte[20], Latin1("e"));
        var torrent = TorrentMetadata.Parse(Torrent(info));

        Assert.Equal(SHA1.HashData(info), torrent.InfoHash);
    }

    [Fact]
    public void Reads_a_multi_file_torrent()
    {
        var info = Join(
            Latin1("d5:filesld6:lengthi300e4:pathl3:dir5:a.txteed6:lengthi200e4:pathl5:b.txteee4:name4:pack12:piece lengthi16384e6:pieces20:"),
            new byte[20],
            Latin1("e"));

        var torrent = TorrentMetadata.Parse(Torrent(info));

        Assert.Equal(500, torrent.TotalLength);
        Assert.Equal(["dir/a.txt", "b.txt"], torrent.Files.Select(file => file.Path));
    }

    [Fact]
    public void Collects_trackers_from_announce_list_without_duplicates()
    {
        var extra = "8:announce25:http://t.example/announce13:announce-listll25:http://t.example/announceel19:https://u.example/aee";
        var torrent = TorrentMetadata.Parse(Torrent(SingleFileInfo(), extra));

        Assert.Equal(["http://t.example/announce", "https://u.example/a"], torrent.Trackers.Select(uri => uri.AbsoluteUri));
    }

    [Fact]
    public void Accepts_a_torrent_with_only_an_announce_list()
    {
        var extra = "13:announce-listll19:https://u.example/aee";
        var torrent = TorrentMetadata.Parse(Torrent(SingleFileInfo(), extra));

        Assert.Equal("https://u.example/a", torrent.Announce.AbsoluteUri);
    }

    [Fact]
    public void Keeps_http_and_udp_trackers_and_ignores_the_others()
    {
        var extra = "8:announce22:udp://t.example:80/ann13:announce-listll19:https://u.example/ael17:wss://w.example/xee";
        var torrent = TorrentMetadata.Parse(Torrent(SingleFileInfo(), extra));

        Assert.Equal(["udp", "https"], torrent.Trackers.Select(tracker => tracker.Scheme));
    }

    [Fact]
    public void Explains_which_trackers_are_supported_when_none_is()
    {
        var extra = "8:announce17:wss://w.example/x";

        var error = Assert.Throws<TorrentFormatException>(() => TorrentMetadata.Parse(Torrent(SingleFileInfo(), extra)));

        Assert.Contains("HTTP", error.Message);
        Assert.Contains("UDP", error.Message);
    }

    [Fact]
    public void Rejects_a_negative_length()
    {
        var info = Join(Latin1("d6:lengthi-5e4:name1:a12:piece lengthi16384e6:pieces20:"), new byte[20], Latin1("e"));

        Assert.Throws<TorrentFormatException>(() => TorrentMetadata.Parse(Torrent(info)));
    }

    [Fact]
    public void Rejects_a_file_list_whose_total_overflows()
    {
        var huge = long.MaxValue;
        var info = Join(
            Latin1($"d5:filesld6:lengthi{huge}e4:pathl1:aeed6:lengthi{huge}e4:pathl1:beee4:name1:p12:piece lengthi16384e6:pieces20:"),
            new byte[20],
            Latin1("e"));

        Assert.Throws<TorrentFormatException>(() => TorrentMetadata.Parse(Torrent(info)));
    }

    [Fact]
    public void Flags_private_torrents()
    {
        var info = Join(Latin1("d6:lengthi5e4:name1:a12:piece lengthi16384e6:pieces20:"), new byte[20], Latin1("7:privatei1ee"));
        Assert.True(TorrentMetadata.Parse(Torrent(info)).IsPrivate);
    }

    [Fact]
    public void Rejects_a_torrent_without_tracker()
    {
        Assert.Throws<TorrentFormatException>(() => TorrentMetadata.Parse(Torrent(SingleFileInfo(), string.Empty)));
    }

    [Fact]
    public void Rejects_a_torrent_without_info()
    {
        Assert.Throws<TorrentFormatException>(() => TorrentMetadata.Parse(Latin1("d8:announce25:http://t.example/announcee")));
    }

    [Fact]
    public void Rejects_damaged_piece_hashes()
    {
        var info = Join(Latin1("d6:lengthi5e4:name1:a12:piece lengthi16384e6:pieces5:"), new byte[5], Latin1("e"));
        Assert.Throws<TorrentFormatException>(() => TorrentMetadata.Parse(Torrent(info)));
    }

    [Fact]
    public void Rejects_data_that_is_not_bencode()
    {
        Assert.Throws<TorrentFormatException>(() => TorrentMetadata.Parse(Latin1("not a torrent")));
    }
}
