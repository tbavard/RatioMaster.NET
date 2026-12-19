using System.Globalization;
using System.IO.Compression;
using System.Net.Security;
using System.Net.Sockets;
using System.Security.Authentication;
using System.Text;
using RatioMaster.Core.Bencode;
using RatioMaster.Core.Clients;
using RatioMaster.Core.Net;

namespace RatioMaster.Core.Tracker;

public interface ITrackerClient
{
    Task<BDictionary> RequestAsync(Uri url, ClientProfile profile, CancellationToken cancellationToken);
}

/// <summary>
/// HTTP(S) tracker transport that writes the request itself, byte for byte as the emulated client would:
/// the request target keeps the escaping chosen by the profile, and the header lines are sent in the
/// profile's order with nothing added. HttpClient cannot do either.
/// </summary>
public sealed class HttpTrackerClient : ITrackerClient, IDisposable
{
    private const int MaxHeaderBytes = 64 * 1024;
    private const int MaxBodyBytes = 4 * 1024 * 1024;
    private const int MaxDecodedBytes = 8 * 1024 * 1024;
    private const int MaxRedirects = 5;

    private readonly ProxySettings _proxy;
    private readonly bool _acceptInvalidCertificates;
    private readonly TimeSpan _timeout;

    public HttpTrackerClient(ProxySettings? proxy = null, bool acceptInvalidCertificates = false, TimeSpan? timeout = null)
    {
        _proxy = proxy ?? ProxySettings.None;
        _acceptInvalidCertificates = acceptInvalidCertificates;
        _timeout = timeout ?? TimeSpan.FromSeconds(60);
    }

