using System.Buffers.Binary;
using System.Net;
using System.Net.Sockets;
using System.Text;
using RatioMaster.Core.Bencode;
using RatioMaster.Core.Clients;
using RatioMaster.Core.Tracker;

namespace RatioMaster.Core.Tests;

public sealed class UdpTrackerClientTests : IDisposable
{
    private const string InfoHashQuery = "info_hash=%01%02%03%04%05%06%07%08%09%0a%0b%0c%0d%0e%0f%10%11%12%13%14";

    private static readonly ClientProfile Profile = new() { Name = "x", Query = string.Empty };

    private readonly UdpClient _server = new(new IPEndPoint(IPAddress.Loopback, 0));
    private readonly CancellationTokenSource _stop = new();
    private readonly List<byte[]> _received = [];

    private int ServerPort => ((IPEndPoint)_server.Client.LocalEndPoint!).Port;

    public void Dispose()
    {
        _stop.Cancel();
        _server.Dispose();
    }

    private Task Serve(Func<byte[], byte[]?> answer) => Task.Run(async () =>
    {
        try
        {
            while (true)
            {
                var packet = await _server.ReceiveAsync(_stop.Token);
                lock (_received)
                {
                    _received.Add(packet.Buffer);
                }

                if (answer(packet.Buffer) is { } reply)
                {
                    await _server.SendAsync(reply, packet.RemoteEndPoint, _stop.Token);
                }
            }
        }
        catch (Exception ex) when (ex is OperationCanceledException or ObjectDisposedException)
        {
        }
    });

    private static byte[] Reply(int action, byte[] request, params byte[][] body) =>
        [.. Int(action), .. request[12..16], .. body.SelectMany(part => part)];

    private static byte[] Int(int value)
    {
        var bytes = new byte[4];
        BinaryPrimitives.WriteInt32BigEndian(bytes, value);
        return bytes;
    }

    private static byte[] ServeProtocol(byte[] request) => request.Length switch
    {
        16 => Reply(0, request, [1, 2, 3, 4, 5, 6, 7, 8]),
        98 => Reply(1, request, Int(1800), Int(4), Int(9), [10, 0, 0, 1, 0x1A, 0xE1]),
        _ => Reply(2, request, Int(7), Int(30), Int(2)),
    };

    private Uri AnnounceUrl() => new(
        $"udp://127.0.0.1:{ServerPort}/announce?{InfoHashQuery}&peer_id=-qB5030-abcdefghijkl&port=51413&uploaded=100&downloaded=50&left=900&key=0A0B0C0D&numwant=80&event=started");

    private static UdpTrackerClient Client() => new([TimeSpan.FromMilliseconds(1000), TimeSpan.FromMilliseconds(1000)]);

    [Fact]
    public async Task Announces_and_translates_the_answer_like_an_http_tracker()
    {
        _ = Serve(ServeProtocol);

        var response = AnnounceResponse.Parse(await Client().RequestAsync(AnnounceUrl(), Profile, CancellationToken.None));

        Assert.Equal(1800, response.Interval);
        Assert.Equal(9, response.Seeders);
        Assert.Equal(4, response.Leechers);
        Assert.Equal("10.0.0.1:6881", Assert.Single(response.Peers).ToString());
    }

    [Fact]
    public async Task Sends_the_values_of_the_announce_in_the_binary_request()
    {
        _ = Serve(ServeProtocol);

        await Client().RequestAsync(AnnounceUrl(), Profile, CancellationToken.None);

        byte[] announce;
        lock (_received)
        {
            Assert.Equal(0x41727101980, BinaryPrimitives.ReadInt64BigEndian(_received[0]));
            announce = _received.Single(packet => packet.Length == 98);
        }

        Assert.Equal(new byte[] { 1, 2, 3, 4, 5, 6, 7, 8 }, announce[..8]);
        Assert.Equal(Enumerable.Range(1, 20).Select(i => (byte)i), announce[16..36]);
        Assert.Equal("-qB5030-abcdefghijkl", Encoding.ASCII.GetString(announce, 36, 20));
        Assert.Equal(50, BinaryPrimitives.ReadInt64BigEndian(announce.AsSpan(56)));
        Assert.Equal(900, BinaryPrimitives.ReadInt64BigEndian(announce.AsSpan(64)));
        Assert.Equal(100, BinaryPrimitives.ReadInt64BigEndian(announce.AsSpan(72)));
        Assert.Equal(2, BinaryPrimitives.ReadInt32BigEndian(announce.AsSpan(80)));
        Assert.Equal(0x0A0B0C0D, BinaryPrimitives.ReadInt32BigEndian(announce.AsSpan(88)));
        Assert.Equal(80, BinaryPrimitives.ReadInt32BigEndian(announce.AsSpan(92)));
        Assert.Equal(51413, BinaryPrimitives.ReadUInt16BigEndian(announce.AsSpan(96)));
    }

