using System.IO.Compression;
using System.Net;
using RatioMaster.Core.Bencode;
using RatioMaster.Core.Clients;

namespace RatioMaster.Core.Tracker;

public interface ITrackerClient
{
    Task<BDictionary> RequestAsync(Uri url, ClientProfile profile, CancellationToken cancellationToken);
}

/// <summary>
/// HTTP(S) tracker transport. Request headers come from the emulated client profile, and
/// content encoding is decoded here (rather than by the handler) so the Accept-Encoding header
/// stays exactly what the profile says.
/// </summary>
public sealed class HttpTrackerClient : ITrackerClient, IDisposable
{
    private const int MaxBodyBytes = 4 * 1024 * 1024;
    private const int MaxDecodedBytes = 8 * 1024 * 1024;

    private readonly HttpClient _http;

    public HttpTrackerClient(ProxySettings? proxy = null, bool acceptInvalidCertificates = false, TimeSpan? timeout = null)
    {
        var handler = new SocketsHttpHandler
        {
            AllowAutoRedirect = true,
            MaxAutomaticRedirections = 5,
            AutomaticDecompression = DecompressionMethods.None,
            ConnectTimeout = TimeSpan.FromSeconds(30),
        };

        if (proxy?.ToWebProxy() is { } webProxy)
        {
            handler.Proxy = webProxy;
            handler.UseProxy = true;
        }
        else
        {
            handler.UseProxy = false;
        }

        if (acceptInvalidCertificates)
        {
            handler.SslOptions.RemoteCertificateValidationCallback = (_, _, _, _) => true;
        }

        _http = new HttpClient(handler, disposeHandler: true) { Timeout = timeout ?? TimeSpan.FromSeconds(60) };
    }

    internal HttpTrackerClient(HttpMessageHandler handler)
    {
        _http = new HttpClient(handler, disposeHandler: true) { Timeout = TimeSpan.FromSeconds(60) };
    }

    public async Task<BDictionary> RequestAsync(Uri url, ClientProfile profile, CancellationToken cancellationToken)
    {
        using var request = CreateRequest(url, profile);
        try
        {
            using var response = await _http.SendAsync(request, HttpCompletionOption.ResponseHeadersRead, cancellationToken)
                .ConfigureAwait(false);

            var body = await ReadBodyAsync(response, cancellationToken).ConfigureAwait(false);
            if (body.Length == 0)
            {
                throw new TrackerException($"The tracker answered {(int)response.StatusCode} with an empty body.");
            }

            try
            {
                return BencodeParser.ParseDictionary(body);
            }
            catch (BencodeException ex)
            {
                throw new TrackerException(
                    $"The tracker answered {(int)response.StatusCode} with something RatioMaster cannot read.", ex);
            }
        }
        catch (HttpRequestException ex)
        {
            throw new TrackerException("Could not reach the tracker: " + ex.Message, ex);
        }
        catch (TaskCanceledException ex) when (!cancellationToken.IsCancellationRequested)
        {
            throw new TrackerException("The tracker did not answer in time.", ex);
        }
    }

    public void Dispose() => _http.Dispose();

    internal static HttpRequestMessage CreateRequest(Uri url, ClientProfile profile)
    {
        var request = new HttpRequestMessage(HttpMethod.Get, url)
        {
            Version = profile.HttpProtocol.EndsWith("1.0", StringComparison.Ordinal) ? HttpVersion.Version10 : HttpVersion.Version11,
            VersionPolicy = HttpVersionPolicy.RequestVersionExact,
        };

        request.Headers.ConnectionClose = true;

        var headerBlock = profile.Headers.Replace("{host}", url.Authority, StringComparison.Ordinal);
        foreach (var line in headerBlock.Split(["\r\n", "\n"], StringSplitOptions.RemoveEmptyEntries))
        {
            var colon = line.IndexOf(':', StringComparison.Ordinal);
            if (colon <= 0)
            {
                continue;
            }

            var name = line[..colon].Trim();
            var value = line[(colon + 1)..].Trim();

            if (name.Equals("Host", StringComparison.OrdinalIgnoreCase) || name.Equals("Connection", StringComparison.OrdinalIgnoreCase))
            {
                continue;
            }

            request.Headers.TryAddWithoutValidation(name, value);
        }

        return request;
    }

    private static async Task<byte[]> ReadBodyAsync(HttpResponseMessage response, CancellationToken cancellationToken)
    {
        if (response.Content.Headers.ContentLength > MaxBodyBytes)
        {
            throw new TrackerException("The tracker answer is too large.");
        }

        await using var stream = await response.Content.ReadAsStreamAsync(cancellationToken).ConfigureAwait(false);
        var raw = await ReadAtMostAsync(stream, MaxBodyBytes, cancellationToken).ConfigureAwait(false);
        var encoding = response.Content.Headers.ContentEncoding.FirstOrDefault()?.ToLowerInvariant();
        if (raw.Length == 0 || encoding is null or "identity")
        {
            return raw;
        }

        await using var input = new MemoryStream(raw);
        await using Stream decoder = encoding switch
        {
            "gzip" or "x-gzip" => new GZipStream(input, CompressionMode.Decompress),
            "deflate" => new ZLibStream(input, CompressionMode.Decompress),
            _ => throw new TrackerException($"Unsupported content encoding '{encoding}'."),
        };

        try
        {
            return await ReadAtMostAsync(decoder, MaxDecodedBytes, cancellationToken).ConfigureAwait(false);
        }
        catch (InvalidDataException ex)
        {
            throw new TrackerException("The tracker reply could not be decompressed.", ex);
        }
    }

    private static async Task<byte[]> ReadAtMostAsync(Stream stream, int limit, CancellationToken cancellationToken)
    {
        using var output = new MemoryStream();
        var buffer = new byte[16384];
        int read;
        while ((read = await stream.ReadAsync(buffer, cancellationToken).ConfigureAwait(false)) > 0)
        {
            if (output.Length + read > limit)
            {
                throw new TrackerException("The tracker answer is too large.");
            }

            output.Write(buffer, 0, read);
        }

        return output.ToArray();
    }
}
