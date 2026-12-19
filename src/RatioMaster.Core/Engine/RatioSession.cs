using System.Net;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Logging.Abstractions;
using RatioMaster.Core.Clients;
using RatioMaster.Core.Net;
using RatioMaster.Core.Torrents;
using RatioMaster.Core.Tracker;

namespace RatioMaster.Core.Engine;

public sealed class RatioSession : IAsyncDisposable
{
    private const int MinInterval = 60;
    private const int MaxInterval = 3600;
    private static readonly TimeSpan Tick = TimeSpan.FromSeconds(1);
    private static readonly TimeSpan StopAnnounceTimeout = TimeSpan.FromSeconds(15);
    private const int MaxTrackerInterval = 4 * 3600;
    private const int MaxConsecutiveRefusals = 5;
    private static readonly TimeSpan MaxCreditedStep = TimeSpan.FromSeconds(5);
    private static readonly TimeSpan RetryDelay = TimeSpan.FromSeconds(60);
    private static readonly TimeSpan MaxRetryDelay = TimeSpan.FromMinutes(30);
    private static readonly TimeSpan ManualAnnounceCooldown = TimeSpan.FromSeconds(60);

    private readonly TorrentMetadata _torrent;
    private readonly ClientProfile _profile;
    private ClientIdentity _identity;
    private readonly SessionSettings _settings;
    private readonly ITrackerClient _tracker;
    private readonly TimeProvider _time;
    private readonly Random _random;
    private readonly ILogger _logger;
    private readonly TransferState _transfer;
    private readonly int _port;

    private CancellationTokenSource? _cts;
    private Task? _run;
    private volatile bool _announceRequested;
    private SessionState _state = SessionState.Idle;
    private TimeSpan _elapsed;
    private TimeSpan _sinceAnnounce;
    private TimeSpan _sinceAttempt;
    private int _trackerMinInterval;
    private int _interval;
    private int? _seeders;
    private int? _leechers;
    private string? _lastError;
    private IDisposable? _listener;

    // Trackers that accepted our "started": after a failover the next tracker gets its own.
    private readonly HashSet<string> _startedOn = new(StringComparer.Ordinal);

    // Counters only grow once a tracker has answered, as a real client has no peers before that.
    private bool _counting;
    private bool _completedPending;
    private TimeSpan _sinceKey;
    private int _consecutiveRefusals;
    private int _consecutiveFailures;
    private bool _stopConditionMet;
    private int _trackerIndex;

    // BEP 3: the "tracker id" each tracker gave, sent back to it.
    private readonly Dictionary<string, ReadOnlyMemory<byte>> _trackerIds = new(StringComparer.Ordinal);

    public RatioSession(
        TorrentMetadata torrent,
        ClientProfile profile,
        ClientIdentity identity,
        SessionSettings settings,
        ITrackerClient tracker,
        TimeProvider? timeProvider = null,
        Random? random = null,
        ILogger? logger = null)
    {
        _torrent = torrent;
        _profile = profile;
        _identity = identity;
        _settings = settings with
        {
            Port = settings.Port is > 0 and <= 65535 ? settings.Port : 0,
            LocalIp = IPAddress.TryParse(settings.LocalIp, out _) ? settings.LocalIp : "127.0.0.1",
        };
        _tracker = tracker;
        _time = timeProvider ?? TimeProvider.System;
        _random = random ?? Random.Shared;
        _logger = logger ?? NullLogger.Instance;

        _port = _settings.Port > 0 ? _settings.Port : PortRanges.Pick(profile.PortRanges, _random);
        _interval = Math.Clamp(settings.Interval, MinInterval, MaxInterval);
        _transfer = new TransferState(
            torrent.TotalLength,
            settings.InitialPercentComplete,
            settings.UploadRate,
            settings.DownloadRate,
            _random,
            torrent.PieceLength)
        {
            UploadJitter = settings.UploadJitter,
            DownloadJitter = settings.DownloadJitter,
        };

        Snapshot = BuildSnapshot();
    }

    public event Action<SessionSnapshot>? SnapshotChanged;

    public SessionSnapshot Snapshot { get; private set; }