    [Fact]
    public async Task Scrapes()
    {
        _ = Serve(ServeProtocol);
        var infoHash = Enumerable.Range(1, 20).Select(i => (byte)i).ToArray();
        var url = new Uri($"udp://127.0.0.1:{ServerPort}/scrape?{InfoHashQuery}");

        var scrape = ScrapeResponse.Parse(await Client().RequestAsync(url, Profile, CancellationToken.None), infoHash);

        Assert.Equal(7, scrape.Seeders);
        Assert.Equal(2, scrape.Leechers);
        Assert.Equal(30, scrape.Downloaded);
    }

    [Fact]
    public async Task A_tracker_error_is_a_refusal()
    {
        _ = Serve(request => request.Length == 16
            ? Reply(0, request, [1, 2, 3, 4, 5, 6, 7, 8])
            : Reply(3, request, Encoding.UTF8.GetBytes("unknown torrent")));

        var response = AnnounceResponse.Parse(await Client().RequestAsync(AnnounceUrl(), Profile, CancellationToken.None));

        Assert.Equal("unknown torrent", response.FailureReason);
    }

    [Fact]
    public async Task Retries_when_a_packet_is_lost()
    {
        var first = true;
        _ = Serve(request =>
        {
            if (request.Length == 16 && first)
            {
                first = false;
                return null;
            }

            return ServeProtocol(request);
        });

        var reply = await Client().RequestAsync(AnnounceUrl(), Profile, CancellationToken.None);

        Assert.Equal(1800, AnnounceResponse.Parse(reply).Interval);
    }

    [Fact]
    public async Task Gives_up_when_nobody_answers()
    {
        _ = Serve(_ => null);

        var error = await Assert.ThrowsAsync<TrackerException>(() => Client().RequestAsync(AnnounceUrl(), Profile, CancellationToken.None));

        Assert.Contains("did not answer", error.Message);
    }

    [Fact]
    public async Task Ignores_answers_to_another_transaction()
    {
        _ = Serve(request =>
        {
            var reply = ServeProtocol(request);
            reply[7] ^= 0xFF;
            return reply;
        });

        await Assert.ThrowsAsync<TrackerException>(() => Client().RequestAsync(AnnounceUrl(), Profile, CancellationToken.None));
    }

    [Fact]
    public async Task A_peer_id_that_does_not_fit_in_twenty_bytes_is_explained()
    {
        var url = new Uri($"udp://127.0.0.1:{ServerPort}/announce?{InfoHashQuery}&peer_id=short&port=1");

        var error = await Assert.ThrowsAsync<TrackerException>(() => Client().RequestAsync(url, Profile, CancellationToken.None));

        Assert.Contains("peer_id", error.Message);
    }

    [Fact]
    public async Task The_dispatcher_picks_the_transport_from_the_scheme()
    {
        var http = new Recorder();
        var udp = new Recorder();
        var dispatcher = new TrackerClient(http, udp);

        await dispatcher.RequestAsync(new Uri("http://t.example/announce"), Profile, CancellationToken.None);
        await dispatcher.RequestAsync(new Uri("https://t.example/announce"), Profile, CancellationToken.None);
        await dispatcher.RequestAsync(new Uri("udp://t.example:80/announce"), Profile, CancellationToken.None);

        Assert.Equal(2, http.Count);
        Assert.Equal(1, udp.Count);
    }

    private sealed class Recorder : ITrackerClient
    {
        public int Count { get; private set; }

        public Task<BDictionary> RequestAsync(Uri url, ClientProfile profile, CancellationToken cancellationToken)
        {
            Count++;
            return Task.FromResult(new BDictionary(new Dictionary<string, BValue>()));
        }
    }
}
