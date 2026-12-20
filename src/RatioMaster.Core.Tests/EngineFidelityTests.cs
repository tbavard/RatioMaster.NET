using System.Net;
using System.Net.Sockets;
using System.Text;
using System.Text.RegularExpressions;
using Microsoft.Extensions.Time.Testing;
using RatioMaster.Core.Clients;
using RatioMaster.Core.Engine;
using RatioMaster.Core.Net;
using RatioMaster.Core.Tests.Support;
using RatioMaster.Core.Tracker;
using static RatioMaster.Core.Tests.Support.SessionTestKit;

namespace RatioMaster.Core.Tests;

public partial class EngineFidelityTests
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
            Interval = 120,
            RequestScrape = false,
        };
        return tweak?.Invoke(settings) ?? settings;
    }

    private RatioSession Create(SessionSettings settings, ClientProfile? profile = null, params string[] extraTrackers) => new(
        CreateTorrent(1_000_000, extraTrackers),
        profile ?? Profile,
        new ClientIdentity("-TS0100-abc", "KEY1"),
        settings,
        _tracker,
        _time,
        new Random(1));

    private static string KeyOf(Uri url) => KeyParameter().Match(url.Query).Groups[1].Value;

    [GeneratedRegex("[?&]key=([^&]*)")]
    private static partial Regex KeyParameter();

    [Fact]
    public async Task A_completed_event_the_tracker_did_not_get_is_sent_again()
    {
        var failCompleted = true;
        _tracker.Handler = url => failCompleted && FakeTracker.EventOf(url) == "completed"
            ? throw new TrackerException("lost")
            : FakeTracker.Reply();
        await using var session = Create(Settings(s => s with { InitialPercentComplete = 0, DownloadRate = 600_000 }));
        await StartAndWaitRunningAsync(session);

        await AdvanceAsync(session, _time, 2);
        await WaitUntilAsync(() => _tracker.Announces.Count == 2);
        failCompleted = false;
        await AdvanceAsync(session, _time, 60);
        await WaitUntilAsync(() => _tracker.Announces.Count == 3);
        await AdvanceAsync(session, _time, 120);
        await WaitUntilAsync(() => _tracker.Announces.Count == 4);

        Assert.Equal(["started", "completed", "completed", "none"], _tracker.Events);
    }

    [Fact]
    public async Task A_torrent_complete_from_the_start_never_announces_completed()
    {
        await using var session = Create(Settings());
        await StartAndWaitRunningAsync(session);

        await AdvanceAsync(session, _time, 120);
        await WaitUntilAsync(() => _tracker.Announces.Count == 2);

        Assert.Equal(["started", "none"], _tracker.Events);
    }

    [Fact]
    public async Task After_a_failover_the_next_tracker_gets_its_own_started()
    {
        var down = false;
        _tracker.Handler = url => down && url.Host == "t.example" ? throw new TrackerException("down") : FakeTracker.Reply();
        await using var session = Create(Settings(), extraTrackers: "http://u.example/announce");
        await StartAndWaitRunningAsync(session);

        down = true;
        await AdvanceAsync(session, _time, 120);
        await WaitUntilAsync(() => _tracker.Announces.Count == 2);
        await AdvanceAsync(session, _time, 60);
        await WaitUntilAsync(() => _tracker.Announces.Count == 3);

        Assert.Equal(["t.example", "t.example", "u.example"], _tracker.Announces.Select(url => url.Host));
        Assert.Equal(["started", "none", "started"], _tracker.Events);
    }

    [Fact]
    public async Task Every_tracker_that_accepted_the_started_gets_the_stopped()
    {
        var down = false;
        _tracker.Handler = url => down && url.Host == "t.example" ? throw new TrackerException("down") : FakeTracker.Reply();
        var session = Create(Settings(), extraTrackers: "http://u.example/announce");
        await StartAndWaitRunningAsync(session);

        down = true;
        await AdvanceAsync(session, _time, 120);
        await WaitUntilAsync(() => _tracker.Announces.Count == 2);
        await AdvanceAsync(session, _time, 60);
        await WaitUntilAsync(() => _tracker.Announces.Count == 3);
        down = false;
        await session.StopAsync();

        var stopped = _tracker.Announces.Where(url => FakeTracker.EventOf(url) == "stopped").Select(url => url.Host);
        Assert.Equal(["t.example", "u.example"], stopped);
        Assert.Equal(SessionState.Stopped, session.Snapshot.State);
        await session.DisposeAsync();
    }

    [Fact]
    public async Task No_stopped_goes_to_a_tracker_that_never_accepted_the_started()
    {
        _tracker.Handler = _ => throw new TrackerException("down");
        var session = Create(Settings());
        await StartAndWaitRunningAsync(session);
        await WaitUntilAsync(() => _tracker.Announces.Count == 1);

        await session.StopAsync();

        Assert.Equal(["started"], _tracker.Events);
        Assert.Equal(SessionState.Stopped, session.Snapshot.State);
        await session.DisposeAsync();
    }

    [Fact]
    public async Task A_stopped_announce_that_throws_does_not_break_the_stop()
    {
        _tracker.Handler = url => FakeTracker.EventOf(url) == "stopped" ? throw new InvalidOperationException("boom") : FakeTracker.Reply();
        var session = Create(Settings());
        await StartAndWaitRunningAsync(session);

        await session.StopAsync();

        Assert.Equal(SessionState.Stopped, session.Snapshot.State);
        await session.DisposeAsync();
    }

    [Fact]
    public async Task The_tracker_id_is_sent_back_with_the_next_announces()
    {
        _tracker.Handler = _ => FakeTracker.Reply(("tracker id", new RatioMaster.Core.Bencode.BString("abc 1")));
        await using var session = Create(Settings());
        await StartAndWaitRunningAsync(session);

        await AdvanceAsync(session, _time, 120);
        await WaitUntilAsync(() => _tracker.Announces.Count == 2);

        Assert.DoesNotContain("trackerid", _tracker.Announces[0].OriginalString);
        Assert.EndsWith("&trackerid=abc%201", _tracker.Announces[1].OriginalString);
    }

    [Fact]
    public async Task Each_failure_in_a_row_doubles_the_wait_before_the_next_attempt()
    {
        _tracker.Handler = _ => throw new TrackerException("down");
        await using var session = Create(Settings());
        await StartAndWaitRunningAsync(session);

        await AdvanceAsync(session, _time, 60);
        await WaitUntilAsync(() => _tracker.Announces.Count == 2);

        await AdvanceAsync(session, _time, 119);
        Assert.Equal(2, _tracker.Announces.Count);

        await AdvanceAsync(session, _time, 1);
        await WaitUntilAsync(() => _tracker.Announces.Count == 3);
    }

    [Fact]
    public async Task A_refusal_waits_as_long_as_the_tracker_asks()
    {
        var refused = 0;
        _tracker.Handler = _ => refused++ == 1
            ? FakeTracker.Reply(("failure reason", new RatioMaster.Core.Bencode.BString("busy")), ("retry in", new RatioMaster.Core.Bencode.BInteger(3)))
            : FakeTracker.Reply();
        await using var session = Create(Settings(s => s with { IgnoreTrackerFailure = true }));
        await StartAndWaitRunningAsync(session);

        await AdvanceAsync(session, _time, 120);
        await WaitUntilAsync(() => _tracker.Announces.Count == 2);

        await AdvanceAsync(session, _time, 179);
        Assert.Equal(2, _tracker.Announces.Count);

        await AdvanceAsync(session, _time, 1);
        await WaitUntilAsync(() => _tracker.Announces.Count == 3);
    }

    [Fact]
    public async Task A_tracker_that_says_never_ends_the_session()
    {
        var calls = 0;
        _tracker.Handler = _ => calls++ == 0
            ? FakeTracker.Reply()
            : FakeTracker.Reply(("failure reason", new RatioMaster.Core.Bencode.BString("banned")), ("retry in", new RatioMaster.Core.Bencode.BString("never")));
        await using var session = Create(Settings());
        await StartAndWaitRunningAsync(session);

        await AdvanceAsync(session, _time, 120);
        await WaitUntilAsync(() => session.Snapshot.State == SessionState.Faulted);

        Assert.Equal("banned", session.Snapshot.LastError);
    }

    [Fact]
    public async Task Counters_start_with_the_first_tracker_answer()
    {
        var down = true;
        _tracker.Handler = _ => down ? throw new TrackerException("down") : FakeTracker.Reply();
        await using var session = Create(Settings());
        await StartAndWaitRunningAsync(session);

        await AdvanceAsync(session, _time, 10);
        Assert.Equal(0, session.Snapshot.Uploaded);

        down = false;
        await AdvanceAsync(session, _time, 50);
        await WaitUntilAsync(() => _tracker.Announces.Count == 2);
        await AdvanceAsync(session, _time, 3);

        Assert.Equal(16384 * 3, session.Snapshot.Uploaded);
    }

    [Fact]
    public async Task A_refusal_ignored_on_purpose_still_lets_the_counters_run()
    {
        _tracker.Handler = _ => FakeTracker.Reply(("failure reason", new RatioMaster.Core.Bencode.BString("no")));
        await using var session = Create(Settings(s => s with { IgnoreTrackerFailure = true }));
        await StartAndWaitRunningAsync(session);

        await AdvanceAsync(session, _time, 3);

        Assert.Equal(16384 * 3, session.Snapshot.Uploaded);
    }

    [Fact]
    public async Task A_client_that_rotates_its_key_sends_a_new_one_when_it_is_due()
    {
        var profile = new ClientProfile { Name = "Rotating", Query = Profile.Query, KeyTemplate = "$hex:8:false:true" };
        await using var session = Create(Settings(s => s with { Interval = 300, KeyRefresh = TimeSpan.FromMinutes(10) }), profile);
        await StartAndWaitRunningAsync(session);

        for (var announce = 2; announce <= 4; announce++)
        {
            await AdvanceAsync(session, _time, 300);
            await WaitUntilAsync(() => _tracker.Announces.Count == announce);
        }

        var keys = _tracker.Announces.Select(KeyOf).ToList();
        Assert.Equal(keys[0], keys[1]);
        Assert.NotEqual(keys[1], keys[2]);
        Assert.Matches("^[0-9A-F]{8}$", keys[2]);
        Assert.Equal(keys[2], keys[3]);
    }

    [Fact]
    public async Task Without_rotation_the_key_stays_the_same()
    {
        await using var session = Create(Settings(s => s with { Interval = 600 }));
        await StartAndWaitRunningAsync(session);

        await AdvanceAsync(session, _time, 600);
        await WaitUntilAsync(() => _tracker.Announces.Count == 2);

        Assert.All(_tracker.Announces, url => Assert.Equal("KEY1", KeyOf(url)));
    }

    [Fact]
    public async Task Without_a_port_the_client_port_range_is_used()
    {
        var profile = new ClientProfile { Name = "Ranged", Query = Profile.Query, PortRanges = "20000-20010" };
        await using var session = Create(Settings(s => s with { Port = 0 }), profile);

        Assert.InRange(session.Snapshot.Port, 20000, 20010);
        await Task.CompletedTask;
    }

    [Theory]
    [InlineData(0, 0, 1000, null)]
    [InlineData(500, 500, 1000, 50.0)]
    [InlineData(1, 999_999, 1_000_000, 0.0)]
    [InlineData(999_999, 1, 1_000_000, 99.99)]
    [InlineData(1000, 0, 1000, 100.0)]
    public void The_progress_to_resume_from_is_rounded_down(long downloaded, long left, long total, double? expected) =>
        Assert.Equal(expected, new SessionSnapshot { Downloaded = downloaded, Left = left, TotalSize = total }.ResumePercent);
}