    public void Start()
    {
        if (_run is not null)
        {
            throw new InvalidOperationException("The session was already started.");
        }

        _cts = new CancellationTokenSource();
        _run = Task.Run(() => RunAsync(_cts.Token));
    }

    public async Task StopAsync()
    {
        if (_run is null)
        {
            return;
        }

        await _cts!.CancelAsync().ConfigureAwait(false);
        await _run.ConfigureAwait(false);
    }

    /// <summary>
    /// How long a manual announce is still refused. It is at least a minute after the last attempt, and the minimum
    /// interval the tracker asked for when it gave one, because trackers punish clients that announce too often.
    /// </summary>
    public TimeSpan ManualAnnounceWait => RemainingManualWait();

    /// <summary>Asks for an announce at the next tick. Returns false, and does nothing, when it is too soon.</summary>
    public bool RequestAnnounce()
    {
        var wait = RemainingManualWait();
        if (wait > TimeSpan.Zero)
        {
            _logger.LogInformation("Announce now ignored: wait {Wait:mm\\:ss} more", wait);
            return false;
        }

        _announceRequested = true;
        return true;
    }

    public void SetRates(long uploadRate, long downloadRate)
    {
        _transfer.UploadRate = Math.Max(0, uploadRate);
        if (!_transfer.IsSeeding)
        {
            _transfer.DownloadRate = Math.Max(0, downloadRate);
        }
    }

    public async ValueTask DisposeAsync()
    {
        await StopAsync().ConfigureAwait(false);
        _cts?.Dispose();
    }

    private async Task RunAsync(CancellationToken cancellationToken)
    {
        SetState(SessionState.Starting);
        var announceStopped = true;
        try
        {
            if (!_transfer.HasPieces && _transfer.DownloadRate <= 0)
            {
                _logger.LogWarning("Nothing will be uploaded: the torrent has no complete piece yet and nothing is downloaded.");
            }

            StartListener();
            if (!await AnnounceAsync(AnnounceEvent.Started, cancellationToken).ConfigureAwait(false))
            {
                announceStopped = false;
                SetState(SessionState.Faulted);
                return;
            }

            using var timer = new PeriodicTimer(Tick, _time);
            var last = _time.GetTimestamp();
            SetState(SessionState.Running);

            while (await timer.WaitForNextTickAsync(cancellationToken).ConfigureAwait(false))
            {
                var delta = _time.GetElapsedTime(last);
                last = _time.GetTimestamp();
                _elapsed += delta;
                _sinceAnnounce += delta;
                _sinceAttempt += delta;
                _sinceKey += delta;

                var completed = _counting && _transfer.Advance(delta > MaxCreditedStep ? MaxCreditedStep : delta);
                _completedPending |= completed;
                Publish();

                if (_settings.StopCondition.IsMet(Snapshot))
                {
                    _logger.LogInformation("Stop condition reached ({Kind}).", _settings.StopCondition.Kind);
                    _stopConditionMet = true;
                    break;
                }

                if (completed && !await AnnounceAsync(AnnounceEvent.Completed, cancellationToken).ConfigureAwait(false))
                {
                    announceStopped = false;
                    SetState(SessionState.Faulted);
                    return;
                }

                if (_announceRequested || _sinceAnnounce.TotalSeconds >= _interval)
                {
                    _announceRequested = false;
                    RandomizeRates();
                    var regular = NextEvent();
                    if (!await AnnounceAsync(regular, cancellationToken).ConfigureAwait(false))
                    {
                        announceStopped = false;
                        SetState(SessionState.Faulted);
                        return;
                    }
                }
            }
        }
        catch (OperationCanceledException)
        {
        }
        catch (Exception ex) when (ex is not OutOfMemoryException)
        {
            _lastError = ex.Message;
            _logger.LogError("The session stopped because of an unexpected error: {Message}", ex.Message);
            announceStopped = false;
            SetState(SessionState.Faulted);
        }
        finally
        {
            _listener?.Dispose();
            _listener = null;
            if (announceStopped && _startedOn.Count > 0)
            {
                await SendStoppedAsync().ConfigureAwait(false);
            }
            else if (_state != SessionState.Faulted)
            {
                SetState(SessionState.Stopped);
            }
        }
    }

