using System.Buffers.Binary;
using System.Net;
using System.Net.Sockets;
using System.Security.Cryptography;
using System.Text;
using RatioMaster.Core.Bencode;
using RatioMaster.Core.Clients;

namespace RatioMaster.Core.Tracker;

/// <summary>
/// UDP tracker transport (BEP 15). It takes the same announce and scrape URLs as the HTTP transport,
/// reads their parameters, talks the binary protocol and answers with the dictionary an HTTP tracker would have sent.
/// </summary>
public sealed class UdpTrackerClient : ITrackerClient
{
    private const long ProtocolId = 0x41727101980;
    private const int ActionConnect = 0;
    private const int ActionAnnounce = 1;
    private const int ActionScrape = 2;
    private const int ActionError = 3;
    private const int MaxPacketBytes = 4096;

    private readonly TimeSpan[] _timeouts;

    public UdpTrackerClient(TimeSpan[]? timeouts = null)
    {
        _timeouts = timeouts is { Length: > 0 } ? timeouts : [TimeSpan.FromSeconds(5), TimeSpan.FromSeconds(10), TimeSpan.FromSeconds(20)];
    }

    public async Task<BDictionary> RequestAsync(Uri url, ClientProfile profile, CancellationToken cancellationToken)
    {
        var query = ParseQuery(url);
        var infoHash = Bytes(query, "info_hash", 20);
        var isScrape = url.AbsolutePath.EndsWith("/scrape", StringComparison.OrdinalIgnoreCase);
        var peerId = isScrape ? [] : Bytes(query, "peer_id", 20);

        try
        {
            using var socket = new UdpClient();
            socket.Connect(url.Host, url.Port > 0 ? url.Port : 80);

            var connection = await ConnectAsync(socket, cancellationToken).ConfigureAwait(false);
            return isScrape
                ? await ScrapeAsync(socket, connection, infoHash, cancellationToken).ConfigureAwait(false)
                : await AnnounceAsync(socket, connection, infoHash, peerId, query, cancellationToken).ConfigureAwait(false);
        }
        catch (SocketException ex)
        {
            throw new TrackerException($"Cannot reach the UDP tracker {url.Host}: {ex.Message}", ex);
        }
    }

    private async Task<byte[]> ConnectAsync(UdpClient socket, CancellationToken cancellationToken)
    {
        var request = new byte[16];
        BinaryPrimitives.WriteInt64BigEndian(request, ProtocolId);
        BinaryPrimitives.WriteInt32BigEndian(request.AsSpan(8), ActionConnect);
        var transaction = RandomNumberGenerator.GetInt32(int.MaxValue);
        BinaryPrimitives.WriteInt32BigEndian(request.AsSpan(12), transaction);

        var reply = await ExchangeAsync(socket, request, ActionConnect, transaction, 16, cancellationToken).ConfigureAwait(false);
        return IsError(reply) ? throw new TrackerException(ErrorText(reply)) : reply[8..16];
    }

    private async Task<BDictionary> AnnounceAsync(
        UdpClient socket, byte[] connection, byte[] infoHash, byte[] peerId, Dictionary<string, string> query, CancellationToken cancellationToken)
    {
        var request = new byte[98];
        connection.CopyTo(request, 0);
        BinaryPrimitives.WriteInt32BigEndian(request.AsSpan(8), ActionAnnounce);
        var transaction = RandomNumberGenerator.GetInt32(int.MaxValue);
        BinaryPrimitives.WriteInt32BigEndian(request.AsSpan(12), transaction);
        infoHash.CopyTo(request, 16);
        peerId.CopyTo(request, 36);
        BinaryPrimitives.WriteInt64BigEndian(request.AsSpan(56), Number(query, "downloaded"));
        BinaryPrimitives.WriteInt64BigEndian(request.AsSpan(64), Number(query, "left"));
        BinaryPrimitives.WriteInt64BigEndian(request.AsSpan(72), Number(query, "uploaded"));
        BinaryPrimitives.WriteInt32BigEndian(request.AsSpan(80), query.GetValueOrDefault("event") switch
        {
            "completed" => 1,
            "started" => 2,
            "stopped" => 3,
            _ => 0,
        });
        BinaryPrimitives.WriteInt32BigEndian(request.AsSpan(88), Key(query.GetValueOrDefault("key")));
        BinaryPrimitives.WriteInt32BigEndian(request.AsSpan(92), query.TryGetValue("numwant", out var wanted) && int.TryParse(wanted, out var count) ? count : -1);
        BinaryPrimitives.WriteUInt16BigEndian(request.AsSpan(96), (ushort)Math.Clamp(Number(query, "port"), 0, ushort.MaxValue));

        var reply = await ExchangeAsync(socket, request, ActionAnnounce, transaction, 20, cancellationToken).ConfigureAwait(false);
        if (IsError(reply))
        {
            return Failure(reply);
        }

        var peers = reply.AsSpan(20);
        var stride = peers.Length % 6 == 0 ? 6 : 18;
        var compact = stride == 6 ? peers : peers[..(peers.Length / 18 * 18)];

        return new BDictionary(new Dictionary<string, BValue>
        {
            ["interval"] = new BInteger(BinaryPrimitives.ReadInt32BigEndian(reply.AsSpan(8))),
            ["incomplete"] = new BInteger(BinaryPrimitives.ReadInt32BigEndian(reply.AsSpan(12))),
            ["complete"] = new BInteger(BinaryPrimitives.ReadInt32BigEndian(reply.AsSpan(16))),
            [stride == 6 ? "peers" : "peers6"] = new BString(compact.ToArray()),
        });
    }