public class PortRangesTests
{
    [Fact]
    public void Picks_only_inside_the_ranges()
    {
        var random = new Random(3);
        for (var i = 0; i < 2000; i++)
        {
            var port = PortRanges.Pick("10000-10002, 20000-20001", random);
            Assert.True(port is >= 10000 and <= 10002 or >= 20000 and <= 20001, port.ToString());
        }
    }

    [Theory]
    [InlineData("")]
    [InlineData("nonsense")]
    [InlineData("70000-80000")]
    public void Falls_back_to_any_unprivileged_port(string ranges)
    {
        var random = new Random(3);
        Assert.All(Enumerable.Range(0, 500), _ => Assert.InRange(PortRanges.Pick(ranges, random), 1025, 65534));
    }

    [Fact]
    public void Tells_whether_a_saved_port_still_fits()
    {
        Assert.True(PortRanges.Contains("10000-45099,45111-65535", 45111));
        Assert.False(PortRanges.Contains("10000-45099,45111-65535", 45100));
        Assert.True(PortRanges.Contains("", 51413));
    }
}

public class SharedPeerListenerTests
{
    private static readonly byte[] PeerA = Encoding.ASCII.GetBytes("-AA0100-aaaaaaaaaaaa");
    private static readonly byte[] PeerB = Encoding.ASCII.GetBytes("-BB0100-bbbbbbbbbbbb");