    private void StartListener()
    {
        if (!_settings.ListenForPeers)
        {
            return;
        }

        _listener = PeerListener.Register(_port, _torrent.InfoHash, PercentEncoding.Decode(_identity.PeerId));
        if (_listener is null)
        {
            _logger.LogWarning("Port {Port} is already in use, not listening for peers.", _port);
        }
        else
        {
            _logger.LogInformation("Listening for peers on port {Port}.", _port);
        }
    }

    /// <summary>Every tracker that accepted our "started" hears that we leave, and only those.</summary>
    private async Task SendStoppedAsync()
    {
        SetState(SessionState.Stopping);
        using var timeout = new CancellationTokenSource(StopAnnounceTimeout);
        foreach (var tracker in _torrent.Trackers.Where(t => _startedOn.Contains(t.OriginalString)).ToList())
        {
            try
            {
                await AnnounceAsync(AnnounceEvent.Stopped, timeout.Token, tracker).ConfigureAwait(false);
            }
            catch (OperationCanceledException)
            {
                _logger.LogWarning("The final 'stopped' announce timed out.");
                break;
            }
            catch (Exception ex) when (ex is not OutOfMemoryException)
            {
                _logger.LogWarning("The final 'stopped' announce failed: {Message}", ex.Message);
            }
        }

        SetState(SessionState.Stopped);
    }

    /// <summary>Returns false when the session must end because the tracker refused it.</summary>
    private async Task<bool> AnnounceAsync(AnnounceEvent announceEvent, CancellationToken cancellationToken, Uri? target = null)
    {
        _sinceAnnounce = TimeSpan.Zero;
        _sinceAttempt = TimeSpan.Zero;
        RefreshKeyIfDue(announceEvent);
        var trackerUri = target ?? CurrentTracker;
        var tracker = trackerUri.OriginalString;
        var parameters = new AnnounceParameters(
            trackerUri,
            _torrent.InfoHash,
            _identity,
            _port,
            _transfer.Uploaded,
            _transfer.Downloaded,
            _transfer.Left,
            _transfer.TotalSize,
            _settings.NumWant,
            announceEvent,
            _settings.LocalIp,
            _trackerIds.TryGetValue(tracker, out var trackerId) ? trackerId : null);

        var url = AnnounceUrlBuilder.BuildAnnounce(_profile, parameters);
        var label = Describe(announceEvent);
        _logger.LogDebug("Announce URL: {Url}", url);

        AnnounceResponse response;
        try
        {
            response = AnnounceResponse.Parse(await _tracker.RequestAsync(url, _profile, cancellationToken).ConfigureAwait(false));
        }
        catch (TrackerException ex)
        {
            _lastError = ex.Message;
            _logger.LogWarning("Announce ({Event}) failed: {Message}", label, ex.Message);
            if (announceEvent == AnnounceEvent.Stopped)
            {
                return true;
            }

            SwitchTracker();
            ScheduleRetry();
            Publish();
            return true;
        }

        if (response.IsFailure)
        {
            _lastError = response.FailureReason;
            _logger.LogWarning("Announce ({Event}) refused by the tracker: {Reason}", label, response.FailureReason);
            _consecutiveRefusals++;
            _counting |= _settings.IgnoreTrackerFailure;
            if (announceEvent == AnnounceEvent.Stopped)
            {
                return true;
            }

            if (response.RetryNever && !_settings.IgnoreTrackerFailure)
            {
                _logger.LogWarning("The tracker asks not to try again.");
                Publish();
                return false;
            }

            var asked = response.RetryIn
                ?? (response.Interval is { } refusalInterval ? TimeSpan.FromSeconds(refusalInterval) : null);
            ScheduleRetry(asked);
            Publish();
            return _settings.IgnoreTrackerFailure
                || (_startedOn.Count > 0 && announceEvent != AnnounceEvent.Started && _consecutiveRefusals < MaxConsecutiveRefusals);
        }

        _lastError = null;
        _consecutiveRefusals = 0;
        _consecutiveFailures = 0;
        _counting = true;
        if (response.TrackerId is { } newTrackerId)
        {
            _trackerIds[tracker] = newTrackerId;
        }

        if (announceEvent == AnnounceEvent.Started)
        {
            _startedOn.Add(tracker);
        }

        if (announceEvent == AnnounceEvent.Completed)
        {
            _completedPending = false;
        }
        if (response.WarningMessage is not null)
        {
            _logger.LogWarning("Tracker warning: {Message}", response.WarningMessage);
        }

        if (response.Interval is { } interval)
        {
            _interval = Math.Clamp(interval, MinInterval, MaxTrackerInterval);
        }

        if (response.MinInterval is { } minInterval)
        {
            _trackerMinInterval = Math.Clamp(minInterval, 0, MaxTrackerInterval);
        }

        if (response.Seeders is not null && response.Leechers is not null)
        {
            UpdateSwarm(response.Seeders, response.Leechers);
        }
        else if (announceEvent != AnnounceEvent.Stopped && _settings.RequestScrape)
        {
            await ScrapeAsync(cancellationToken).ConfigureAwait(false);
        }

        LogAnnounce(label, announceEvent);
        Publish();
        return true;
    }

