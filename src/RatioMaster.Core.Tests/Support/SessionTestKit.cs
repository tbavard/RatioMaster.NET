using System.Diagnostics;
using System.Text;
using System.Text.RegularExpressions;
using RatioMaster.Core.Bencode;
using RatioMaster.Core.Clients;
using RatioMaster.Core.Engine;
using RatioMaster.Core.Torrents;
using RatioMaster.Core.Tracker;
using Microsoft.Extensions.Time.Testing;

namespace RatioMaster.Core.Tests.Support;

internal sealed partial class FakeTracker : ITrackerClient
{
    private readonly object _gate = new();
    private readonly List<Uri> _requests = [];

    public Func<Uri, BDictionary> Handler { get; set; } = _ => Reply();

    public IReadOnlyList<Uri> Requests
    {
        get
        {
            lock (_gate)
            {
                return _requests.ToList();
            }
        }
    }

    public IReadOnlyList<Uri> Announces => Requests.Where(url => !IsScrape(url)).ToList();

    public IReadOnlyList<string> Events => Announces.Select(EventOf).ToList();

    public static bool IsScrape(Uri url) => url.AbsolutePath.EndsWith("/scrape", StringComparison.Ordinal);

    public static string EventOf(Uri url) => EventParameter().Match(url.Query) is { Success: true } match ? match.Groups[1].Value : "none";

    [GeneratedRegex("event=(\\w+)")]
    private static partial Regex EventParameter();

    public static long Param(Uri url, string name) => long.Parse(Regex.Match(url.Query, $"[?&]{name}=(\\d+)").Groups[1].Value);

    public static BDictionary Reply(params (string Key, BValue Value)[] entries) =>
        new(entries.ToDictionary(entry => entry.Key, entry => entry.Value));

    /// <summary>
    /// The request is recorded once the handler has run, so a test that waits for N requests also sees what the
    /// handler decided for the last one.
    /// </summary>
    public Task<BDictionary> RequestAsync(Uri url, ClientProfile profile, CancellationToken cancellationToken)
    {
        try
        {
            return Task.FromResult(Handler(url));
        }
        catch (TrackerException ex)
        {
            return Task.FromException<BDictionary>(ex);
        }
        finally
        {
            lock (_gate)
            {
                _requests.Add(url);
            }
        }
    }
}

internal static class SessionTestKit
{
    private static readonly string[] FirstTracker = ["http://t.example/announce"];

    public static readonly ClientProfile Profile = new()
    {
        Name = "Test 1.0",
        DefNumWant = 50,
        Query = "info_hash={infohash}&peer_id={peerid}&port={port}&uploaded={uploaded}&downloaded={downloaded}&left={left}&key={key}&numwant={numwant}{event}",
    };

    public static TorrentMetadata CreateTorrent(long length = 1_000_000, params string[] extraTrackers)
    {
        var info = Encoding.Latin1.GetBytes($"d6:lengthi{length}e4:name1:a12:piece lengthi16384e6:pieces20:")
            .Concat(new byte[20])
            .Concat("e"u8.ToArray())
            .ToArray();
        var tiers = string.Concat(FirstTracker.Concat(extraTrackers).Select(url => $"l{url.Length}:{url}e"));
        var announceList = extraTrackers.Length == 0 ? string.Empty : $"13:announce-listl{tiers}e";
        var data = Encoding.Latin1.GetBytes($"d8:announce25:http://t.example/announce{announceList}4:info")
            .Concat(info)
            .Concat("e"u8.ToArray())
            .ToArray();
        return TorrentMetadata.Parse(data);
    }

    public static RatioSession CreateSession(FakeTracker tracker, FakeTimeProvider time, SessionSettings settings, long length = 1_000_000) =>
        new(CreateTorrent(length), Profile, new ClientIdentity("-TS0100-abc", "KEY1"), settings, tracker, time, new Random(1));

    public static async Task WaitUntilAsync(Func<bool> condition)
    {
        var watch = Stopwatch.StartNew();
        while (!condition())
        {
            if (watch.Elapsed > TimeSpan.FromSeconds(10))
            {
                throw new TimeoutException("Condition was not met in time.");
            }

            await Task.Delay(1);
        }
    }

    public static async Task StartAndWaitRunningAsync(RatioSession session)
    {
        session.Start();
        await WaitUntilAsync(() => session.Snapshot.State is SessionState.Running or SessionState.Faulted or SessionState.Stopped);
    }

    public static async Task AdvanceAsync(RatioSession session, FakeTimeProvider time, int seconds)
    {
        var target = session.Snapshot.Elapsed + TimeSpan.FromSeconds(seconds);
        for (var i = 0; i < seconds; i++)
        {
            var expected = session.Snapshot.Elapsed + TimeSpan.FromSeconds(1);
            time.Advance(TimeSpan.FromSeconds(1));
            await WaitUntilAsync(() => session.Snapshot.Elapsed >= expected);
        }

        Assert.Equal(target, session.Snapshot.Elapsed);
    }
}
