using System.Net;
using System.Net.Sockets;
using System.Text;
using RatioMaster.Core.Net;

namespace RatioMaster.Core.Tests;

public class PeerListenerTests
{
    private static readonly byte[] InfoHash = Enumerable.Range(1, 20).Select(i => (byte)i).ToArray();
    private static readonly byte[] PeerId = Encoding.ASCII.GetBytes("-TS0100-abcdefghijkl");

    private static byte[] Handshake(byte[] infoHash)
    {
        var data = new byte[68];
        data[0] = 19;
        Encoding.ASCII.GetBytes("BitTorrent protocol").CopyTo(data, 1);
        infoHash.CopyTo(data, 28);
        Encoding.ASCII.GetBytes("-XX0000-000000000000").CopyTo(data, 48);
        return data;
    }

    private static async Task<byte[]> ExchangeAsync(PeerListener listener, byte[] request)
    {
        using var client = new TcpClient();
        await client.ConnectAsync(IPAddress.Loopback, listener.Port);
        var stream = client.GetStream();
        await stream.WriteAsync(request);

        using var received = new MemoryStream();
        using var timeout = new CancellationTokenSource(TimeSpan.FromSeconds(5));
        try
        {
            await stream.CopyToAsync(received, timeout.Token);
        }
        catch (IOException)
        {
        }

        return received.ToArray();
    }

    [Fact]
    public async Task Answers_a_handshake_for_its_torrent()
    {
        using var listener = PeerListener.TryStart(0, InfoHash, PeerId, IPAddress.Loopback)!;

        var reply = await ExchangeAsync(listener, Handshake(InfoHash));

        Assert.Equal(68, reply.Length);
        Assert.Equal(19, reply[0]);
        Assert.Equal("BitTorrent protocol", Encoding.ASCII.GetString(reply, 1, 19));
        Assert.Equal(InfoHash, reply[28..48]);
        Assert.Equal(PeerId, reply[48..68]);
    }

    [Fact]
    public async Task Ignores_a_handshake_for_another_torrent()
    {
        using var listener = PeerListener.TryStart(0, InfoHash, PeerId, IPAddress.Loopback)!;

        var reply = await ExchangeAsync(listener, Handshake(new byte[20]));

        Assert.Empty(reply);
    }

    [Fact]
    public async Task Ignores_garbage()
    {
        using var listener = PeerListener.TryStart(0, InfoHash, PeerId, IPAddress.Loopback)!;

        var reply = await ExchangeAsync(listener, new byte[68]);

        Assert.Empty(reply);
    }

    [Fact]
    public void Returns_null_when_the_port_is_taken()
    {
        using var first = PeerListener.TryStart(0, InfoHash, PeerId, IPAddress.Loopback)!;

        Assert.Null(PeerListener.TryStart(first.Port, InfoHash, PeerId, IPAddress.Loopback));
    }

    [Fact]
    public async Task Stops_accepting_after_dispose()
    {
        var listener = PeerListener.TryStart(0, InfoHash, PeerId, IPAddress.Loopback)!;
        var port = listener.Port;
        listener.Dispose();

        using var client = new TcpClient();
        await Assert.ThrowsAsync<SocketException>(() => client.ConnectAsync(IPAddress.Loopback, port));
    }
}
