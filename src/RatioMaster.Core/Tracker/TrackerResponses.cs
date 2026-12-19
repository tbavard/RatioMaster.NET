using System.Net;
using RatioMaster.Core.Bencode;

namespace RatioMaster.Core.Tracker;

public sealed record PeerEndpoint(IPAddress Address, int Port)
{
    public override string ToString() =>
        Address.AddressFamily == System.Net.Sockets.AddressFamily.InterNetworkV6 ? $"[{Address}]:{Port}" : $"{Address}:{Port}";
}

public sealed record AnnounceResponse(
    string? FailureReason,
    string? WarningMessage,
    int? Interval,
    int? MinInterval,
    int? Seeders,
    int? Leechers,
    IReadOnlyList<PeerEndpoint> Peers,
    ReadOnlyMemory<byte>? TrackerId = null,
    TimeSpan? RetryIn = null,
    bool RetryNever = false)
{
    public bool IsFailure => FailureReason is not null;

    public static AnnounceResponse Parse(BDictionary reply)
    {
        var failure = reply.GetString("failure reason");
        if (!string.IsNullOrEmpty(failure))
        {
            // BEP 31: a refusal may say when to come back, or that it is no use.
            var retryNever = reply.Get<BString>("retry in") is { } text && text.Latin1.Equals("never", StringComparison.OrdinalIgnoreCase);
            var retryIn = reply.GetInteger("retry in") is { } minutes && minutes > 0
                ? TimeSpan.FromMinutes(Math.Min(minutes, 24 * 60))
                : (TimeSpan?)null;
            return new AnnounceResponse(
                failure,
                null,
                ToInt(reply.GetInteger("interval")),
                ToInt(reply.GetInteger("min interval")),
                null,
                null,
                [],
                RetryIn: retryIn,
                RetryNever: retryNever);
        }

        var peers = new List<PeerEndpoint>();
        switch (reply.Get("peers"))
        {
            case BString compact:
                peers.AddRange(ParseCompactPeers(compact.Value.Span, 4));
                break;
            case BList list:
                peers.AddRange(ParsePeerDictionaries(list));
                break;
        }

        if (reply.Get<BString>("peers6") is { } compact6)
        {
            peers.AddRange(ParseCompactPeers(compact6.Value.Span, 16));
        }

        return new AnnounceResponse(
            null,
            reply.GetString("warning message"),
            ToInt(reply.GetInteger("interval")),
            ToInt(reply.GetInteger("min interval")),
            ToInt(reply.GetInteger("complete")),
            ToInt(reply.GetInteger("incomplete")),
            peers,
            reply.Get<BString>("tracker id") is { Value.Length: > 0 } id ? id.Value : null);
    }

    /// <summary>Compact format: addresses of <paramref name="addressLength"/> bytes, each followed by a big-endian port.</summary>
    public static IReadOnlyList<PeerEndpoint> ParseCompactPeers(ReadOnlySpan<byte> data, int addressLength)
    {
        var stride = addressLength + 2;
        var peers = new List<PeerEndpoint>(data.Length / stride);
        for (var offset = 0; offset + stride <= data.Length; offset += stride)
        {
            var address = new IPAddress(data.Slice(offset, addressLength));
            var port = (data[offset + addressLength] << 8) | data[offset + addressLength + 1];
            peers.Add(new PeerEndpoint(address, port));
        }

        return peers;
    }

    private static IEnumerable<PeerEndpoint> ParsePeerDictionaries(BList list)
    {
        foreach (var entry in list.OfType<BDictionary>())
        {
            if (IPAddress.TryParse(entry.GetString("ip"), out var address) && entry.GetInteger("port") is { } port)
            {
                yield return new PeerEndpoint(address, (int)port);
            }
        }
    }

    private static int? ToInt(long? value) => value is { } v ? (int)Math.Clamp(v, int.MinValue, int.MaxValue) : null;
}

public sealed record ScrapeResponse(int Seeders, int Leechers, int Downloaded)
{
    public static ScrapeResponse Parse(BDictionary reply, byte[] infoHash)
    {
        if (reply.GetString("failure reason") is { Length: > 0 } failure)
        {
            throw new TrackerException(failure);
        }

        var files = reply.Get<BDictionary>("files")
            ?? throw new TrackerException("The scrape reply has no 'files' dictionary.");

        var key = System.Text.Encoding.Latin1.GetString(infoHash);
        var entry = files.Get<BDictionary>(key)
            ?? throw new TrackerException("The tracker returned no scrape data for this torrent.");

        return new ScrapeResponse(
            (int)(entry.GetInteger("complete") ?? 0),
            (int)(entry.GetInteger("incomplete") ?? 0),
            (int)(entry.GetInteger("downloaded") ?? 0));
    }
}

public sealed class TrackerException : Exception
{
    public TrackerException(string message)
        : base(message)
    {
    }

    public TrackerException(string message, Exception inner)
        : base(message, inner)
    {
    }
}
