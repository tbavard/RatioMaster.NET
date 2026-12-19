using System.Globalization;
using System.Net;
using System.Net.Sockets;
using System.Text;
using RatioMaster.Core.Tracker;

namespace RatioMaster.Core.Net;

/// <summary>Opens a TCP stream to a host, directly or through an HTTP (CONNECT), SOCKS4, SOCKS4a or SOCKS5 proxy.</summary>
public static class ProxyConnector
{
    public static async Task<Stream> ConnectAsync(string host, int port, ProxySettings proxy, CancellationToken cancellationToken)
    {
        var direct = !proxy.IsEnabled;
        var socket = new Socket(SocketType.Stream, ProtocolType.Tcp) { NoDelay = true };
        try
        {
            await socket.ConnectAsync(direct ? host : proxy.Host, direct ? port : proxy.Port, cancellationToken).ConfigureAwait(false);
        }
        catch
        {
            socket.Dispose();
            throw;
        }

        var stream = new NetworkStream(socket, ownsSocket: true);
        try
        {
            switch (direct ? ProxyType.None : proxy.Type)
            {
                case ProxyType.Http:
                    await HttpConnectAsync(stream, host, port, proxy, cancellationToken).ConfigureAwait(false);
                    break;
                case ProxyType.Socks4:
                    await Socks4Async(stream, host, port, remoteDns: false, proxy, cancellationToken).ConfigureAwait(false);
                    break;
                case ProxyType.Socks4a:
                    await Socks4Async(stream, host, port, remoteDns: true, proxy, cancellationToken).ConfigureAwait(false);
                    break;
                case ProxyType.Socks5:
                    await Socks5Async(stream, host, port, proxy, cancellationToken).ConfigureAwait(false);
                    break;
            }

            return stream;
        }
        catch
        {
            await stream.DisposeAsync().ConfigureAwait(false);
            throw;
        }
    }

    private static async Task HttpConnectAsync(Stream stream, string host, int port, ProxySettings proxy, CancellationToken cancellationToken)
    {
        var target = (host.Contains(':', StringComparison.Ordinal) ? $"[{host}]" : host) + ":" + port.ToString(CultureInfo.InvariantCulture);
        var request = new StringBuilder()
            .Append("CONNECT ").Append(target).Append(" HTTP/1.1\r\n")
            .Append("Host: ").Append(target).Append("\r\n");
        if (!string.IsNullOrEmpty(proxy.UserName))
        {
            var credentials = Convert.ToBase64String(Encoding.UTF8.GetBytes(proxy.UserName + ":" + proxy.Password));
            request.Append("Proxy-Authorization: Basic ").Append(credentials).Append("\r\n");
        }

        request.Append("\r\n");
        await stream.WriteAsync(Encoding.ASCII.GetBytes(request.ToString()), cancellationToken).ConfigureAwait(false);

        // Read byte by byte so nothing after the proxy's answer is consumed.
        var answer = new List<byte>();
        var one = new byte[1];
        while (!EndsWithBlankLine(answer))
        {
            if (answer.Count > 16 * 1024 || await stream.ReadAsync(one, cancellationToken).ConfigureAwait(false) == 0)
            {
                throw new TrackerException("The HTTP proxy closed the connection.");
            }

            answer.Add(one[0]);
        }

        var statusLine = Encoding.Latin1.GetString(answer.ToArray()).Split('\n')[0].Trim();
        var parts = statusLine.Split(' ', 3);
        if (parts.Length < 2 || parts[1] != "200")
        {
            throw new TrackerException($"The HTTP proxy refused the connection: {statusLine}");
        }
    }

    private static bool EndsWithBlankLine(List<byte> data) =>
        data.Count >= 4 && data[^4] == '\r' && data[^3] == '\n' && data[^2] == '\r' && data[^1] == '\n';

