using System.IO.Compression;
using System.Net;
using System.Net.Sockets;
using RatioMaster.Core.Clients;
using RatioMaster.Core.Tracker;

namespace RatioMaster.Core.Tests;

public sealed class HttpTrackerClientTests : IDisposable
{
    private static readonly ClientProfile Profile = new()
    {
        Name = "Test 1.0",
        HttpProtocol = "HTTP/1.1",
        Headers = "Host: {host}\r\nConnection: close\r\nAccept: */*\r\nAccept-Encoding: gzip\r\nUser-Agent: Test/1.0\r\nPragma: no-cache\r\n",
    };

    private readonly HttpListener _listener = new();
    private readonly string _prefix;
    private readonly HttpTrackerClient _client = new();
    private HttpListenerRequest? _lastRequest;
    private string? _lastUserAgent;
    private string? _lastAcceptEncoding;

    public HttpTrackerClientTests()
    {
        var probe = new TcpListener(IPAddress.Loopback, 0);
        probe.Start();
        var port = ((IPEndPoint)probe.LocalEndpoint).Port;
        probe.Stop();

        _prefix = $"http://127.0.0.1:{port}/";
        _listener.Prefixes.Add(_prefix);
        _listener.Start();
    }

    public void Dispose()
    {
        _client.Dispose();
        _listener.Close();
    }

    private Task Serve(Action<HttpListenerRequest, HttpListenerResponse> respond) => Task.Run(async () =>
    {
        var context = await _listener.GetContextAsync();
        _lastRequest = context.Request;
        _lastUserAgent = context.Request.Headers["User-Agent"];
        _lastAcceptEncoding = context.Request.Headers["Accept-Encoding"];
        respond(context.Request, context.Response);
        context.Response.Close();
    });

    private static void Write(HttpListenerResponse response, byte[] body)
    {
        response.OutputStream.Write(body);
    }

    [Fact]
    public async Task Sends_the_profile_headers_and_decodes_the_reply()
    {
        var server = Serve((_, response) => Write(response, "d8:intervali900ee"u8.ToArray()));

        var reply = await _client.RequestAsync(new Uri(_prefix + "announce?x=1"), Profile, CancellationToken.None);
        await server;

        Assert.Equal(900, reply.GetInteger("interval"));
        Assert.Equal("Test/1.0", _lastUserAgent);
        Assert.Equal("gzip", _lastAcceptEncoding);
        Assert.Equal("/announce?x=1", _lastRequest!.RawUrl);
    }

    [Fact]
    public async Task Decodes_gzip_replies()
    {
        var server = Serve((_, response) =>
        {
            response.AddHeader("Content-Encoding", "gzip");
            using var compressed = new MemoryStream();
            using (var gzip = new GZipStream(compressed, CompressionMode.Compress, leaveOpen: true))
            {
                gzip.Write("d8:completei7ee"u8);
            }

            Write(response, compressed.ToArray());
        });

        var reply = await _client.RequestAsync(new Uri(_prefix + "announce"), Profile, CancellationToken.None);
        await server;

        Assert.Equal(7, reply.GetInteger("complete"));
    }

    [Fact]
    public async Task Follows_redirects()
    {
        var first = Serve((_, response) =>
        {
            response.StatusCode = 302;
            response.RedirectLocation = _prefix + "moved";
        });

        var task = _client.RequestAsync(new Uri(_prefix + "announce"), Profile, CancellationToken.None);
        await first;
        await Serve((_, response) => Write(response, "d8:completei1ee"u8.ToArray()));

        Assert.Equal(1, (await task).GetInteger("complete"));
    }

    [Fact]
    public async Task Non_bencode_replies_become_tracker_exceptions()
    {
        var server = Serve((_, response) => Write(response, "<html>nope</html>"u8.ToArray()));

        await Assert.ThrowsAsync<TrackerException>(() =>
            _client.RequestAsync(new Uri(_prefix + "announce"), Profile, CancellationToken.None));
        await server;
    }

    [Fact]
    public async Task Empty_replies_become_tracker_exceptions()
    {
        var server = Serve((_, response) => response.StatusCode = 503);

        await Assert.ThrowsAsync<TrackerException>(() =>
            _client.RequestAsync(new Uri(_prefix + "announce"), Profile, CancellationToken.None));
        await server;
    }

    [Fact]
    public async Task Unreachable_hosts_become_tracker_exceptions()
    {
        var closed = new TcpListener(IPAddress.Loopback, 0);
        closed.Start();
        var port = ((IPEndPoint)closed.LocalEndpoint).Port;
        closed.Stop();

        await Assert.ThrowsAsync<TrackerException>(() =>
            _client.RequestAsync(new Uri($"http://127.0.0.1:{port}/announce"), Profile, CancellationToken.None));
    }

    [Fact]
    public async Task Cancellation_is_propagated()
    {
        using var cts = new CancellationTokenSource();
        var received = new TaskCompletionSource();
        var release = new TaskCompletionSource();
        _ = Task.Run(async () =>
        {
            var context = await _listener.GetContextAsync();
            received.SetResult();
            await release.Task;
            context.Response.Abort();
        });

        var task = _client.RequestAsync(new Uri(_prefix + "announce"), Profile, cts.Token);
        await received.Task.WaitAsync(TimeSpan.FromSeconds(10));
        await cts.CancelAsync();

        await Assert.ThrowsAnyAsync<OperationCanceledException>(() => task);
        release.SetResult();
    }

    [Fact]
    public void Http_1_0_profiles_use_http_1_0()
    {
        var profile = new ClientProfile { Name = "Old", HttpProtocol = "HTTP/1.0", Headers = "Host: {host}\r\n" };
        using var request = HttpTrackerClient.CreateRequest(new Uri("http://t.example:8080/a"), profile);

        Assert.Equal(HttpVersion.Version10, request.Version);
    }

    [Fact]
    public void Host_and_connection_headers_are_left_to_the_transport()
    {
        using var request = HttpTrackerClient.CreateRequest(new Uri("http://t.example:8080/a"), Profile);

        Assert.True(request.Headers.ConnectionClose);
        Assert.False(request.Headers.Contains("Host"));
        Assert.Equal("Test/1.0", request.Headers.UserAgent.ToString());
    }

    [Fact]
    public void Proxy_settings_map_to_web_proxies()
    {
        Assert.Null(ProxySettings.None.ToWebProxy());
        Assert.Null(new ProxySettings(ProxyType.Socks5, "", 1080).ToWebProxy());

        var proxy = new ProxySettings(ProxyType.Socks5, "p.example", 1080, "u", "pw").ToWebProxy();

        Assert.Equal("socks5://p.example:1080/", proxy!.GetProxy(new Uri("http://t.example/"))!.AbsoluteUri);
        Assert.Equal("u", proxy.Credentials!.GetCredential(new Uri("http://p.example"), "Basic")!.UserName);
    }
}
