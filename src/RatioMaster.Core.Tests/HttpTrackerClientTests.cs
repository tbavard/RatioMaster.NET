using System.IO.Compression;
using System.Net;
using System.Net.Sockets;
using System.Text;
using RatioMaster.Core.Clients;
using RatioMaster.Core.Tests.Support;
using RatioMaster.Core.Tracker;

namespace RatioMaster.Core.Tests;

public sealed class HttpTrackerClientTests
{
    private static readonly ClientProfile Profile = new()
    {
        Name = "Test 1.0",
        HttpProtocol = "HTTP/1.1",
        Headers = "User-Agent: Test/1.0\r\nHost: {host}\r\nAccept-Encoding: gzip\r\n",
    };

    private static readonly HttpTrackerClient Client = new(timeout: TimeSpan.FromSeconds(10));

    private static byte[] Gzip(byte[] data)
    {
        using var compressed = new MemoryStream();
        using (var gzip = new GZipStream(compressed, CompressionMode.Compress, leaveOpen: true))
        {
            gzip.Write(data);
        }

        return compressed.ToArray();
    }

    [Fact]
    public async Task Sends_exactly_the_profile_request_and_decodes_the_reply()
    {
        using var server = new RawHttpServer(_ => RawHttpServer.Ok("d8:intervali900ee"u8.ToArray()));

        var reply = await Client.RequestAsync(new Uri(server.Url()), Profile, CancellationToken.None);

        Assert.Equal(900, reply.GetInteger("interval"));
        Assert.Equal(
            $"GET /announce?x=1 HTTP/1.1\r\nUser-Agent: Test/1.0\r\nHost: 127.0.0.1:{server.Port}\r\nAccept-Encoding: gzip\r\n\r\n",
            Assert.Single(server.Requests));
    }

    [Fact]
    public async Task Keeps_the_escaping_of_the_url_untouched()
    {
        using var server = new RawHttpServer(_ => RawHttpServer.Ok("d8:intervali900ee"u8.ToArray()));

        await Client.RequestAsync(new Uri(server.Url("/a%2Db/announce?info_hash=%2D%2E%5F%7E%21&pass=x%2Fy")), Profile, CancellationToken.None);

        Assert.StartsWith("GET /a%2Db/announce?info_hash=%2D%2E%5F%7E%21&pass=x%2Fy HTTP/1.1\r\n", Assert.Single(server.Requests));
    }

    [Fact]
    public void Host_carries_the_port_unless_the_client_writes_the_bare_host()
    {
        var url = new Uri("http://t.example:2710/announce");

        Assert.Equal("t.example:2710", HttpTrackerClient.HostHeader(url, withPort: true));
        Assert.Equal("t.example", HttpTrackerClient.HostHeader(url, withPort: false));
        Assert.Equal("t.example", HttpTrackerClient.HostHeader(new Uri("http://t.example/announce"), withPort: true));
    }

    [Fact]
    public void Http_1_0_profiles_write_http_1_0()
    {
        var profile = new ClientProfile { Name = "Old", HttpProtocol = "HTTP/1.0", Headers = "Host: {host}\r\n" };

        var request = Encoding.Latin1.GetString(HttpTrackerClient.BuildRequest(new Uri("http://t.example/a?b=1#frag"), profile));

        Assert.Equal("GET /a?b=1 HTTP/1.0\r\nHost: t.example\r\n\r\n", request);
    }

    [Theory]
    [InlineData("http://t.example", "/")]
    [InlineData("http://t.example?a=1", "/?a=1")]
    [InlineData("http://t.example/a b?é=1", "/a%20b?%C3%A9=1")]
    public void The_request_target_is_always_valid(string url, string expected) =>
        Assert.Equal(expected, HttpTrackerClient.RequestTarget(new Uri(url)));

    [Fact]
    public async Task Decodes_gzip_replies()
    {
        using var server = new RawHttpServer(_ => RawHttpServer.Ok(Gzip("d8:completei7ee"u8.ToArray()), "Content-Encoding: gzip"));

        var reply = await Client.RequestAsync(new Uri(server.Url()), Profile, CancellationToken.None);

        Assert.Equal(7, reply.GetInteger("complete"));
    }

    [Fact]
    public async Task Decodes_zlib_and_raw_deflate_replies()
    {
        static byte[] Pack(Func<Stream, Stream> encoder)
        {
            using var packed = new MemoryStream();
            using (var stream = encoder(packed))
            {
                stream.Write("d8:completei3ee"u8);
            }

            return packed.ToArray();
        }

        var zlib = Pack(output => new ZLibStream(output, CompressionMode.Compress, leaveOpen: true));
        var raw = Pack(output => new DeflateStream(output, CompressionMode.Compress, leaveOpen: true));
        foreach (var body in new[] { zlib, raw })
        {
            using var server = new RawHttpServer(_ => RawHttpServer.Ok(body, "Content-Encoding: deflate"));

            Assert.Equal(3, (await Client.RequestAsync(new Uri(server.Url()), Profile, CancellationToken.None)).GetInteger("complete"));
        }
    }

    [Fact]
    public async Task Reads_chunked_replies()
    {
        using var server = new RawHttpServer(_ => RawHttpServer.Answer(
            "HTTP/1.1 200 OK\nTransfer-Encoding: chunked",
            Encoding.Latin1.GetBytes("5\r\nd8:co\r\nA;ext=1\r\nmpletei2ee\r\n0\r\n\r\n")));

        Assert.Equal(2, (await Client.RequestAsync(new Uri(server.Url()), Profile, CancellationToken.None)).GetInteger("complete"));
    }

