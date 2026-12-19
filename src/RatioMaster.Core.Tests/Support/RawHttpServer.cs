using System.Net;
using System.Net.Sockets;
using System.Text;

namespace RatioMaster.Core.Tests.Support;

/// <summary>A loopback server that records each request byte for byte and sends back raw bytes.</summary>
internal sealed class RawHttpServer : IDisposable
{
    private readonly TcpListener _listener = new(IPAddress.Loopback, 0);
    private readonly CancellationTokenSource _stop = new();
    private readonly List<string> _requests = [];

    public RawHttpServer(Func<string, byte[]> respond)
    {
        _listener.Start();
        _ = Task.Run(() => ServeAsync(respond));
    }

    public int Port => ((IPEndPoint)_listener.LocalEndpoint).Port;

    public string Url(string pathAndQuery = "/announce?x=1") => $"http://127.0.0.1:{Port}{pathAndQuery}";

    public IReadOnlyList<string> Requests
    {
        get
        {
            lock (_requests)
            {
                return [.. _requests];
            }
        }
    }

    public static byte[] Answer(string head, byte[] body) =>
        [.. Encoding.Latin1.GetBytes(head.Replace("\n", "\r\n", StringComparison.Ordinal) + "\r\n\r\n"), .. body];

    public static byte[] Ok(byte[] body, string extraHeaders = "") =>
        Answer($"HTTP/1.1 200 OK\nContent-Length: {body.Length}{(extraHeaders.Length > 0 ? "\n" + extraHeaders : string.Empty)}", body);

    public void Dispose()
    {
        _stop.Cancel();
        _listener.Stop();
    }

    private async Task ServeAsync(Func<string, byte[]> respond)
    {
        try
        {
            while (true)
            {
                using var client = await _listener.AcceptTcpClientAsync(_stop.Token);
                var stream = client.GetStream();
                var request = await ReadRequestAsync(stream);
                lock (_requests)
                {
                    _requests.Add(request);
                }

                await stream.WriteAsync(respond(request), _stop.Token);
            }
        }
        catch (Exception ex) when (ex is OperationCanceledException or ObjectDisposedException or SocketException or IOException)
        {
        }
    }

    private async Task<string> ReadRequestAsync(NetworkStream stream)
    {
        var data = new List<byte>();
        var buffer = new byte[4096];
        while (!Encoding.Latin1.GetString(data.ToArray()).Contains("\r\n\r\n", StringComparison.Ordinal))
        {
            var read = await stream.ReadAsync(buffer, _stop.Token);
            if (read == 0)
            {
                break;
            }

            data.AddRange(buffer.AsSpan(0, read).ToArray());
        }

        return Encoding.Latin1.GetString(data.ToArray());
    }
}