    private static byte[] Hash(byte seed) => [.. Enumerable.Range(0, 20).Select(i => (byte)(seed + i))];

    private static async Task<byte[]?> HandshakeAsync(int port, byte[] infoHash, bool sendPeerId = true)
    {
        using var client = new TcpClient();
        await client.ConnectAsync(IPAddress.Loopback, port);
        var stream = client.GetStream();
        var request = new byte[sendPeerId ? 68 : 48];
        request[0] = 19;
        Encoding.ASCII.GetBytes("BitTorrent protocol").CopyTo(request, 1);
        infoHash.CopyTo(request, 28);
        await stream.WriteAsync(request);

        var reply = new byte[68];
        using var timeout = new CancellationTokenSource(TimeSpan.FromSeconds(3));
        try
        {
            await stream.ReadExactlyAsync(reply, timeout.Token);
            return reply;
        }
        catch (Exception ex) when (ex is EndOfStreamException or OperationCanceledException or IOException)
        {
            return null;
        }
    }

    [Fact]
    public async Task Torrents_on_the_same_port_share_one_listener_and_keep_their_own_peer_id()
    {
        // Port 0 and the loopback address: a port probed then released, or bound on every address, can be taken by another test.
        using var a = PeerListener.Register(0, Hash(1), PeerA, IPAddress.Loopback)!;
        var port = a.Port;
        using var b = PeerListener.Register(port, Hash(50), PeerB);

        Assert.NotNull(b);
        Assert.Equal(port, b.Port);
        Assert.Equal(PeerA, (await HandshakeAsync(port, Hash(1)))![48..]);
        Assert.Equal(PeerB, (await HandshakeAsync(port, Hash(50)))![48..]);
        Assert.Null(await HandshakeAsync(port, Hash(99)));
    }