    private static async Task Socks4Async(Stream stream, string host, int port, bool remoteDns, ProxySettings proxy, CancellationToken cancellationToken)
    {
        var request = new List<byte> { 4, 1, (byte)(port >> 8), (byte)port };
        if (remoteDns)
        {
            request.AddRange([0, 0, 0, 1]);
        }
        else
        {
            var addresses = await Dns.GetHostAddressesAsync(host, AddressFamily.InterNetwork, cancellationToken).ConfigureAwait(false);
            var address = addresses.FirstOrDefault() ?? throw new TrackerException($"{host} has no IPv4 address, which SOCKS4 needs.");
            request.AddRange(address.GetAddressBytes());
        }

        request.AddRange(Encoding.ASCII.GetBytes(proxy.UserName ?? string.Empty));
        request.Add(0);
        if (remoteDns)
        {
            request.AddRange(Encoding.ASCII.GetBytes(host));
            request.Add(0);
        }

        await stream.WriteAsync(request.ToArray(), cancellationToken).ConfigureAwait(false);
        var reply = await ReadExactAsync(stream, 8, cancellationToken).ConfigureAwait(false);
        if (reply[1] != 0x5A)
        {
            throw new TrackerException($"The SOCKS4 proxy refused the connection (code {reply[1]}).");
        }
    }

    private static async Task Socks5Async(Stream stream, string host, int port, ProxySettings proxy, CancellationToken cancellationToken)
    {
        var withPassword = !string.IsNullOrEmpty(proxy.UserName);
        await stream.WriteAsync(withPassword ? new byte[] { 5, 2, 0, 2 } : [5, 1, 0], cancellationToken).ConfigureAwait(false);
        var method = await ReadExactAsync(stream, 2, cancellationToken).ConfigureAwait(false);
        if (method[0] != 5 || method[1] == 0xFF)
        {
            throw new TrackerException("The SOCKS5 proxy accepts none of the offered authentication methods.");
        }

        if (method[1] == 2)
        {
            var user = Encoding.UTF8.GetBytes(proxy.UserName ?? string.Empty);
            var password = Encoding.UTF8.GetBytes(proxy.Password ?? string.Empty);
            if (user.Length > 255 || password.Length > 255)
            {
                throw new TrackerException("The SOCKS5 user name or password is too long.");
            }

            await stream.WriteAsync((byte[])[1, (byte)user.Length, .. user, (byte)password.Length, .. password], cancellationToken).ConfigureAwait(false);
            var auth = await ReadExactAsync(stream, 2, cancellationToken).ConfigureAwait(false);
            if (auth[1] != 0)
            {
                throw new TrackerException("The SOCKS5 proxy rejected the user name or password.");
            }
        }

        // The proxy resolves the name itself, so DNS queries do not leave from this computer.
        var request = new List<byte> { 5, 1, 0 };
        if (IPAddress.TryParse(host, out var ip))
        {
            request.Add(ip.AddressFamily == AddressFamily.InterNetworkV6 ? (byte)4 : (byte)1);
            request.AddRange(ip.GetAddressBytes());
        }
        else
        {
            var name = Encoding.ASCII.GetBytes(host);
            if (name.Length > 255)
            {
                throw new TrackerException("The tracker host name is too long for SOCKS5.");
            }

            request.Add(3);
            request.Add((byte)name.Length);
            request.AddRange(name);
        }

        request.Add((byte)(port >> 8));
        request.Add((byte)port);
        await stream.WriteAsync(request.ToArray(), cancellationToken).ConfigureAwait(false);

        var head = await ReadExactAsync(stream, 4, cancellationToken).ConfigureAwait(false);
        if (head[1] != 0)
        {
            throw new TrackerException($"The SOCKS5 proxy refused the connection (code {head[1]}).");
        }

        var addressLength = head[3] switch
        {
            1 => 4,
            4 => 16,
            3 => (await ReadExactAsync(stream, 1, cancellationToken).ConfigureAwait(false))[0],
            _ => throw new TrackerException("The SOCKS5 proxy sent an unknown address type."),
        };
        await ReadExactAsync(stream, addressLength + 2, cancellationToken).ConfigureAwait(false);
    }

    private static async Task<byte[]> ReadExactAsync(Stream stream, int count, CancellationToken cancellationToken)
    {
        var buffer = new byte[count];
        try
        {
            await stream.ReadExactlyAsync(buffer, cancellationToken).ConfigureAwait(false);
        }
        catch (EndOfStreamException ex)
        {
            throw new TrackerException("The proxy closed the connection.", ex);
        }

        return buffer;
    }
}