    private async Task<BDictionary> ScrapeAsync(UdpClient socket, byte[] connection, byte[] infoHash, CancellationToken cancellationToken)
    {
        var request = new byte[36];
        connection.CopyTo(request, 0);
        BinaryPrimitives.WriteInt32BigEndian(request.AsSpan(8), ActionScrape);
        var transaction = RandomNumberGenerator.GetInt32(int.MaxValue);
        BinaryPrimitives.WriteInt32BigEndian(request.AsSpan(12), transaction);
        infoHash.CopyTo(request, 16);

        var reply = await ExchangeAsync(socket, request, ActionScrape, transaction, 20, cancellationToken).ConfigureAwait(false);
        if (IsError(reply))
        {
            return Failure(reply);
        }

        var entry = new BDictionary(new Dictionary<string, BValue>
        {
            ["complete"] = new BInteger(BinaryPrimitives.ReadInt32BigEndian(reply.AsSpan(8))),
            ["downloaded"] = new BInteger(BinaryPrimitives.ReadInt32BigEndian(reply.AsSpan(12))),
            ["incomplete"] = new BInteger(BinaryPrimitives.ReadInt32BigEndian(reply.AsSpan(16))),
        });
        return new BDictionary(new Dictionary<string, BValue>
        {
            ["files"] = new BDictionary(new Dictionary<string, BValue> { [Encoding.Latin1.GetString(infoHash)] = entry }),
        });
    }

    /// <summary>Sends the request, retrying with longer waits, and returns the first valid answer to this transaction.</summary>
    private async Task<byte[]> ExchangeAsync(
        UdpClient socket, byte[] request, int action, int transaction, int minimumLength, CancellationToken cancellationToken)
    {
        foreach (var timeout in _timeouts)
        {
            await socket.SendAsync(request, cancellationToken).ConfigureAwait(false);

            using var wait = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);
            wait.CancelAfter(timeout);
            try
            {
                while (true)
                {
                    var packet = (await socket.ReceiveAsync(wait.Token).ConfigureAwait(false)).Buffer;
                    if (packet.Length < 8 || packet.Length > MaxPacketBytes
                        || BinaryPrimitives.ReadInt32BigEndian(packet.AsSpan(4)) != transaction)
                    {
                        continue;
                    }

                    var received = BinaryPrimitives.ReadInt32BigEndian(packet);
                    if (received == ActionError || (received == action && packet.Length >= minimumLength))
                    {
                        return packet;
                    }
                }
            }
            catch (OperationCanceledException) when (!cancellationToken.IsCancellationRequested)
            {
            }
        }

        throw new TrackerException("The UDP tracker did not answer.");
    }

    private static bool IsError(byte[] packet) => BinaryPrimitives.ReadInt32BigEndian(packet) == ActionError;

    private static string ErrorText(byte[] packet) => Encoding.UTF8.GetString(packet, 8, packet.Length - 8);

    private static BDictionary Failure(byte[] packet) =>
        new(new Dictionary<string, BValue> { ["failure reason"] = new BString(ErrorText(packet)) });

    private static Dictionary<string, string> ParseQuery(Uri url)
    {
        var query = new Dictionary<string, string>(StringComparer.Ordinal);
        foreach (var pair in url.Query.TrimStart('?').Split('&', StringSplitOptions.RemoveEmptyEntries))
        {
            var separator = pair.IndexOf('=', StringComparison.Ordinal);
            if (separator > 0)
            {
                query[pair[..separator]] = pair[(separator + 1)..];
            }
        }

        return query;
    }

    private static byte[] Bytes(Dictionary<string, string> query, string name, int length)
    {
        if (!query.TryGetValue(name, out var encoded))
        {
            throw new TrackerException($"The announce has no {name}.");
        }

        var bytes = PercentEncoding.Decode(encoded);
        return bytes.Length == length ? bytes : throw new TrackerException($"The {name} of this client cannot be sent to a UDP tracker.");
    }

    private static long Number(Dictionary<string, string> query, string name) =>
        query.TryGetValue(name, out var text) && long.TryParse(text, out var value) ? Math.Max(0, value) : 0;

    /// <summary>UDP keys are 32 bits: use the key of the emulated client when it is hexadecimal, a stable hash of it otherwise.</summary>
    private static int Key(string? key)
    {
        if (string.IsNullOrEmpty(key))
        {
            return 0;
        }

        if (key.Length <= 8 && uint.TryParse(key, System.Globalization.NumberStyles.HexNumber, null, out var hex))
        {
            return unchecked((int)hex);
        }

        return BinaryPrimitives.ReadInt32BigEndian(SHA1.HashData(Encoding.ASCII.GetBytes(key)));
    }
}