    [Fact]
    public async Task The_port_is_released_when_its_last_torrent_leaves()
    {
        var a = PeerListener.Register(0, Hash(1), PeerA, IPAddress.Loopback)!;
        var port = a.Port;
        var b = PeerListener.Register(port, Hash(50), PeerB)!;

        a.Dispose();
        Assert.Null(await HandshakeAsync(port, Hash(1)));
        Assert.NotNull(await HandshakeAsync(port, Hash(50)));

        b.Dispose();
        using var again = new TcpListener(IPAddress.Loopback, port);
        again.Start();
    }

    [Fact]
    public async Task The_answer_survives_a_peer_that_sends_more_than_its_handshake()
    {
        using var a = PeerListener.Register(0, Hash(1), PeerA, IPAddress.Loopback)!;
        for (var attempt = 0; attempt < 3; attempt++)
        {
            using var client = new TcpClient();
            await client.ConnectAsync(IPAddress.Loopback, a.Port);
            var stream = client.GetStream();
            var request = new byte[68 + 300];
            request[0] = 19;
            Encoding.ASCII.GetBytes("BitTorrent protocol").CopyTo(request, 1);
            Hash(1).CopyTo(request, 28);
            await stream.WriteAsync(request);

            // A busy peer reads later: an abrupt close would have reset the connection and lost the answer by then.
            await Task.Delay(300);
            var reply = new byte[68];
            using var timeout = new CancellationTokenSource(TimeSpan.FromSeconds(3));
            await stream.ReadExactlyAsync(reply, timeout.Token);

            Assert.Equal(PeerA, reply[48..]);
        }
    }

    [Fact]
    public async Task Answers_as_soon_as_the_info_hash_is_known()
    {
        using var a = PeerListener.Register(0, Hash(1), PeerA, IPAddress.Loopback)!;
        var port = a.Port;

        Assert.Equal(PeerA, (await HandshakeAsync(port, Hash(1), sendPeerId: false))![48..]);
    }
}