    private Uri CurrentTracker => _torrent.Trackers[_trackerIndex % _torrent.Trackers.Count];

    /// <summary>
    /// The event of a regular announce: "started" until the current tracker accepted one, then a "completed" the
    /// tracker has not accepted yet (a lost one is sent again), otherwise none.
    /// </summary>
    private AnnounceEvent NextEvent() =>
        !_startedOn.Contains(CurrentTracker.OriginalString) ? AnnounceEvent.Started
        : _completedPending ? AnnounceEvent.Completed
        : AnnounceEvent.None;

    /// <summary>Some clients (uTorrent) draw a new key every few minutes; the next announce carries it.</summary>
    private void RefreshKeyIfDue(AnnounceEvent announceEvent)
    {
        if (_settings.KeyRefresh is { } every && every > TimeSpan.Zero && announceEvent != AnnounceEvent.Stopped && _sinceKey >= every)
        {
            _identity = _identity with { Key = IdentityTemplate.Expand(_profile.KeyTemplate, _random, _profile.Unreserved) };
            _sinceKey = TimeSpan.Zero;
            _logger.LogDebug("New tracker key: {Key}", _identity.Key);
        }
    }

    /// <summary>When a tracker does not answer, the next attempt goes to the next tracker of the torrent, if it has several.</summary>
    private void SwitchTracker()
    {
        if (_torrent.Trackers.Count > 1)
        {
            _trackerIndex = (_trackerIndex + 1) % _torrent.Trackers.Count;
            _logger.LogInformation("Next attempt goes to {Host}", CurrentTracker.Host);
        }
    }

    private TimeSpan RemainingManualWait()
    {
        var required = TimeSpan.FromSeconds(Math.Max(ManualAnnounceCooldown.TotalSeconds, _trackerMinInterval));
        var remaining = required - _sinceAttempt;
        return remaining > TimeSpan.Zero ? remaining : TimeSpan.Zero;
    }

    private static string Describe(AnnounceEvent announceEvent) =>
        announceEvent == AnnounceEvent.None ? "regular" : announceEvent.ToString().ToLowerInvariant();

    private void LogAnnounce(string label, AnnounceEvent announceEvent)
    {
        var swarm = _seeders is { } seeders && _leechers is { } leechers ? $" · {seeders} seeders / {leechers} leechers" : string.Empty;
        var next = announceEvent == AnnounceEvent.Stopped
            ? string.Empty
            : $" · next in {TimeSpan.FromSeconds(_interval):mm\\:ss}";

        _logger.LogInformation(
            "Announce ({Event}) ok · uploaded {Uploaded} · downloaded {Downloaded}{Swarm}{Next}",
            label,
            ByteSize.Format(_transfer.Uploaded),
            ByteSize.Format(_transfer.Downloaded),
            swarm,
            next);
    }

