using System.Net;
using System.Net.Sockets;
using System.Text;
using RatioMaster.Core.Clients;
using RatioMaster.Core.Tests.Support;
using RatioMaster.Core.Tracker;

namespace RatioMaster.Core.Tests;

/// <summary>Each fake proxy checks the handshake it receives, then answers the HTTP request itself.</summary>
public sealed class ProxyConnectorTests : IDisposable
{
    private static readonly ClientProfile Profile = new() { Name = "x", Headers = "Host: {host}\r\n" };
    private static readonly byte[] Reply = RawHttpServer.Ok("d8:completei5ee"u8.ToArray());

    private readonly TcpListener _proxy = new(IPAddress.Loopback, 0);
    private readonly List<byte> _handshake = [];
    private string _request = string.Empty;

    public ProxyConnectorTests() => _proxy.Start();

    private int ProxyPort => ((IPEndPoint)_proxy.LocalEndpoint).Port;

    public void Dispose() => _proxy.Stop();

    private Task Serve(Func<NetworkStream, List<byte>, Task> handshake) => Task.Run(async () =>
    {
        using var client = await _proxy.AcceptTcpClientAsync();
        var stream = client.GetStream();
        await handshake(stream, _handshake);

        var request = new List<byte>();
        var one = new byte[1];
        while (!Encoding.Latin1.GetString(request.ToArray()).EndsWith("\r\n\r\n", StringComparison.Ordinal)
            && await stream.ReadAsync(one) > 0)
        {
            request.Add(one[0]);
        }

        _request = Encoding.Latin1.GetString(request.ToArray());
        await stream.WriteAsync(Reply);
    });

    private static async Task<byte[]> Read(NetworkStream stream, List<byte> log, int count)
    {
        var buffer = new byte[count];
        await stream.ReadExactlyAsync(buffer);
        log.AddRange(buffer);
        return buffer;
    }

    private Task<RatioMaster.Core.Bencode.BDictionary> Ask(ProxyType type, string? user = null, string? password = null) =>
        new HttpTrackerClient(new ProxySettings(type, "127.0.0.1", ProxyPort, user, password), timeout: TimeSpan.FromSeconds(10))
            .RequestAsync(new Uri("http://tracker.example:6969/announce?a=%2D"), Profile, CancellationToken.None);

    [Fact]
    public async Task Socks5_lets_the_proxy_resolve_the_tracker_name()
    {
        var server = Serve(async (stream, log) =>
        {
            await Read(stream, log, 3);
            await stream.WriteAsync(new byte[] { 5, 0 });
            var head = await Read(stream, log, 5);
            await Read(stream, log, head[4] + 2);
            await stream.WriteAsync(new byte[] { 5, 0, 0, 1, 0, 0, 0, 0, 0, 0 });
        });

        var reply = await Ask(ProxyType.Socks5);
        await server;

        Assert.Equal(5, reply.GetInteger("complete"));
        Assert.Equal([5, 1, 0, 5, 1, 0, 3, 15, .. Encoding.ASCII.GetBytes("tracker.example"), 0x1B, 0x39], _handshake);
        Assert.StartsWith("GET /announce?a=%2D HTTP/1.1\r\nHost: tracker.example:6969\r\n", _request);
    }

    [Fact]
    public async Task Socks5_sends_the_user_name_and_password()
    {
        var server = Serve(async (stream, log) =>
        {
            await Read(stream, log, 4);
            await stream.WriteAsync(new byte[] { 5, 2 });
            await Read(stream, log, 1 + 1 + 1 + 1 + 2);
            await stream.WriteAsync(new byte[] { 1, 0 });
            var head = await Read(stream, log, 5);
            await Read(stream, log, head[4] + 2);
            await stream.WriteAsync(new byte[] { 5, 0, 0, 3, 3, (byte)'a', (byte)'b', (byte)'c', 0, 0 });
        });

        await Ask(ProxyType.Socks5, "u", "pw");
        await server;

        Assert.Equal(new byte[] { 5, 2, 0, 2, 1, 1, (byte)'u', 2, (byte)'p', (byte)'w' }, _handshake.Take(10));
    }

    [Fact]
    public async Task A_refusing_socks5_proxy_is_explained()
    {
        var server = Serve(async (stream, log) =>
        {
            await Read(stream, log, 3);
            await stream.WriteAsync(new byte[] { 5, 0 });
            var head = await Read(stream, log, 5);
            await Read(stream, log, head[4] + 2);
            await stream.WriteAsync(new byte[] { 5, 5, 0, 1, 0, 0, 0, 0, 0, 0 });
        });

        var error = await Assert.ThrowsAsync<TrackerException>(() => Ask(ProxyType.Socks5));
        _ = server;

        Assert.Contains("SOCKS5 proxy refused", error.Message);
    }

    [Fact]
    public async Task Socks4a_sends_the_name_instead_of_an_address()
    {
        var server = Serve(async (stream, log) =>
        {
            var collected = new List<byte>();
            var one = new byte[1];
            var zeros = 0;
            while (zeros < 2)
            {
                await stream.ReadExactlyAsync(one);
                collected.Add(one[0]);
                if (collected.Count > 8 && one[0] == 0)
                {
                    zeros++;
                }
            }

            log.AddRange(collected);
            await stream.WriteAsync(new byte[] { 0, 0x5A, 0, 0, 0, 0, 0, 0 });
        });

        await Ask(ProxyType.Socks4a, "me");
        await server;

        Assert.Equal([4, 1, 0x1B, 0x39, 0, 0, 0, 1, (byte)'m', (byte)'e', 0, .. Encoding.ASCII.GetBytes("tracker.example"), 0], _handshake);
    }

    [Fact]
    public async Task Http_proxy_opens_a_tunnel_with_basic_credentials()
    {
        var server = Serve(async (stream, log) =>
        {
            var one = new byte[1];
            while (!Encoding.Latin1.GetString(log.ToArray()).EndsWith("\r\n\r\n", StringComparison.Ordinal))
            {
                await stream.ReadExactlyAsync(one);
                log.Add(one[0]);
            }

            await stream.WriteAsync("HTTP/1.1 200 Connection established\r\n\r\n"u8.ToArray());
        });

        await Ask(ProxyType.Http, "u", "pw");
        await server;

        Assert.Equal(
            "CONNECT tracker.example:6969 HTTP/1.1\r\nHost: tracker.example:6969\r\nProxy-Authorization: Basic dTpwdw==\r\n\r\n",
            Encoding.Latin1.GetString(_handshake.ToArray()));
        Assert.StartsWith("GET /announce?a=%2D HTTP/1.1\r\n", _request);
    }

    [Fact]
    public async Task A_refusing_http_proxy_is_explained()
    {
        var server = Serve(async (stream, _) =>
        {
            var one = new byte[1];
            var seen = new List<byte>();
            while (!Encoding.Latin1.GetString(seen.ToArray()).EndsWith("\r\n\r\n", StringComparison.Ordinal))
            {
                await stream.ReadExactlyAsync(one);
                seen.Add(one[0]);
            }

            await stream.WriteAsync("HTTP/1.1 407 Proxy Authentication Required\r\n\r\n"u8.ToArray());
        });

        var error = await Assert.ThrowsAsync<TrackerException>(() => Ask(ProxyType.Http));
        _ = server;

        Assert.Contains("407", error.Message);
    }
}
