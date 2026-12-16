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
    private static readonly TimeSpan RetryDelay = TimeSpan.FromSeconds(60);

    private readonly TorrentMetadata _torrent;
    private readonly ClientProfile _profile;
    private readonly ClientIdentity _identity;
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
    private int _interval;
    private int? _seeders;
    private int? _leechers;
    private string? _lastError;
    private PeerListener? _listener;
    private bool _startAccepted;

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
        _settings = settings;
        _tracker = tracker;
        _time = timeProvider ?? TimeProvider.System;
        _random = random ?? Random.Shared;
        _logger = logger ?? NullLogger.Instance;

        _port = settings.Port > 0 ? settings.Port : _random.Next(1025, 65535);
        _interval = Math.Clamp(settings.Interval, MinInterval, MaxInterval);
        _transfer = new TransferState(
            torrent.TotalLength,
            settings.InitialPercentComplete,
            settings.UploadRate,
            settings.DownloadRate,
            _random)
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

    public void RequestAnnounce() => _announceRequested = true;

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

                var completed = _transfer.Advance(delta);
                Publish();

                if (_settings.StopCondition.IsMet(Snapshot))
                {
                    _logger.LogInformation("Stop condition reached ({Kind}).", _settings.StopCondition.Kind);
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
                    var regular = _startAccepted ? AnnounceEvent.None : AnnounceEvent.Started;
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
        finally
        {
            _listener?.Dispose();
            _listener = null;
            if (announceStopped && _state != SessionState.Idle)
            {
                await SendStoppedAsync().ConfigureAwait(false);
            }
        }
    }

    private void StartListener()
    {
        if (!_settings.ListenForPeers)
        {
            return;
        }

        _listener = PeerListener.TryStart(_port, _torrent.InfoHash, PercentEncoding.Decode(_identity.PeerId));
        if (_listener is null)
        {
            _logger.LogWarning("Port {Port} is already in use, not listening for peers.", _port);
        }
        else
        {
            _logger.LogInformation("Listening for peers on port {Port}.", _port);
        }
    }

    private async Task SendStoppedAsync()
    {
        SetState(SessionState.Stopping);
        using var timeout = new CancellationTokenSource(StopAnnounceTimeout);
        try
        {
            await AnnounceAsync(AnnounceEvent.Stopped, timeout.Token).ConfigureAwait(false);
        }
        catch (OperationCanceledException)
        {
            _logger.LogWarning("The final 'stopped' announce timed out.");
        }

        SetState(SessionState.Stopped);
    }

    /// <summary>Returns false when the session must end because the tracker refused it.</summary>
    private async Task<bool> AnnounceAsync(AnnounceEvent announceEvent, CancellationToken cancellationToken)
    {
        _sinceAnnounce = TimeSpan.Zero;
        var parameters = new AnnounceParameters(
            _torrent.Announce,
            _torrent.InfoHash,
            _identity,
            _port,
            _transfer.Uploaded,
            _transfer.Downloaded,
            _transfer.Left,
            _transfer.TotalSize,
            _settings.NumWant,
            announceEvent,
            _settings.LocalIp);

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
            ScheduleRetry();
            Publish();
            return true;
        }

        if (response.IsFailure)
        {
            _lastError = response.FailureReason;
            _logger.LogWarning("Announce ({Event}) refused by the tracker: {Reason}", label, response.FailureReason);
            ScheduleRetry();
            Publish();
            return _settings.IgnoreTrackerFailure;
        }

        _lastError = null;
        _startAccepted |= announceEvent == AnnounceEvent.Started;
        if (response.WarningMessage is not null)
        {
            _logger.LogWarning("Tracker warning: {Message}", response.WarningMessage);
        }

        if (response.Interval is { } interval)
        {
            _interval = Math.Clamp(interval, MinInterval, MaxInterval);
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

    /// <summary>After a failure, the next announce happens after <see cref="RetryDelay"/> instead of a full interval.</summary>
    private void ScheduleRetry() =>
        _sinceAnnounce = TimeSpan.FromSeconds(Math.Max(0, _interval - RetryDelay.TotalSeconds));

    private async Task ScrapeAsync(CancellationToken cancellationToken)
    {
        var url = AnnounceUrlBuilder.BuildScrape(_profile, _torrent.Announce, _torrent.InfoHash);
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
            var suspend = count == 0;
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
        SnapshotChanged?.Invoke(Snapshot);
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
        Port = _port,
        LastError = _lastError,
    };
}