    /// <summary>
    /// After a failure, the next announce comes sooner than a full interval, but each new failure in a row doubles the
    /// wait (1, 2, 4... minutes, up to 30), like real clients do. A wait the tracker asked for wins.
    /// </summary>
    private void ScheduleRetry(TimeSpan? asked = null)
    {
        _consecutiveFailures++;
        var backoff = RetryDelay * Math.Pow(2, Math.Min(_consecutiveFailures - 1, 10));
        var delay = asked is { } wanted && wanted > TimeSpan.Zero
            ? (wanted > TimeSpan.FromSeconds(MaxTrackerInterval) ? TimeSpan.FromSeconds(MaxTrackerInterval) : wanted)
            : backoff > MaxRetryDelay ? MaxRetryDelay : backoff;
        _sinceAnnounce = TimeSpan.FromSeconds(_interval) - delay;
        _logger.LogInformation("Next attempt in {Delay}", delay.ToString(delay.TotalHours >= 1 ? @"h\:mm\:ss" : @"mm\:ss"));
    }

    private async Task ScrapeAsync(CancellationToken cancellationToken)
    {
        var url = AnnounceUrlBuilder.BuildScrape(_profile, CurrentTracker, _torrent.InfoHash);
        if (url is null)
        {
            _logger.LogInformation("This tracker does not seem to support scrape.");
            return;
        }

        try
        {
            var reply = await _tracker.RequestAsync(url, _profile, cancellationToken).ConfigureAwait(false);
            var scrape = ScrapeResponse.Parse(reply, _torrent.InfoHash);
            UpdateSwarm(scrape.Seeders, scrape.Leechers);
        }
        catch (TrackerException ex)
        {
            _logger.LogWarning("Scrape failed: {Message}", ex.Message);
        }
    }

    private void UpdateSwarm(int? seeders, int? leechers)
    {
        _seeders = seeders;
        _leechers = leechers;

        if (_settings.PauseUploadWithoutLeechers && leechers is { } count)
        {
            var others = count - (_transfer.IsSeeding ? 0 : 1);
            var suspend = others <= 0;
            if (suspend != _transfer.UploadSuspended)
            {
                _logger.LogInformation(suspend ? "No leechers: upload paused." : "Leechers are back: upload resumed.");
                _transfer.UploadSuspended = suspend;
            }
        }
    }

    private void RandomizeRates()
    {
        if (_settings.RandomizeUploadOnAnnounce is { } up)
        {
            _transfer.UploadRate = Math.Max(0, up.NextBytes(_random));
        }

        if (_settings.RandomizeDownloadOnAnnounce is { } down && !_transfer.IsSeeding)
        {
            _transfer.DownloadRate = Math.Max(0, down.NextBytes(_random));
        }
    }

    private void SetState(SessionState state)
    {
        _state = state;
        Publish();
    }

    private void Publish()
    {
        Snapshot = BuildSnapshot();
        if (SnapshotChanged is not { } handlers)
        {
            return;
        }

        foreach (var handler in handlers.GetInvocationList().Cast<Action<SessionSnapshot>>())
        {
            try
            {
                handler(Snapshot);
            }
            catch (Exception ex) when (ex is not OutOfMemoryException)
            {
                _logger.LogWarning("A listener of the session failed: {Message}", ex.Message);
            }
        }
    }

    private SessionSnapshot BuildSnapshot() => new()
    {
        State = _state,
        Uploaded = _transfer.Uploaded,
        Downloaded = _transfer.Downloaded,
        Left = _transfer.Left,
        TotalSize = _transfer.TotalSize,
        UploadRate = _transfer.UploadRate,
        DownloadRate = _transfer.DownloadRate,
        ActualUploadRate = _transfer.CurrentUploadRate,
        ActualDownloadRate = _transfer.CurrentDownloadRate,
        Seeders = _seeders,
        Leechers = _leechers,
        Interval = _interval,
        Elapsed = _elapsed,
        UntilNextAnnounce = TimeSpan.FromSeconds(Math.Max(0, _interval - _sinceAnnounce.TotalSeconds)),
        UntilManualAnnounce = RemainingManualWait(),
        Port = _port,
        LastError = _lastError,
        StopConditionMet = _stopConditionMet,
        PriorUploaded = Math.Max(0, _settings.PriorUploaded),
        PriorDownloaded = Math.Max(0, _settings.PriorDownloaded),
    };
}