    [Fact]
    public async Task Reads_until_the_end_when_there_is_no_length()
    {
        using var server = new RawHttpServer(_ => RawHttpServer.Answer("HTTP/1.0 200 OK", "d8:completei4ee"u8.ToArray()));

        Assert.Equal(4, (await Client.RequestAsync(new Uri(server.Url()), Profile, CancellationToken.None)).GetInteger("complete"));
    }

    [Fact]
    public async Task Follows_redirects()
    {
        RawHttpServer? server = null;
        server = new RawHttpServer(request => request.StartsWith("GET /moved", StringComparison.Ordinal)
            ? RawHttpServer.Ok("d8:completei1ee"u8.ToArray())
            : RawHttpServer.Answer($"HTTP/1.1 302 Found\nLocation: /moved?y=2\nContent-Length: 0", []));
        using (server)
        {
            var reply = await Client.RequestAsync(new Uri(server.Url()), Profile, CancellationToken.None);

            Assert.Equal(1, reply.GetInteger("complete"));
            Assert.StartsWith("GET /moved?y=2 ", server.Requests[1]);
        }
    }

    [Fact]
    public async Task Stops_after_too_many_redirects()
    {
        using var server = new RawHttpServer(_ => RawHttpServer.Answer("HTTP/1.1 302 Found\nLocation: /again\nContent-Length: 0", []));

        var error = await Assert.ThrowsAsync<TrackerException>(() => Client.RequestAsync(new Uri(server.Url()), Profile, CancellationToken.None));

        Assert.Contains("redirected too many times", error.Message);
        Assert.Equal(6, server.Requests.Count);
    }

    [Fact]
    public async Task Non_bencode_replies_become_tracker_exceptions()
    {
        using var server = new RawHttpServer(_ => RawHttpServer.Ok("<html>nope</html>"u8.ToArray()));

        var error = await Assert.ThrowsAsync<TrackerException>(() => Client.RequestAsync(new Uri(server.Url()), Profile, CancellationToken.None));

        Assert.Equal("The tracker answered 200 with something RatioMaster cannot read.", error.Message);
    }

    [Fact]
    public async Task Empty_replies_become_tracker_exceptions()
    {
        using var server = new RawHttpServer(_ => RawHttpServer.Answer("HTTP/1.1 503 Busy\nContent-Length: 0", []));

        var error = await Assert.ThrowsAsync<TrackerException>(() => Client.RequestAsync(new Uri(server.Url()), Profile, CancellationToken.None));

        Assert.Contains("503", error.Message);
    }

    [Fact]
    public async Task An_oversized_answer_is_refused()
    {
        using var server = new RawHttpServer(_ => RawHttpServer.Answer("HTTP/1.1 200 OK\nContent-Length: 999999999", []));

        var error = await Assert.ThrowsAsync<TrackerException>(() => Client.RequestAsync(new Uri(server.Url()), Profile, CancellationToken.None));

        Assert.Contains("too large", error.Message);
    }

    [Fact]
    public async Task A_compression_bomb_is_refused()
    {
        var bomb = Gzip(new byte[40 * 1024 * 1024]);
        using var server = new RawHttpServer(_ => RawHttpServer.Ok(bomb, "Content-Encoding: gzip"));

        var error = await Assert.ThrowsAsync<TrackerException>(() => Client.RequestAsync(new Uri(server.Url()), Profile, CancellationToken.None));

        Assert.Contains("too large", error.Message);
    }

    [Fact]
    public async Task A_cut_off_answer_is_reported()
    {
        using var server = new RawHttpServer(_ => RawHttpServer.Answer("HTTP/1.1 200 OK\nContent-Length: 50", "d8:co"u8.ToArray()));

        var error = await Assert.ThrowsAsync<TrackerException>(() => Client.RequestAsync(new Uri(server.Url()), Profile, CancellationToken.None));

        Assert.Contains("cut off", error.Message);
    }

    [Fact]
    public async Task Unreachable_hosts_become_tracker_exceptions()
    {
        var closed = new TcpListener(IPAddress.Loopback, 0);
        closed.Start();
        var port = ((IPEndPoint)closed.LocalEndpoint).Port;
        closed.Stop();

        var error = await Assert.ThrowsAsync<TrackerException>(() =>
            Client.RequestAsync(new Uri($"http://127.0.0.1:{port}/announce"), Profile, CancellationToken.None));

        Assert.StartsWith("Could not reach the tracker", error.Message);
    }

    [Fact]
    public async Task A_silent_tracker_times_out()
    {
        using var silent = new TcpListener(IPAddress.Loopback, 0);
        silent.Start();
        var client = new HttpTrackerClient(timeout: TimeSpan.FromMilliseconds(300));

        var error = await Assert.ThrowsAsync<TrackerException>(() =>
            client.RequestAsync(new Uri($"http://127.0.0.1:{((IPEndPoint)silent.LocalEndpoint).Port}/a"), Profile, CancellationToken.None));

        Assert.Equal("The tracker did not answer in time.", error.Message);
    }

    [Fact]
    public async Task Cancellation_is_propagated()
    {
        using var silent = new TcpListener(IPAddress.Loopback, 0);
        silent.Start();
        using var cts = new CancellationTokenSource(TimeSpan.FromMilliseconds(200));

        await Assert.ThrowsAnyAsync<OperationCanceledException>(() =>
            Client.RequestAsync(new Uri($"http://127.0.0.1:{((IPEndPoint)silent.LocalEndpoint).Port}/a"), Profile, cts.Token));
    }
}
