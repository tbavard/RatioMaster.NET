using System.IO.Compression;
using System.Net;
using System.Net.Sockets;
using System.Text;
using Microsoft.Extensions.Time.Testing;
using RatioMaster.Core.Bencode;
using RatioMaster.Core.Clients;
using RatioMaster.Core.Engine;
using RatioMaster.Core.Net;
using RatioMaster.Core.Tests.Support;
using RatioMaster.Core.Tracker;
using static RatioMaster.Core.Tests.Support.SessionTestKit;

namespace RatioMaster.Core.Tests;

public class SessionHardeningTests
{
    private readonly FakeTracker _tracker = new();
    private readonly FakeTimeProvider _time = new();

    private static SessionSettings Settings(Func<SessionSettings, SessionSettings>? tweak = null)
    {
        var settings = new SessionSettings
        {
            Port = 51413,
            UploadRate = 16384,
            DownloadRate = 0,
            InitialPercentComplete = 100,
            Interval = 60,
            RequestScrape = false,
        };
        return tweak?.Invoke(settings) ?? settings;
    }

    private RatioSession Create(SessionSettings settings, params string[] extraTrackers) => new(
        CreateTorrent(1_000_000, extraTrackers),
        Profile,
        new ClientIdentity("-TS0100-abc", "KEY1"),
        settings,
        _tracker,
        _time,
        new Random(1));

    private static BDictionary Swarm(long seeders, long leechers, long? interval = null) =>
        interval is { } value
            ? FakeTracker.Reply(("complete", new BInteger(seeders)), ("incomplete", new BInteger(leechers)), ("interval", new BInteger(value)))
            : FakeTracker.Reply(("complete", new BInteger(seeders)), ("incomplete", new BInteger(leechers)));

    [Fact]
    public async Task An_unexpected_error_faults_the_session_instead_of_dying_silently()
    {
        _tracker.Handler = _ => throw new InvalidOperationException("unexpected");
        await using var session = Create(Settings());

        await StartAndWaitRunningAsync(session);

        Assert.Equal(SessionState.Faulted, session.Snapshot.State);
        Assert.Equal("unexpected", session.Snapshot.LastError);
        await session.StopAsync();
    }

    [Fact]
    public async Task A_subscriber_that_throws_does_not_break_the_session()
    {
        var healthy = 0;
        await using var session = Create(Settings());
        session.SnapshotChanged += _ => throw new InvalidOperationException("bad subscriber");
        session.SnapshotChanged += _ => Interlocked.Increment(ref healthy);

        await StartAndWaitRunningAsync(session);
        await AdvanceAsync(session, _time, 3);

        Assert.Equal(SessionState.Running, session.Snapshot.State);
        Assert.True(Volatile.Read(ref healthy) > 3);
    }

    [Theory]
    [InlineData(70000)]
    [InlineData(-5)]
    public async Task An_impossible_port_is_replaced_by_a_random_one(int port)
    {
        await using var session = Create(Settings(s => s with { Port = port }));

        Assert.InRange(session.Snapshot.Port, 1025, 65534);
        await Task.CompletedTask;
    }

    [Fact]
    public async Task An_invalid_local_address_does_not_prevent_the_announce()
    {
        var profile = new ClientProfile { Name = "x", Query = "info_hash={infohash}&ip={localip}{event}" };
        await using var session = new RatioSession(
            CreateTorrent(),
            profile,
            new ClientIdentity("a", "b"),
            Settings(s => s with { LocalIp = "not an address with spaces" }),
            _tracker,
            _time,
            new Random(1));

        await StartAndWaitRunningAsync(session);

        Assert.Equal(SessionState.Running, session.Snapshot.State);
        Assert.Contains("ip=127.0.0.1", Assert.Single(_tracker.Announces).Query);
    }

