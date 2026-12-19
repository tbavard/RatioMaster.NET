using Microsoft.Extensions.Time.Testing;
using RatioMaster.Core.Bencode;
using RatioMaster.Core.Engine;
using RatioMaster.Core.Tests.Support;
using RatioMaster.Core.Tracker;
using static RatioMaster.Core.Tests.Support.SessionTestKit;

namespace RatioMaster.Core.Tests;

public class RatioSessionTests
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

    private static BDictionary Swarm(long seeders, long leechers, long? interval = null)
    {
        var entries = new List<(string, BValue)> { ("complete", new BInteger(seeders)), ("incomplete", new BInteger(leechers)) };
        if (interval is { } value)
        {
            entries.Add(("interval", new BInteger(value)));
        }

        return FakeTracker.Reply([.. entries]);
    }

    [Fact]
    public async Task Start_announces_started_and_becomes_running()
    {
        await using var session = CreateSession(_tracker, _time, Settings());

        await StartAndWaitRunningAsync(session);

        Assert.Equal(SessionState.Running, session.Snapshot.State);
        Assert.Equal(["started"], _tracker.Events);
        Assert.Equal(51413, FakeTracker.Param(_tracker.Announces[0], "port"));
    }

    [Fact]
    public async Task Counters_advance_every_second()
    {
        await using var session = CreateSession(_tracker, _time, Settings());
        await StartAndWaitRunningAsync(session);

        await AdvanceAsync(session, _time, 10);

        Assert.Equal(16384 * 10, session.Snapshot.Uploaded);
        Assert.Equal(TimeSpan.FromSeconds(10), session.Snapshot.Elapsed);
    }

    [Fact]
    public async Task Announces_again_after_the_interval_with_current_counters()
    {
        await using var session = CreateSession(_tracker, _time, Settings());
        await StartAndWaitRunningAsync(session);

        await AdvanceAsync(session, _time, 60);
        await WaitUntilAsync(() => _tracker.Announces.Count == 2);

        Assert.Equal(["started", "none"], _tracker.Events);
        Assert.Equal(16384L * 60, FakeTracker.Param(_tracker.Announces[1], "uploaded"));
    }

    [Fact]
    public async Task Tracker_interval_replaces_the_configured_one_within_bounds()
    {
        _tracker.Handler = _ => Swarm(5, 5, interval: 120);
        await using var session = CreateSession(_tracker, _time, Settings());
        await StartAndWaitRunningAsync(session);

        await AdvanceAsync(session, _time, 60);

        Assert.Single(_tracker.Announces);
        Assert.Equal(120, session.Snapshot.Interval);
    }

    [Fact]
    public async Task Manual_announce_is_sent_at_the_next_tick()
    {
        await using var session = CreateSession(_tracker, _time, Settings(s => s with { Interval = 600 }));
        await StartAndWaitRunningAsync(session);
        await AdvanceAsync(session, _time, 60);

        Assert.True(session.RequestAnnounce());
        await AdvanceAsync(session, _time, 1);
        await WaitUntilAsync(() => _tracker.Announces.Count == 2);

        Assert.Equal("none", _tracker.Events[1]);
    }

    [Fact]
    public async Task Manual_announce_is_refused_during_the_first_minute_after_an_announce()
    {
        await using var session = CreateSession(_tracker, _time, Settings(s => s with { Interval = 600 }));
        await StartAndWaitRunningAsync(session);
        await AdvanceAsync(session, _time, 30);

        Assert.False(session.RequestAnnounce());
        await AdvanceAsync(session, _time, 5);

        Assert.Single(_tracker.Announces);
        Assert.Equal(TimeSpan.FromSeconds(25), session.ManualAnnounceWait);
        Assert.Equal(TimeSpan.FromSeconds(25), session.Snapshot.UntilManualAnnounce);
    }

    [Fact]
    public async Task The_wait_counts_down_and_manual_announce_opens_after_a_minute()
    {
        await using var session = CreateSession(_tracker, _time, Settings(s => s with { Interval = 600 }));
        await StartAndWaitRunningAsync(session);

        Assert.Equal(TimeSpan.FromSeconds(60), session.Snapshot.UntilManualAnnounce);
        await AdvanceAsync(session, _time, 59);
        Assert.Equal(TimeSpan.FromSeconds(1), session.Snapshot.UntilManualAnnounce);
        await AdvanceAsync(session, _time, 1);
        Assert.Equal(TimeSpan.Zero, session.Snapshot.UntilManualAnnounce);
        Assert.True(session.RequestAnnounce());
    }

    [Fact]
    public async Task An_announce_of_any_kind_restarts_the_wait()
    {
        await using var session = CreateSession(_tracker, _time, Settings(s => s with { Interval = 600 }));
        await StartAndWaitRunningAsync(session);
        await AdvanceAsync(session, _time, 60);
        Assert.True(session.RequestAnnounce());
        await AdvanceAsync(session, _time, 1);
        await WaitUntilAsync(() => _tracker.Announces.Count == 2);

        Assert.False(session.RequestAnnounce());
        Assert.True(session.Snapshot.UntilManualAnnounce > TimeSpan.FromSeconds(55));
    }

    [Fact]
    public async Task The_minimum_interval_of_the_tracker_is_respected()
    {
        _tracker.Handler = _ => FakeTracker.Reply(("interval", new BInteger(600)), ("min interval", new BInteger(300)));
        await using var session = CreateSession(_tracker, _time, Settings(s => s with { Interval = 600 }));
        await StartAndWaitRunningAsync(session);

        await AdvanceAsync(session, _time, 120);

        Assert.False(session.RequestAnnounce());
        Assert.Equal(TimeSpan.FromSeconds(180), session.ManualAnnounceWait);

        await AdvanceAsync(session, _time, 180);
        Assert.True(session.RequestAnnounce());
    }

    [Fact]
    public async Task A_failed_announce_also_restarts_the_wait()
    {
        _tracker.Handler = _ => throw new TrackerException("down");
        await using var session = CreateSession(_tracker, _time, Settings(s => s with { Interval = 600 }));
        await StartAndWaitRunningAsync(session);
        await AdvanceAsync(session, _time, 10);

        Assert.False(session.RequestAnnounce());
        Assert.Equal(TimeSpan.FromSeconds(50), session.ManualAnnounceWait);
    }

    [Fact]
    public async Task Stops_once_the_ratio_over_all_runs_is_reached()
    {
        // A complete 1 000 000-byte torrent that already sent 900 000 bytes in earlier runs: ratio 1 after 100 000 more.
        await using var session = CreateSession(
            _tracker,
            _time,
            Settings(s => s with
            {
                UploadRate = 50_000,
                PriorUploaded = 900_000,
                StopCondition = new StopCondition(StopKind.RatioAbove, 1),
            }));
        await StartAndWaitRunningAsync(session);

        await AdvanceAsync(session, _time, 1);
        Assert.Equal(SessionState.Running, session.Snapshot.State);

        _time.Advance(TimeSpan.FromSeconds(1));
        await WaitUntilAsync(() => session.Snapshot.State == SessionState.Stopped);

        Assert.True(session.Snapshot.StopConditionMet);
        Assert.Equal(1_000_000, session.Snapshot.AllTimeUploaded);
        Assert.Equal(1.0, session.Snapshot.AllTimeRatio);
        Assert.Equal("stopped", _tracker.Events[^1]);
    }

    [Fact]
    public void The_ratio_over_all_runs_adds_the_earlier_runs()
    {
        var snapshot = new SessionSnapshot { TotalSize = 400 * 1024, Uploaded = 200 * 1024, PriorUploaded = 600 * 1024, PriorDownloaded = 0 };

        Assert.Equal(2.0, snapshot.AllTimeRatio);
        Assert.Equal(0.5, snapshot.Ratio);
        Assert.False(new StopCondition(StopKind.RatioAbove, 0).IsMet(snapshot));
        Assert.True(new StopCondition(StopKind.RatioAbove, 2).IsMet(snapshot));
    }

    [Fact]
    public async Task Stop_sends_the_stopped_event()
    {
        var session = CreateSession(_tracker, _time, Settings());
        await StartAndWaitRunningAsync(session);

        await session.StopAsync();

        Assert.Equal(SessionState.Stopped, session.Snapshot.State);
        Assert.Equal(["started", "stopped"], _tracker.Events);
        await session.DisposeAsync();
    }

    [Fact]
    public async Task Completed_is_announced_once_when_the_download_finishes()
    {
        await using var session = CreateSession(
            _tracker,
            _time,
            Settings(s => s with { InitialPercentComplete = 0, DownloadRate = 600 }),
            length: 1000);
        await StartAndWaitRunningAsync(session);

        await AdvanceAsync(session, _time, 5);
        await WaitUntilAsync(() => _tracker.Announces.Count >= 2);

        Assert.Equal(["started", "completed"], _tracker.Events);
        Assert.Equal(0, session.Snapshot.Left);
        Assert.Equal(100, session.Snapshot.PercentComplete);
    }

    [Fact]
    public async Task Tracker_failure_faults_the_session_without_a_stopped_announce()
    {
        _tracker.Handler = _ => FakeTracker.Reply(("failure reason", new BString("not registered")));
        await using var session = CreateSession(_tracker, _time, Settings());

        await StartAndWaitRunningAsync(session);

        Assert.Equal(SessionState.Faulted, session.Snapshot.State);
        Assert.Equal("not registered", session.Snapshot.LastError);
        Assert.Equal(["started"], _tracker.Events);
    }

    [Fact]
    public async Task Tracker_failure_can_be_ignored()
    {
        _tracker.Handler = _ => FakeTracker.Reply(("failure reason", new BString("busy")));
        await using var session = CreateSession(_tracker, _time, Settings(s => s with { IgnoreTrackerFailure = true }));

        await StartAndWaitRunningAsync(session);

        Assert.Equal(SessionState.Running, session.Snapshot.State);
        Assert.Equal("busy", session.Snapshot.LastError);
    }

    [Fact]
    public async Task Network_errors_do_not_end_the_session_and_nothing_is_counted_before_an_answer()
    {
        _tracker.Handler = _ => throw new TrackerException("unreachable");
        await using var session = CreateSession(_tracker, _time, Settings());

        await StartAndWaitRunningAsync(session);
        await AdvanceAsync(session, _time, 3);

        Assert.Equal(SessionState.Running, session.Snapshot.State);
        Assert.Equal("unreachable", session.Snapshot.LastError);
        Assert.Equal(0, session.Snapshot.Uploaded);
    }

    [Fact]
    public async Task A_failed_start_is_retried_after_a_minute_with_the_started_event()
    {
        var down = true;
        _tracker.Handler = _ => down ? throw new TrackerException("down") : FakeTracker.Reply();
        await using var session = CreateSession(_tracker, _time, Settings(s => s with { Interval = 120 }));
        await StartAndWaitRunningAsync(session);

        down = false;
        await AdvanceAsync(session, _time, 59);
        Assert.Single(_tracker.Announces);

        await AdvanceAsync(session, _time, 1);
        await WaitUntilAsync(() => _tracker.Announces.Count == 2);
        Assert.Equal(["started", "started"], _tracker.Events);
        Assert.Null(session.Snapshot.LastError);

        await AdvanceAsync(session, _time, 120);
        await WaitUntilAsync(() => _tracker.Announces.Count == 3);
        Assert.Equal("none", _tracker.Events[2]);
    }

    [Fact]
    public async Task A_tracker_error_that_is_ignored_is_retried_after_a_minute()
    {
        _tracker.Handler = _ => FakeTracker.Reply(("failure reason", new BString("busy")));
        await using var session = CreateSession(
            _tracker,
            _time,
            Settings(s => s with { Interval = 600, IgnoreTrackerFailure = true }));
        await StartAndWaitRunningAsync(session);

        await AdvanceAsync(session, _time, 60);
        await WaitUntilAsync(() => _tracker.Announces.Count == 2);

        Assert.Equal(["started", "started"], _tracker.Events);
    }

    [Fact]
    public async Task Upload_pauses_without_leechers_and_resumes_when_they_return()
    {
        var leechers = 0;
        _tracker.Handler = _ => Swarm(4, leechers);
        await using var session = CreateSession(_tracker, _time, Settings());
        await StartAndWaitRunningAsync(session);

        await AdvanceAsync(session, _time, 30);
        Assert.Equal(0, session.Snapshot.Uploaded);

        leechers = 3;
        await AdvanceAsync(session, _time, 30);
        await WaitUntilAsync(() => _tracker.Announces.Count == 2);
        await AdvanceAsync(session, _time, 10);

        Assert.True(session.Snapshot.Uploaded > 0);
        Assert.Equal(3, session.Snapshot.Leechers);
    }

    [Fact]
    public async Task Scrape_fills_the_swarm_when_the_announce_has_no_counts()
    {
        var hash = CreateTorrent().InfoHash;
        _tracker.Handler = url => FakeTracker.IsScrape(url)
            ? FakeTracker.Reply(("files", FakeTracker.Reply((System.Text.Encoding.Latin1.GetString(hash), FakeTracker.Reply(
                ("complete", new BInteger(9)), ("incomplete", new BInteger(2)), ("downloaded", new BInteger(40)))))))
            : FakeTracker.Reply();
        await using var session = CreateSession(_tracker, _time, Settings(s => s with { RequestScrape = true }));

        await StartAndWaitRunningAsync(session);

        Assert.Equal(9, session.Snapshot.Seeders);
        Assert.Equal(2, session.Snapshot.Leechers);
        Assert.Contains(_tracker.Requests, FakeTracker.IsScrape);
    }

    [Fact]
    public async Task Stop_condition_ends_the_session_by_itself()
    {
        await using var session = CreateSession(
            _tracker,
            _time,
            Settings(s => s with { StopCondition = new StopCondition(StopKind.AfterSeconds, 5) }));
        await StartAndWaitRunningAsync(session);

        await AdvanceAsync(session, _time, 5);
        await WaitUntilAsync(() => session.Snapshot.State == SessionState.Stopped);

        Assert.Equal(["started", "stopped"], _tracker.Events);
    }

    [Fact]
    public async Task Uploaded_condition_stops_once_exceeded()
    {
        await using var session = CreateSession(
            _tracker,
            _time,
            Settings(s => s with { UploadRate = 512 * 1024, StopCondition = new StopCondition(StopKind.UploadedAboveMiB, 1) }));
        await StartAndWaitRunningAsync(session);

        await AdvanceAsync(session, _time, 3);
        await WaitUntilAsync(() => session.Snapshot.State == SessionState.Stopped);

        Assert.Equal("stopped", _tracker.Events[^1]);
    }

    [Fact]
    public async Task Upload_variation_is_applied_every_second_within_its_range()
    {
        await using var session = CreateSession(
            _tracker,
            _time,
            Settings(s => s with { UploadRate = 1000 * 1024, UploadJitter = new RateJitter(100, 1000) }));
        await StartAndWaitRunningAsync(session);

        var deltas = new List<long>();
        var previous = session.Snapshot.Uploaded;
        for (var i = 0; i < 20; i++)
        {
            await AdvanceAsync(session, _time, 1);
            deltas.Add(session.Snapshot.Uploaded - previous);
            Assert.Equal(deltas[^1], session.Snapshot.ActualUploadRate);
            previous = session.Snapshot.Uploaded;
        }

        Assert.All(deltas, delta => Assert.InRange(delta, 1100L * 1024, 1999L * 1024));
        Assert.True(deltas.Distinct().Count() > 5, "the uploaded amount should differ from one second to the next");
    }

    [Fact]
    public async Task Rates_can_be_changed_while_running()
    {
        await using var session = CreateSession(_tracker, _time, Settings());
        await StartAndWaitRunningAsync(session);

        session.SetRates(1000, 0);
        await AdvanceAsync(session, _time, 2);

        Assert.Equal(2000, session.Snapshot.Uploaded);
        Assert.Equal(1000, session.Snapshot.UploadRate);
    }

    [Fact]
    public async Task Snapshots_are_published_to_subscribers()
    {
        var states = new List<SessionState>();
        var session = CreateSession(_tracker, _time, Settings());
        session.SnapshotChanged += snapshot =>
        {
            lock (states)
            {
                states.Add(snapshot.State);
            }
        };

        await StartAndWaitRunningAsync(session);
        await session.StopAsync();

        lock (states)
        {
            Assert.Equal(
                [SessionState.Starting, SessionState.Running, SessionState.Stopping, SessionState.Stopped],
                states.Distinct());
        }

        await session.DisposeAsync();
    }

    [Fact]
    public async Task A_session_cannot_be_started_twice()
    {
        await using var session = CreateSession(_tracker, _time, Settings());
        await StartAndWaitRunningAsync(session);

        Assert.Throws<InvalidOperationException>(session.Start);
    }

    [Fact]
    public void Stop_before_start_is_harmless()
    {
        var session = CreateSession(_tracker, _time, Settings());
        Assert.True(session.StopAsync().IsCompletedSuccessfully);
    }

    [Theory]
    [InlineData(StopKind.SeedersBelow, 10, 3, 5, true)]
    [InlineData(StopKind.SeedersBelow, 2, 3, 5, false)]
    [InlineData(StopKind.LeechersBelow, 10, 3, 5, true)]
    [InlineData(StopKind.LeechersBelow, 5, 3, 5, false)]
    [InlineData(StopKind.LeechersPerSeederBelow, 2, 3, 5, true)]
    [InlineData(StopKind.LeechersPerSeederBelow, 0.5, 3, 5, false)]
    [InlineData(StopKind.Never, 0, 3, 5, false)]
    public void Swarm_conditions(StopKind kind, double value, int seeders, int leechers, bool expected)
    {
        var snapshot = new SessionSnapshot { Seeders = seeders, Leechers = leechers };
        Assert.Equal(expected, new StopCondition(kind, value).IsMet(snapshot));
    }

    [Fact]
    public void Swarm_conditions_wait_for_known_counts()
    {
        var unknown = new SessionSnapshot();

        Assert.False(new StopCondition(StopKind.SeedersBelow, 10).IsMet(unknown));
        Assert.False(new StopCondition(StopKind.LeechersPerSeederBelow, 10).IsMet(unknown));
    }

    [Fact]
    public void Ratio_is_hidden_until_enough_has_been_downloaded()
    {
        Assert.Null(new SessionSnapshot { Downloaded = 50 * 1024, Uploaded = 1 }.Ratio);
        Assert.Equal(2.5, new SessionSnapshot { Downloaded = 200 * 1024, Uploaded = 500 * 1024 }.Ratio);
    }

    [Fact]
    public void Ratio_of_an_already_complete_torrent_uses_its_size()
    {
        var snapshot = new SessionSnapshot { Downloaded = 0, TotalSize = 400 * 1024, Uploaded = 1000 * 1024 };

        Assert.Equal(2.5, snapshot.Ratio);
        Assert.Null(new SessionSnapshot { Downloaded = 0, TotalSize = 50 * 1024, Uploaded = 1 }.Ratio);
    }

    [Fact]
    public async Task A_partly_complete_torrent_announces_what_is_missing_and_only_the_session_download()
    {
        await using var session = CreateSession(
            _tracker, _time, Settings() with { InitialPercentComplete = 25, DownloadRate = 1000, Interval = 60 });

        await StartAndWaitRunningAsync(session);
        await AdvanceAsync(session, _time, 60);
        await WaitUntilAsync(() => _tracker.Announces.Count == 2);

        // 25 % of 1 000 000 bytes holds 15 whole pieces of 16 KiB: only those count as done.
        var started = _tracker.Announces[0];
        Assert.Equal(0, FakeTracker.Param(started, "downloaded"));
        Assert.Equal(1_000_000 - (15 * 16384), FakeTracker.Param(started, "left"));

        var regular = _tracker.Announces[1];
        Assert.Equal(0, FakeTracker.Param(regular, "downloaded") % 16384);
        Assert.Equal(1_000_000 % 16384, FakeTracker.Param(regular, "left") % 16384);
        Assert.True(FakeTracker.Param(regular, "left") < FakeTracker.Param(started, "left"));
    }

    [Fact]
    public async Task A_complete_torrent_announces_nothing_downloaded_and_nothing_left()
    {
        await using var session = CreateSession(_tracker, _time, Settings() with { InitialPercentComplete = 100 });

        await StartAndWaitRunningAsync(session);

        var url = Assert.Single(_tracker.Announces);
        Assert.Equal(0, FakeTracker.Param(url, "downloaded"));
        Assert.Equal(0, FakeTracker.Param(url, "left"));
    }
}
