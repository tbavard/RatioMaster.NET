using RatioMaster.Core;
using RatioMaster.Core.Clients;

namespace RatioMaster.Core.Tests;

public class ClientMemoryScannerTests
{
    [Fact]
    public void Extracts_identity_from_an_announce_request()
    {
        const string text = "GET /announce?info_hash=%AA%BB&peer_id=-UT3320-ab%00cd&port=51413&uploaded=0&key=ABCD1234&numwant=200&compact=1 HTTP/1.1";

        var hint = ClientMemoryScanner.Extract(text);

        Assert.NotNull(hint);
        Assert.Equal("-UT3320-ab%00cd", hint.PeerId);
        Assert.Equal("ABCD1234", hint.Key);
        Assert.Equal(51413, hint.Port);
        Assert.Equal(200, hint.NumWant);
    }

    [Fact]
    public void Stops_the_value_at_a_space()
    {
        var hint = ClientMemoryScanner.Extract("GET /a?peer_id=-BC0120-xyz HTTP/1.1");

        Assert.Equal("-BC0120-xyz", hint!.PeerId);
        Assert.Null(hint.Key);
        Assert.Null(hint.Port);
    }

    [Fact]
    public void Returns_null_without_identity()
    {
        Assert.Null(ClientMemoryScanner.Extract("nothing interesting here, port=1234"));
    }

    [Fact]
    public void Tolerates_binary_noise_around_the_request()
    {
        var hint = ClientMemoryScanner.Extract("\0\0\u0001junk\0?peer_id=-AZ2060-abc&key=K1&port=6881\0\0");

        Assert.Equal("-AZ2060-abc", hint!.PeerId);
        Assert.Equal("K1", hint.Key);
        Assert.Equal(6881, hint.Port);
    }

    [Fact]
    public void Decoded_peer_id_round_trips_with_encoding()
    {
        var raw = new byte[] { 0x2D, 0x42, 0x43, 0x00, 0xFF, 0x7A, 0x80 };

        Assert.Equal(raw, PercentEncoding.Decode(PercentEncoding.Encode(raw, upperCaseHex: true)));
    }

    [Theory]
    [InlineData("abc", new byte[] { 97, 98, 99 })]
    [InlineData("%41%62", new byte[] { 0x41, 0x62 })]
    [InlineData("100%", new byte[] { 49, 48, 48, 37 })]
    [InlineData("%zz", new byte[] { 37, 122, 122 })]
    [InlineData("a%4", new byte[] { 97, 37, 52 })]
    public void Decode_handles_plain_text_and_malformed_escapes(string input, byte[] expected)
    {
        Assert.Equal(expected, PercentEncoding.Decode(input));
    }
}