    [Fact]
    public async Task A_refusal_after_a_working_start_is_retried_before_the_session_gives_up()
    {
        var refuse = false;
        _tracker.Handler = _ => refuse ? FakeTracker.Reply(("failure reason", new BString("overloaded"))) : FakeTracker.Reply();
        await using var session = Create(Settings());
        await StartAndWaitRunningAsync(session);

        refuse = true;
        for (var attempt = 1; attempt <= 4; attempt++)
        {
            await AdvanceAsync(session, _time, 60);
            await WaitUntilAsync(() => _tracker.Announces.Count == 1 + attempt);
            Assert.Equal(SessionState.Running, session.Snapshot.State);
        }

        await AdvanceAsync(session, _time, 60);
        await WaitUntilAsync(() => session.Snapshot.State == SessionState.Faulted);

        Assert.Equal("overloaded", session.Snapshot.LastError);
    }

    [Fact]
    public async Task A_success_resets_the_count_of_refusals()
    {
        var refuse = false;
        _tracker.Handler = _ => refuse ? FakeTracker.Reply(("failure reason", new BString("busy"))) : FakeTracker.Reply();
        await using var session = Create(Settings());
        await StartAndWaitRunningAsync(session);

        for (var round = 0; round < 3; round++)
        {
            refuse = true;
            for (var i = 0; i < 3; i++)
            {
                await AdvanceAsync(session, _time, 60);
                await WaitUntilAsync(() => _tracker.Announces.Count > 0);
            }

            refuse = false;
            await AdvanceAsync(session, _time, 60);
        }

        Assert.Equal(SessionState.Running, session.Snapshot.State);
    }

    [Fact]
    public async Task A_long_stall_credits_only_a_few_seconds_of_transfer()
    {
        await using var session = Create(Settings(s => s with { Interval = 7200 }));
        await StartAndWaitRunningAsync(session);

        _time.Advance(TimeSpan.FromHours(1));
        await WaitUntilAsync(() => session.Snapshot.Elapsed >= TimeSpan.FromHours(1));

        Assert.Equal(16384L * 5, session.Snapshot.Uploaded);
        Assert.Equal(TimeSpan.FromHours(1), session.Snapshot.Elapsed);
    }

    [Theory]
    [InlineData(7200, 7200)]
    [InlineData(100000, 14400)]
    [InlineData(10, 60)]
    public async Task The_interval_asked_by_the_tracker_is_honored_within_bounds(long asked, int expected)
    {
        _tracker.Handler = _ => Swarm(1, 1, asked);
        await using var session = Create(Settings());

        await StartAndWaitRunningAsync(session);

        Assert.Equal(expected, session.Snapshot.Interval);
    }

    [Fact]
    public async Task While_leeching_our_own_peer_is_not_taken_for_a_leecher()
    {
        _tracker.Handler = _ => Swarm(3, 1);
        await using var session = Create(Settings(s => s with { InitialPercentComplete = 0, DownloadRate = 1000 }));
        await StartAndWaitRunningAsync(session);

        await AdvanceAsync(session, _time, 5);

        Assert.Equal(0, session.Snapshot.Uploaded);
    }

    [Fact]
    public async Task While_leeching_a_second_leecher_keeps_the_upload_going()
    {
        _tracker.Handler = _ => Swarm(3, 2);
        await using var session = Create(Settings(s => s with { InitialPercentComplete = 0, DownloadRate = 1000 }));
        await StartAndWaitRunningAsync(session);

        await AdvanceAsync(session, _time, 5);

        Assert.Equal(16384 * 5, session.Snapshot.Uploaded);
    }

    [Fact]
    public async Task When_a_tracker_does_not_answer_the_next_attempt_goes_to_the_next_tracker()
    {
        _tracker.Handler = url => url.Host == "t.example" ? throw new TrackerException("down") : FakeTracker.Reply();
        await using var session = Create(Settings(s => s with { Interval = 120 }), "http://u.example/announce");
        await StartAndWaitRunningAsync(session);

        await AdvanceAsync(session, _time, 60);
        await WaitUntilAsync(() => _tracker.Announces.Count == 2);

        Assert.Equal(["t.example", "u.example"], _tracker.Announces.Select(url => url.Host));
        Assert.Equal(["started", "started"], _tracker.Events);

        await AdvanceAsync(session, _time, 120);
        await WaitUntilAsync(() => _tracker.Announces.Count == 3);
        Assert.Equal("u.example", _tracker.Announces[2].Host);
        Assert.Null(session.Snapshot.LastError);
    }

