using System.Net;
using System.Text;
using RatioMaster.Core.Bencode;
using RatioMaster.Core.Tracker;

namespace RatioMaster.Core.Tests;

public class TrackerResponsesTests
{
    private static byte[] Join(params byte[][] parts) => parts.SelectMany(part => part).ToArray();

    private static byte[] Latin1(string text) => Encoding.Latin1.GetBytes(text);

    private static BDictionary Reply(byte[] data) => BencodeParser.ParseDictionary(data);

    [Fact]
    public void Compact_peers_use_big_endian_ports()
    {
        var peers = AnnounceResponse.ParseCompactPeers([10, 0, 0, 1, 0x1A, 0xE1, 192, 168, 1, 2, 0x00, 0x50], 4);

        Assert.Equal(["10.0.0.1:6881", "192.168.1.2:80"], peers.Select(peer => peer.ToString()));
    }

    [Fact]
    public void Compact_parsing_ignores_a_truncated_tail()
    {
        Assert.Single(AnnounceResponse.ParseCompactPeers([10, 0, 0, 1, 0x1A, 0xE1, 1, 2, 3], 4));
    }

    [Fact]
    public void Parses_a_full_compact_reply()
    {
        var data = Join(
            Latin1("d8:completei12e10:incompletei3e8:intervali1800e12:min intervali900e5:peers6:"),
            [10, 0, 0, 1, 0x1A, 0xE1],
            Latin1("e"));

        var response = AnnounceResponse.Parse(Reply(data));

        Assert.False(response.IsFailure);
        Assert.Equal(12, response.Seeders);
        Assert.Equal(3, response.Leechers);
        Assert.Equal(1800, response.Interval);
        Assert.Equal(900, response.MinInterval);
        Assert.Equal(new PeerEndpoint(IPAddress.Parse("10.0.0.1"), 6881), Assert.Single(response.Peers));
    }

    [Fact]
    public void Parses_ipv6_peers()
    {
        var address = IPAddress.Parse("2001:db8::1").GetAddressBytes();
        var data = Join(Latin1("d6:peers618:"), address, [0x1A, 0xE1], Latin1("e"));

        var peer = Assert.Single(AnnounceResponse.Parse(Reply(data)).Peers);

        Assert.Equal("[2001:db8::1]:6881", peer.ToString());
    }

    [Fact]
    public void Parses_dictionary_peers()
    {
        var data = Latin1("d5:peersld2:ip8:10.0.0.24:porti6881eed2:ip8:bad host4:porti1eeee");

        var peer = Assert.Single(AnnounceResponse.Parse(Reply(data)).Peers);

        Assert.Equal("10.0.0.2:6881", peer.ToString());
    }

    [Fact]
    public void Reports_failure_reasons()
    {
        var response = AnnounceResponse.Parse(Reply(Latin1("d14:failure reason12:unregisterede")));

        Assert.True(response.IsFailure);
        Assert.Equal("unregistered", response.FailureReason);
        Assert.Empty(response.Peers);
    }

    [Fact]
    public void Reads_warning_messages()
    {
        var response = AnnounceResponse.Parse(Reply(Latin1("d8:intervali60e15:warning message4:slowe")));
        Assert.Equal("slow", response.WarningMessage);
    }

    [Fact]
    public void Missing_fields_are_null()
    {
        var response = AnnounceResponse.Parse(Reply(Latin1("de")));

        Assert.Null(response.Interval);
        Assert.Null(response.Seeders);
        Assert.Null(response.Leechers);
    }

    [Fact]
    public void Scrape_finds_the_entry_by_binary_info_hash()
    {
        var hash = Enumerable.Range(0, 20).Select(i => (byte)(200 + i)).ToArray();
        var data = Join(Latin1("d5:filesd20:"), hash, Latin1("d8:completei5e10:downloadedi9e10:incompletei2eeee"));

        var scrape = ScrapeResponse.Parse(Reply(data), hash);

        Assert.Equal(new ScrapeResponse(5, 2, 9), scrape);
    }

    [Fact]
    public void Scrape_without_the_torrent_fails()
    {
        var hash = new byte[20];
        Assert.Throws<TrackerException>(() => ScrapeResponse.Parse(Reply(Latin1("d5:filesdee")), hash));
    }

    [Fact]
    public void Scrape_failure_reason_is_raised()
    {
        var exception = Assert.Throws<TrackerException>(() =>
            ScrapeResponse.Parse(Reply(Latin1("d14:failure reason4:nopee")), new byte[20]));

        Assert.Equal("nope", exception.Message);
    }
}