    public async Task<BDictionary> RequestAsync(Uri url, ClientProfile profile, CancellationToken cancellationToken)
    {
        using var deadline = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);
        deadline.CancelAfter(_timeout);
        try
        {
            var current = url;
            for (var redirects = 0; ; redirects++)
            {
                var response = await ExchangeAsync(current, profile, deadline.Token).ConfigureAwait(false);
                if (response.Status is 301 or 302 or 303 or 307 or 308 && response.Header("Location") is { Length: > 0 } location)
                {
                    current = redirects < MaxRedirects
                        ? Redirect(current, location)
                        : throw new TrackerException("The tracker redirected too many times.");
                    continue;
                }

                var body = Decode(response);
                if (body.Length == 0)
                {
                    throw new TrackerException($"The tracker answered {response.Status} with an empty body.");
                }

                try
                {
                    return BencodeParser.ParseDictionary(body);
                }
                catch (BencodeException ex)
                {
                    throw new TrackerException($"The tracker answered {response.Status} with something RatioMaster cannot read.", ex);
                }
            }
        }
        catch (OperationCanceledException ex) when (!cancellationToken.IsCancellationRequested)
        {
            throw new TrackerException("The tracker did not answer in time.", ex);
        }
        catch (Exception ex) when (ex is SocketException or IOException or AuthenticationException)
        {
            cancellationToken.ThrowIfCancellationRequested();
            throw deadline.IsCancellationRequested
                ? new TrackerException("The tracker did not answer in time.", ex)
                : new TrackerException("Could not reach the tracker: " + ex.Message, ex);
        }
    }

    public void Dispose()
    {
    }

    /// <summary>The request exactly as it goes on the wire.</summary>
    internal static byte[] BuildRequest(Uri url, ClientProfile profile)
    {
        var host = HostHeader(url, profile.HostPort);
        var text = new StringBuilder()
            .Append("GET ").Append(RequestTarget(url)).Append(' ').Append(profile.HttpProtocol).Append("\r\n");
        foreach (var line in profile.Headers.Split(["\r\n", "\n"], StringSplitOptions.RemoveEmptyEntries))
        {
            text.Append(line.Replace("{host}", host, StringComparison.Ordinal)).Append("\r\n");
        }

        return Encoding.Latin1.GetBytes(text.Append("\r\n").ToString());
    }

    /// <summary>
    /// The path and query as they were written. Uri.PathAndQuery would turn %2D, %2E, %5F and %7E back into
    /// "-", ".", "_" and "~", which real clients do not do.
    /// </summary>
    internal static string RequestTarget(Uri url)
    {
        var original = url.OriginalString;
        var scheme = original.IndexOf("://", StringComparison.Ordinal);
        if (scheme < 0)
        {
            return url.PathAndQuery;
        }

        var start = original.IndexOfAny(['/', '?', '#'], scheme + 3);
        if (start < 0)
        {
            return "/";
        }

        var fragment = original.IndexOf('#', start);
        var target = fragment < 0 ? original[start..] : original[start..fragment];
        if (target.Length == 0 || target[0] != '/')
        {
            target = "/" + target;
        }

        if (!target.Any(c => c <= ' ' || c >= '\x7f'))
        {
            return target;
        }

        var escaped = new StringBuilder(target.Length + 16);
        foreach (var value in Encoding.UTF8.GetBytes(target))
        {
            escaped.Append(value is <= 0x20 or >= 0x7f ? "%" + value.ToString("X2", CultureInfo.InvariantCulture) : ((char)value).ToString());
        }

        return escaped.ToString();
    }

    /// <summary>The host, with the port when it is not the default one, unless the client writes the bare host (BitComet).</summary>
    internal static string HostHeader(Uri url, bool withPort) =>
        url.IsDefaultPort || !withPort ? url.Host : url.Host + ":" + url.Port.ToString(CultureInfo.InvariantCulture);

    private async Task<Response> ExchangeAsync(Uri url, ClientProfile profile, CancellationToken cancellationToken)
    {
        if (url.Scheme is not ("http" or "https"))
        {
            throw new TrackerException($"'{url.Scheme}' is not an HTTP tracker address.");
        }

        var stream = await ProxyConnector.ConnectAsync(url.DnsSafeHost, url.Port, _proxy, cancellationToken).ConfigureAwait(false);
        try
        {
            if (url.Scheme == "https")
            {
                var tls = new SslStream(stream, leaveInnerStreamOpen: false, _acceptInvalidCertificates ? (_, _, _, _) => true : null);
                stream = tls;
                await tls.AuthenticateAsClientAsync(new SslClientAuthenticationOptions { TargetHost = url.IdnHost }, cancellationToken)
                    .ConfigureAwait(false);
            }

            await stream.WriteAsync(BuildRequest(url, profile), cancellationToken).ConfigureAwait(false);
            await stream.FlushAsync(cancellationToken).ConfigureAwait(false);
            return await new ResponseReader(stream).ReadAsync(cancellationToken).ConfigureAwait(false);
        }
        finally
        {
            await stream.DisposeAsync().ConfigureAwait(false);
        }
    }

    private static Uri Redirect(Uri current, string location)
    {
        var next = Uri.TryCreate(location, UriKind.Absolute, out var absolute) ? absolute : new Uri(current, location);
        return next.Scheme is "http" or "https"
            ? next
            : throw new TrackerException($"The tracker redirected to an unsupported address: {location}");
    }

    private static byte[] Decode(Response response)
    {
        var encoding = response.Header("Content-Encoding")?.Trim().ToLowerInvariant();
        if (response.Body.Length == 0 || encoding is null or "" or "identity")
        {
            return response.Body;
        }

        try
        {
            return encoding switch
            {
                "gzip" or "x-gzip" => Inflate(new GZipStream(new MemoryStream(response.Body), CompressionMode.Decompress)),
                "deflate" => InflateDeflate(response.Body),
                _ => throw new TrackerException($"Unsupported content encoding '{encoding}'."),
            };
        }
        catch (InvalidDataException ex)
        {
            throw new TrackerException("The tracker reply could not be decompressed.", ex);
        }
    }

    /// <summary>HTTP "deflate" is zlib-wrapped, but some servers send a raw deflate stream.</summary>
    private static byte[] InflateDeflate(byte[] body)
    {
        try
        {
            return Inflate(new ZLibStream(new MemoryStream(body), CompressionMode.Decompress));
        }
        catch (InvalidDataException)
        {
            return Inflate(new DeflateStream(new MemoryStream(body), CompressionMode.Decompress));
        }
    }

    private static byte[] Inflate(Stream decoder)
    {
        using (decoder)
        using (var output = new MemoryStream())
        {
            var buffer = new byte[16384];
            int read;
            while ((read = decoder.Read(buffer, 0, buffer.Length)) > 0)
            {
                if (output.Length + read > MaxDecodedBytes)
                {
                    throw new TrackerException("The tracker answer is too large.");
                }

                output.Write(buffer, 0, read);
            }

            return output.ToArray();
        }
    }

    private sealed record Response(int Status, IReadOnlyList<KeyValuePair<string, string>> Headers, byte[] Body)
    {
        public string? Header(string name) =>
            Headers.LastOrDefault(header => header.Key.Equals(name, StringComparison.OrdinalIgnoreCase)).Value;
    }

    /// <summary>Reads one HTTP/1.x response: status line, headers, then a body delimited by chunks, a length or the end of the stream.</summary>
    private sealed class ResponseReader(Stream stream)
    {
        private readonly byte[] _buffer = new byte[16384];
        private int _start;
        private int _end;

        public async Task<Response> ReadAsync(CancellationToken cancellationToken)
        {
            while (true)
            {
                var statusLine = await ReadLineAsync(cancellationToken).ConfigureAwait(false)
                    ?? throw new TrackerException("The tracker closed the connection without answering.");
                var parts = statusLine.Split(' ', 3, StringSplitOptions.RemoveEmptyEntries);
                if (parts.Length < 2 || !parts[0].StartsWith("HTTP/", StringComparison.Ordinal)
                    || !int.TryParse(parts[1], NumberStyles.None, CultureInfo.InvariantCulture, out var status))
                {
                    throw new TrackerException("The tracker did not answer with HTTP.");
                }

                var headers = await ReadHeadersAsync(cancellationToken).ConfigureAwait(false);
                if (status is >= 100 and < 200)
                {
                    continue;
                }

                var response = new Response(status, headers, []);
                if (status is 204 or 304)
                {
                    return response;
                }

                var body = response.Header("Transfer-Encoding")?.Contains("chunked", StringComparison.OrdinalIgnoreCase) == true
                    ? await ReadChunkedAsync(cancellationToken).ConfigureAwait(false)
                    : long.TryParse(response.Header("Content-Length"), NumberStyles.None, CultureInfo.InvariantCulture, out var length)
                        ? await ReadExactAsync(length, cancellationToken).ConfigureAwait(false)
                        : await ReadToEndAsync(cancellationToken).ConfigureAwait(false);
                return response with { Body = body };
            }
        }

        private async Task<List<KeyValuePair<string, string>>> ReadHeadersAsync(CancellationToken cancellationToken)
        {
            var headers = new List<KeyValuePair<string, string>>();
            var total = 0;
            while (await ReadLineAsync(cancellationToken).ConfigureAwait(false) is { Length: > 0 } line)
            {
                total += line.Length;
                if (total > MaxHeaderBytes)
                {
                    throw new TrackerException("The tracker answer is too large.");
                }

                var colon = line.IndexOf(':', StringComparison.Ordinal);
                if (colon > 0)
                {
                    headers.Add(new(line[..colon].Trim(), line[(colon + 1)..].Trim()));
                }
            }

            return headers;
        }

        private async Task<byte[]> ReadChunkedAsync(CancellationToken cancellationToken)
        {
            using var body = new MemoryStream();
            while (true)
            {
                var sizeLine = await ReadLineAsync(cancellationToken).ConfigureAwait(false)
                    ?? throw new TrackerException("The tracker answer was cut off.");
                if (!long.TryParse(sizeLine.Split(';')[0].Trim(), NumberStyles.HexNumber, CultureInfo.InvariantCulture, out var size) || size < 0)
                {
                    throw new TrackerException("The tracker sent a malformed chunked answer.");
                }

                if (size == 0)
                {
                    await ReadHeadersAsync(cancellationToken).ConfigureAwait(false);
                    return body.ToArray();
                }

                if (body.Length + size > MaxBodyBytes)
                {
                    throw new TrackerException("The tracker answer is too large.");
                }

                body.Write(await ReadExactAsync(size, cancellationToken).ConfigureAwait(false));
                await ReadLineAsync(cancellationToken).ConfigureAwait(false);
            }
        }

        private async Task<byte[]> ReadExactAsync(long length, CancellationToken cancellationToken)
        {
            if (length > MaxBodyBytes)
            {
                throw new TrackerException("The tracker answer is too large.");
            }

            var result = new byte[length];
            var filled = 0;
            while (filled < length)
            {
                if (_start == _end && !await FillAsync(cancellationToken).ConfigureAwait(false))
                {
                    throw new TrackerException("The tracker answer was cut off.");
                }

                var count = (int)Math.Min(length - filled, _end - _start);
                Array.Copy(_buffer, _start, result, filled, count);
                _start += count;
                filled += count;
            }

            return result;
        }

        private async Task<byte[]> ReadToEndAsync(CancellationToken cancellationToken)
        {
            using var body = new MemoryStream();
            do
            {
                if (body.Length + (_end - _start) > MaxBodyBytes)
                {
                    throw new TrackerException("The tracker answer is too large.");
                }

                body.Write(_buffer, _start, _end - _start);
                _start = _end;
            }
            while (await FillAsync(cancellationToken).ConfigureAwait(false));

            return body.ToArray();
        }

        /// <summary>One line without its CR LF, or null at the end of the stream.</summary>
        private async Task<string?> ReadLineAsync(CancellationToken cancellationToken)
        {
            var line = new List<byte>();
            while (true)
            {
                if (_start == _end && !await FillAsync(cancellationToken).ConfigureAwait(false))
                {
                    return line.Count == 0 ? null : Encoding.Latin1.GetString(line.ToArray());
                }

                var newline = Array.IndexOf(_buffer, (byte)'\n', _start, _end - _start);
                var stop = newline < 0 ? _end : newline;
                line.AddRange(_buffer.AsSpan(_start, stop - _start).ToArray());
                if (line.Count > MaxHeaderBytes)
                {
                    throw new TrackerException("The tracker answer is too large.");
                }

                _start = newline < 0 ? _end : newline + 1;
                if (newline >= 0)
                {
                    if (line.Count > 0 && line[^1] == '\r')
                    {
                        line.RemoveAt(line.Count - 1);
                    }

                    return Encoding.Latin1.GetString(line.ToArray());
                }
            }
        }

        private async Task<bool> FillAsync(CancellationToken cancellationToken)
        {
            _start = 0;
            _end = await stream.ReadAsync(_buffer, cancellationToken).ConfigureAwait(false);
            return _end > 0;
        }
    }
}