    [Fact]
    public async Task A_single_tracker_is_retried_not_skipped()
    {
        _tracker.Handler = _ => throw new TrackerException("down");
        await using var session = Create(Settings(s => s with { Interval = 120 }));
        await StartAndWaitRunningAsync(session);

        await AdvanceAsync(session, _time, 60);
        await WaitUntilAsync(() => _tracker.Announces.Count == 2);

        Assert.All(_tracker.Announces, url => Assert.Equal("t.example", url.Host));
    }
}

public sealed class TrackerAnswerLimitTests
{
    private static HttpTrackerClient Create(Func<HttpRequestMessage, HttpResponseMessage> respond) => new(new StubHandler(respond));

    private static Task<BDictionary> Ask(HttpTrackerClient client) =>
        client.RequestAsync(new Uri("http://t.example/announce"), new ClientProfile { Name = "x" }, CancellationToken.None);

    [Fact]
    public async Task An_oversized_answer_is_refused_without_reading_it_all()
    {
        using var client = Create(_ => StubHandler.Bytes(new byte[5 * 1024 * 1024]));

        var error = await Assert.ThrowsAsync<TrackerException>(() => Ask(client));

        Assert.Contains("too large", error.Message);
    }

    [Fact]
    public async Task A_compression_bomb_is_refused()
    {
        using var packed = new MemoryStream();
        using (var gzip = new GZipStream(packed, CompressionLevel.SmallestSize, leaveOpen: true))
        {
            gzip.Write(new byte[40 * 1024 * 1024]);
        }

        var bomb = packed.ToArray();
        Assert.True(bomb.Length < 200 * 1024);
        using var client = Create(_ =>
        {
            var response = StubHandler.Bytes(bomb);
            response.Content.Headers.ContentEncoding.Add("gzip");
            return response;
        });

        var error = await Assert.ThrowsAsync<TrackerException>(() => Ask(client));

        Assert.Contains("too large", error.Message);
    }

    [Fact]
    public async Task A_normal_compressed_answer_still_works()
    {
        using var packed = new MemoryStream();
        using (var gzip = new GZipStream(packed, CompressionMode.Compress, leaveOpen: true))
        {
            gzip.Write("d8:completei7ee"u8);
        }

        using var client = Create(_ =>
        {
            var response = StubHandler.Bytes(packed.ToArray());
            response.Content.Headers.ContentEncoding.Add("gzip");
            return response;
        });

        Assert.Equal(7, (await Ask(client)).GetInteger("complete"));
    }

    [Fact]
    public async Task An_unreadable_answer_gets_a_plain_message()
    {
        using var client = Create(_ => StubHandler.Bytes("<html>nope</html>"u8.ToArray()));

        var error = await Assert.ThrowsAsync<TrackerException>(() => Ask(client));

        Assert.Equal("The tracker answered 200 with something RatioMaster cannot read.", error.Message);
    }
}

public class PeerListenerResilienceTests
{
    [Fact]
    public async Task Many_idle_connections_do_not_stop_the_listener_from_answering_later()
    {
        var infoHash = Enumerable.Range(1, 20).Select(i => (byte)i).ToArray();
        using var listener = PeerListener.TryStart(0, infoHash, Encoding.ASCII.GetBytes("-TS0100-abcdefghijkl"), IPAddress.Loopback)!;

        var idle = new List<TcpClient>();
        try
        {
            for (var i = 0; i < 100; i++)
            {
                var client = new TcpClient();
                await client.ConnectAsync(IPAddress.Loopback, listener.Port);
                idle.Add(client);
            }

            await Task.Delay(1800);

            using var peer = new TcpClient();
            await peer.ConnectAsync(IPAddress.Loopback, listener.Port);
            var stream = peer.GetStream();
            var handshake = new byte[68];
            handshake[0] = 19;
            Encoding.ASCII.GetBytes("BitTorrent protocol").CopyTo(handshake, 1);
            infoHash.CopyTo(handshake, 28);
            await stream.WriteAsync(handshake);

            var reply = new byte[68];
            using var timeout = new CancellationTokenSource(TimeSpan.FromSeconds(5));
            await stream.ReadExactlyAsync(reply, timeout.Token);

            Assert.Equal(infoHash, reply[28..48]);
        }
        finally
        {
            idle.ForEach(client => client.Dispose());
        }
    }
}
