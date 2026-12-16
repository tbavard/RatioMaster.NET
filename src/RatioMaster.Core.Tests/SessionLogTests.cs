using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Time.Testing;
using RatioMaster.Core.Bencode;
using RatioMaster.Core.Clients;
using RatioMaster.Core.Engine;
using RatioMaster.Core.Tests.Support;
using RatioMaster.Core.Tracker;
using static RatioMaster.Core.Tests.Support.SessionTestKit;

namespace RatioMaster.Core.Tests;

internal sealed class ListLogger : ILogger
{
    private readonly object _gate = new();
    private readonly List<(LogLevel Level, string Message)> _lines = [];

    public IReadOnlyList<(LogLevel Level, string Message)> Lines
    {
        get
        {
            lock (_gate)
            {
                return _lines.ToList();
            }
        }
    }

    public IDisposable? BeginScope<TState>(TState state)
        where TState : notnull => null;

    public bool IsEnabled(LogLevel logLevel) => true;

    public void Log<TState>(LogLevel logLevel, EventId eventId, TState state, Exception? exception, Func<TState, Exception?, string> formatter)
    {
        lock (_gate)
        {
            _lines.Add((logLevel, formatter(state, exception)));
        }
    }
}

public class SessionLogTests
{
    private readonly FakeTracker _tracker = new();
    private readonly FakeTimeProvider _time = new();
    private readonly ListLogger _log = new();

    private RatioSession Create(SessionSettings? settings = null) => new(
        CreateTorrent(5_000_000_000),
        Profile,
        new ClientIdentity("-TS0100-abc", "KEY1"),
        settings ?? new SessionSettings { Port = 51413, UploadRate = 16384, DownloadRate = 0, InitialPercentComplete = 100, Interval = 60, RequestScrape = false },
        _tracker,
        _time,
        new Random(1),
        _log);

    private static BDictionary Swarm(long seeders, long leechers) =>
        FakeTracker.Reply(("complete", new BInteger(seeders)), ("incomplete", new BInteger(leechers)));

    private string[] Messages => [.. _log.Lines.Select(line => line.Message)];

    [Fact]
    public async Task A_successful_announce_reports_the_counters_the_swarm_and_the_next_announce()
    {
        _tracker.Handler = _ => Swarm(1234, 56);
        await using var session = Create();

        await StartAndWaitRunningAsync(session);

        var line = Assert.Single(Messages, message => message.StartsWith("Announce (started)", StringComparison.Ordinal));
        Assert.Equal("Announce (started) ok · uploaded 0 B · downloaded 4.66 GB · 1234 seeders / 56 leechers · next in 01:00", line);
    }

    [Fact]
    public async Task A_regular_announce_is_called_regular_and_shows_the_uploaded_amount()
    {
        _tracker.Handler = _ => Swarm(2, 1);
        await using var session = Create();
        await StartAndWaitRunningAsync(session);

        await AdvanceAsync(session, _time, 60);
        await WaitUntilAsync(() => Messages.Any(message => message.StartsWith("Announce (regular)", StringComparison.Ordinal)));

        var line = Messages.First(message => message.StartsWith("Announce (regular)", StringComparison.Ordinal));
        Assert.Contains("uploaded 960.00 KB", line);
        Assert.DoesNotContain("None", line);
    }

    [Fact]
    public async Task The_swarm_is_left_out_when_the_tracker_does_not_tell()
    {
        await using var session = Create();

        await StartAndWaitRunningAsync(session);

        var line = Assert.Single(Messages, message => message.StartsWith("Announce (started)", StringComparison.Ordinal));
        Assert.DoesNotContain("seeders", line);
    }

    [Fact]
    public async Task Stopping_reports_a_stopped_announce_without_a_next_announce()
    {
        _tracker.Handler = _ => Swarm(5, 5);
        var session = Create();
        await StartAndWaitRunningAsync(session);

        await session.StopAsync();

        var line = Assert.Single(Messages, message => message.StartsWith("Announce (stopped)", StringComparison.Ordinal));
        Assert.DoesNotContain("next in", line);
        await session.DisposeAsync();
    }

    [Fact]
    public async Task A_network_failure_names_the_announce_and_is_a_warning()
    {
        _tracker.Handler = _ => throw new TrackerException("unreachable");
        await using var session = Create();

        await StartAndWaitRunningAsync(session);

        var warning = Assert.Single(_log.Lines, line => line.Level == LogLevel.Warning);
        Assert.Equal("Announce (started) failed: unreachable", warning.Message);
        Assert.DoesNotContain(Messages, message => message.Contains(" ok ", StringComparison.Ordinal));
    }

    [Fact]
    public async Task A_refusal_quotes_the_reason_of_the_tracker()
    {
        _tracker.Handler = _ => FakeTracker.Reply(("failure reason", new BString("Torrent is not registered")));
        await using var session = Create();

        await StartAndWaitRunningAsync(session);

        var warning = Assert.Single(_log.Lines, line => line.Level == LogLevel.Warning);
        Assert.Equal("Announce (started) refused by the tracker: Torrent is not registered", warning.Message);
    }
}
