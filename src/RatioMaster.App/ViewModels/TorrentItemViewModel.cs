using Microsoft.Extensions.Logging;
using Microsoft.UI.Dispatching;
using Microsoft.UI.Xaml.Media;
using RatioMaster.Core.Clients;
using RatioMaster.Core.Engine;
using RatioMaster.Core.Torrents;
using RatioMaster.Services;

namespace RatioMaster.ViewModels;

/// <summary>What the colored dot of a torrent says.</summary>
public enum TorrentStatus
{
    Active,
    Retrying,
    Refused,
    Stopped,
}

public sealed partial class TorrentItemViewModel : ObservableObject
{
    public static readonly string[] StopOptions =
    [
        "Never",
        "After (seconds)",
        "Seeders below",
        "Leechers below",
        "Uploaded above (MiB)",
        "Downloaded above (MiB)",
        "Leechers per seeder below",
        "Ratio reached (all runs)",
    ];

    /// <summary>What a snapshot of a running session changes, as long as its state and its error stay the same.</summary>
    private static readonly string[] LiveProperties =
    [
        nameof(UploadRateLine),
        nameof(DownloadRateLine),
        nameof(UploadRateText),
        nameof(DownloadRateText),
        nameof(CurrentUploadRate),
        nameof(CurrentDownloadRate),
        nameof(ProgressPercent),
        nameof(ProgressLine),
        nameof(IsIncomplete),
        nameof(UploadedText),
        nameof(DownloadedText),
        nameof(RatioText),
        nameof(AllTimeText),
        nameof(SeedersText),
        nameof(LeechersText),
        nameof(SwarmText),
        nameof(ElapsedText),
        nameof(NextAnnounceText),
        nameof(StatusTooltip),
        nameof(StatusLine),
        nameof(AnnounceCountdown),
        nameof(AnnounceLabel),
        nameof(CanAnnounce),
    ];

    private readonly ISessionFactory _factory;
    private readonly IClientMemoryReader _memoryReader;
    private readonly ClientCatalog _catalog;
    private readonly DispatcherQueue _ui;
    private readonly ILogger _logger;
    private SessionHandle? _handle;
    private string? _startError;
    private long _totalUploaded;
    private long _totalDownloaded;

    // Set while RatioMaster closes: the torrent was running and starts again next time.
    private bool _resumeNextTime;

    public TorrentItemViewModel(
        TorrentMetadata torrent,
        TorrentEntry entry,
        ISessionFactory factory,
        IClientMemoryReader memoryReader,
        ClientCatalog catalog,
        ILogger logger)
    {
        Torrent = torrent;
        _factory = factory;
        _memoryReader = memoryReader;
        _catalog = catalog;
        _logger = logger;
        _ui = DispatcherQueue.GetForCurrentThread();

        ClientName = entry.ClientName;
        UploadRateKiB = entry.UploadRateKiB;
        DownloadRateKiB = entry.DownloadRateKiB;
        InitialPercent = entry.InitialPercent;
        StopKindIndex = entry.StopKindIndex;
        StopValue = entry.StopValue;
        CustomPeerId = entry.CustomPeerId;
        CustomKey = entry.CustomKey;
        CustomPort = entry.CustomPort;
        CustomNumWant = entry.CustomNumWant;
        _totalUploaded = entry.TotalUploaded;
        _totalDownloaded = entry.TotalDownloaded;
        WasRunning = entry.WasRunning;
    }

    public event Action? OptionsChanged;

    /// <summary>Raised on the UI thread when a run ends by itself: the tracker refused it or its stop condition was met.</summary>
    public event Action<TorrentItemViewModel, SessionSnapshot>? RunEnded;

    /// <summary>The torrent was running when RatioMaster last closed.</summary>
    public bool WasRunning { get; private set; }

    /// <summary>What every run sent, the current one included.</summary>
    public long AllTimeUploaded => _totalUploaded + (IsRunning ? Snapshot?.Uploaded ?? 0 : 0);

    /// <summary>What every run received, the current one included.</summary>
    public long AllTimeDownloaded => _totalDownloaded + (IsRunning ? Snapshot?.Downloaded ?? 0 : 0);

    public string AllTimeText => $"All runs: ↑ {ByteSize.Format(AllTimeUploaded)}  ·  ↓ {ByteSize.Format(AllTimeDownloaded)}"
        + (AllTimeRatio is { } ratio ? $"  ·  ratio {ratio:0.00}" : string.Empty);

    private double? AllTimeRatio
    {
        get
        {
            var basis = AllTimeDownloaded / 1024 >= 100 ? AllTimeDownloaded : Torrent.TotalLength;
            return basis / 1024 < 100 ? null : Math.Round((double)AllTimeUploaded / basis, 2);
        }
    }

    public TorrentMetadata Torrent { get; }

    [ObservableProperty]
    public partial string ClientName { get; set; } = string.Empty;

    [ObservableProperty]
    public partial double UploadRateKiB { get; set; }

    [ObservableProperty]
    public partial double DownloadRateKiB { get; set; }

    [ObservableProperty]
    public partial double InitialPercent { get; set; }

    [ObservableProperty]
    public partial int StopKindIndex { get; set; }

    [ObservableProperty]
    public partial double StopValue { get; set; }

    [ObservableProperty]
    public partial string CustomPeerId { get; set; } = string.Empty;

    [ObservableProperty]
    public partial string CustomKey { get; set; } = string.Empty;

    [ObservableProperty]
    public partial double CustomPort { get; set; }

    [ObservableProperty]
    public partial double CustomNumWant { get; set; }

    [ObservableProperty]
    public partial string IdentityStatus { get; set; } = string.Empty;

    [ObservableProperty]
    public partial SessionSnapshot? Snapshot { get; set; }

    public string Name => Torrent.Name;

    /// <summary>What a screen reader says for the row.</summary>
    public override string ToString() => $"{Name}, {(StatusLabel.Length > 0 ? StatusLabel : StatusLine)}";

    public string Details => $"{SizeText}  ·  {(Torrent.Files.Count == 1 ? "1 file" : $"{Torrent.Files.Count} files")}  ·  {Torrent.Announce.Host}";

    public string DetailsTooltip => $"{Tracker}\n{InfoHash}";

    public string SizeText => ByteSize.Format(Torrent.TotalLength);

    /// <summary>Second line of a row: size, tracker and the client the tracker sees.</summary>
    public string SubLine => $"{SizeText}  ·  {Torrent.Announce.Host}  ·  {_catalog.GetOrDefault(ClientName ?? string.Empty).Name}";

    /// <summary>The time left before "Announce now" is allowed, or nothing.</summary>
    public string AnnounceCountdown => Snapshot is { State: SessionState.Running } running && running.UntilManualAnnounce > TimeSpan.Zero
        ? DurationFormat.Format(running.UntilManualAnnounce)
        : string.Empty;

    public TorrentStatus Status => Snapshot switch
    {
        null or { State: SessionState.Idle or SessionState.Stopped } => TorrentStatus.Stopped,
        { State: SessionState.Faulted } => TorrentStatus.Refused,
        { LastError.Length: > 0 } => TorrentStatus.Retrying,
        _ => TorrentStatus.Active,
    };

    // The dot of each status uses a theme color, so it reads well in light, dark and high contrast themes.
    public bool IsStatusActive => Status == TorrentStatus.Active;

    public bool IsStatusRetrying => Status == TorrentStatus.Retrying;

    public bool IsStatusRefused => Status == TorrentStatus.Refused;

    /// <summary>Stopped after a run (a filled grey dot); a torrent never started shows an empty circle.</summary>
    public bool IsStatusStopped => Status == TorrentStatus.Stopped && Snapshot is not null;

    public bool IsStatusNotStarted => Snapshot is null;

    public string StatusTooltip => Status switch
    {
        TorrentStatus.Active => $"Running · next announce in {NextAnnounceText}",
        TorrentStatus.Retrying => $"Announce failed: {ErrorText}\nNew attempt in {NextAnnounceText}",
        TorrentStatus.Refused => $"Refused by the tracker: {ErrorText}",
        _ => "Stopped",
    };

    /// <summary>Shown in the list instead of the speeds when the torrent is not simply running.</summary>
    public string StatusLabel => Status switch
    {
        TorrentStatus.Retrying => "Retrying",
        TorrentStatus.Refused => "Refused",
        TorrentStatus.Stopped => Snapshot is null ? string.Empty : "Stopped",
        _ => string.Empty,
    };

    public bool ShowsSpeeds => Status is TorrentStatus.Active;

    /// <summary>One sentence under the name of the torrent in the details.</summary>
    public string StatusLine => Status switch
    {
        TorrentStatus.Active => $"Running · next announce in {NextAnnounceText}",
        TorrentStatus.Retrying => $"Retrying · new attempt in {NextAnnounceText}",
        TorrentStatus.Refused => "Refused by the tracker",
        _ => Snapshot is null ? "Not started" : "Stopped",
    };

    public string UploadRateLine => IsRunning && Snapshot is { } s ? $"↑ {ByteSize.Format(s.ActualUploadRate)}/s" : "–";

    public string DownloadRateLine => IsRunning && Snapshot is { } s ? $"↓ {ByteSize.Format(s.ActualDownloadRate)}/s" : "–";

    public string ProgressLine => $"{ProgressPercent:0.#} % done";

    public string UploadRateText => ShowsSpeeds && Snapshot is { } s ? $"↑ {ByteSize.Format(s.ActualUploadRate)}/s" : string.Empty;

    /// <summary>Only while there is something left to download.</summary>
    public string DownloadRateText => ShowsSpeeds && Snapshot is { Left: > 0, DownloadRate: > 0 } s ? $"↓ {ByteSize.Format(s.ActualDownloadRate)}/s" : string.Empty;

    public bool IsIncomplete => ProgressPercent < 100;

    public long CurrentUploadRate => Status is TorrentStatus.Active ? Snapshot?.ActualUploadRate ?? 0 : 0;

    public long CurrentDownloadRate => Status is TorrentStatus.Active ? Snapshot?.ActualDownloadRate ?? 0 : 0;

    public string InfoHash => Torrent.InfoHashHex;

    public string Tracker => Torrent.Announce.AbsoluteUri;

    public bool IsRunning => Snapshot?.State is SessionState.Starting or SessionState.Running or SessionState.Stopping;

    public bool CanEdit => !IsRunning;

    public bool CanStart => !IsRunning;

    public bool CanStop => Snapshot?.State is SessionState.Starting or SessionState.Running;

    public bool CanAnnounce => Snapshot?.State == SessionState.Running && Snapshot.UntilManualAnnounce <= TimeSpan.Zero;

    /// <summary>Label of the "Announce now" button, with the time left when the tracker must not be bothered yet.</summary>
    public string AnnounceLabel => Snapshot is { State: SessionState.Running } running && running.UntilManualAnnounce > TimeSpan.Zero
        ? $"Announce in {DurationFormat.Format(running.UntilManualAnnounce)}"
        : "Announce now";

    /// <summary>A refusal ends the session (red); other errors are retried (yellow).</summary>
    public InfoBarSeverity ErrorSeverity => Snapshot?.State == SessionState.Faulted ? InfoBarSeverity.Error : InfoBarSeverity.Warning;

    public string ErrorTitle => Snapshot switch
    {
        _ when _startError is not null && !IsRunning => "This torrent cannot start",
        { State: SessionState.Faulted } => "The tracker refused this torrent",
        { State: SessionState.Running } => "Announce failed",
        _ => "Tracker problem",
    };

    public bool StopValueEnabled => CanEdit && StopKindIndex > 0;

    public string StateText => Snapshot?.State switch
    {
        SessionState.Starting => "Starting",
        SessionState.Running => "Running",
        SessionState.Stopping => "Stopping",
        SessionState.Stopped => "Stopped",
        SessionState.Faulted => "Rejected by tracker",
        _ => "Idle",
    };

    public double ProgressPercent => Snapshot?.PercentComplete ?? (double.IsNaN(InitialPercent) ? 0 : Math.Clamp(InitialPercent, 0, 100));

    public string UploadedText => ByteSize.Format(Snapshot?.Uploaded ?? 0);

    public string DownloadedText => ByteSize.Format(Snapshot?.Downloaded ?? 0);

    public string RatioText => Snapshot?.Ratio is { } ratio ? ratio.ToString("0.00") : "–";

    public string SeedersText => Snapshot?.Seeders?.ToString() ?? "–";

    public string LeechersText => Snapshot?.Leechers?.ToString() ?? "–";

    public string SwarmText => $"{SeedersText} / {LeechersText}";

    public string ElapsedText => DurationFormat.Format(Snapshot?.Elapsed ?? TimeSpan.Zero);

    public string NextAnnounceText => IsRunning && Snapshot is { } s ? DurationFormat.Format(s.UntilNextAnnounce) : "–";

    public string SpeedText => IsRunning && Snapshot is { } s
        ? $"↑ {ByteSize.Format(s.ActualUploadRate)}/s   ↓ {ByteSize.Format(s.ActualDownloadRate)}/s"
        : string.Empty;

    public string UploadSpeedText => IsRunning && Snapshot is { } s ? ByteSize.Format(s.ActualUploadRate) + "/s" : "–";

    public string DownloadSpeedText => IsRunning && Snapshot is { } s ? ByteSize.Format(s.ActualDownloadRate) + "/s" : "–";

    /// <summary>The tracker error of the run, or why the torrent could not start.</summary>
    public string ErrorText => Snapshot?.LastError ?? _startError ?? string.Empty;

    /// <summary>Shown under the peer ID box while what is typed cannot be sent.</summary>
    public string PeerIdProblem => SessionFactory.CheckPeerId(CustomPeerId) ?? string.Empty;

    public bool HasPeerIdProblem => PeerIdProblem.Length > 0;

    public bool HasError => !string.IsNullOrEmpty(ErrorText);

    /// <summary>While a torrent runs, what it has completed so far, so a crash or a Windows restart does not lose it.</summary>
    private double SavedPercent => IsRunning && Snapshot?.ResumePercent is { } percent && percent > InitialPercent ? percent : InitialPercent;

    public TorrentEntry ToEntry() => new TorrentEntry
    {
        InfoHash = Torrent.InfoHashHex,
        ClientName = ClientName,
        UploadRateKiB = TorrentEntry.ToInt(UploadRateKiB),
        DownloadRateKiB = TorrentEntry.ToInt(DownloadRateKiB),
        InitialPercent = SavedPercent,
        TotalUploaded = AllTimeUploaded,
        TotalDownloaded = AllTimeDownloaded,
        WasRunning = IsRunning || _resumeNextTime,
        StopKindIndex = StopKindIndex,
        StopValue = StopValue,
        CustomPeerId = (CustomPeerId ?? string.Empty).Trim(),
        CustomKey = (CustomKey ?? string.Empty).Trim(),
        CustomPort = TorrentEntry.ToInt(CustomPort, 65535),
        CustomNumWant = TorrentEntry.ToInt(CustomNumWant, 1000),
    }.Normalized();

    public void Start()
    {
        if (IsRunning)
        {
            return;
        }

        _resumeNextTime = false;
        WasRunning = false;
        try
        {
            _handle = _factory.Create(Torrent, ToEntry());
        }
        catch (Exception ex) when (ex is ArgumentException or UriFormatException or InvalidOperationException)
        {
            _logger.LogError("Cannot start {Name}: {Message}", Name, ex.Message);
            _startError = ex.Message;
            OnPropertyChanged(string.Empty);
            return;
        }

        if (_startError is not null)
        {
            _startError = null;
            OnPropertyChanged(string.Empty);
        }

        _handle.Session.SnapshotChanged += OnSnapshot;
        _handle.Session.Start();
    }

    /// <param name="resumeNextTime">True when RatioMaster closes: a running torrent starts again at the next launch.</param>
    public async Task StopAsync(bool resumeNextTime = false)
    {
        if (_handle is { } handle)
        {
            _resumeNextTime = resumeNextTime;
            _handle = null;
            handle.Session.SnapshotChanged -= OnSnapshot;
            await handle.DisposeAsync();
            Apply(handle.Session.Snapshot);
            EndRun(handle.Session.Snapshot);
        }
    }

    public void AnnounceNow() => _handle?.Session.RequestAnnounce();

    partial void OnUploadRateKiBChanged(double value)
    {
        ApplyRates();
        OptionsChanged?.Invoke();
    }

    partial void OnDownloadRateKiBChanged(double value)
    {
        ApplyRates();
        OptionsChanged?.Invoke();
    }

    partial void OnClientNameChanged(string value)
    {
        OnPropertyChanged(nameof(SubLine));
        OptionsChanged?.Invoke();
    }

    partial void OnInitialPercentChanged(double value)
    {
        OnPropertyChanged(nameof(ProgressPercent));
        OptionsChanged?.Invoke();
    }

    partial void OnStopKindIndexChanged(int value)
    {
        OnPropertyChanged(nameof(StopValueEnabled));
        OptionsChanged?.Invoke();
    }

    partial void OnStopValueChanged(double value) => OptionsChanged?.Invoke();

    partial void OnCustomPeerIdChanged(string value)
    {
        OnPropertyChanged(nameof(PeerIdProblem));
        OnPropertyChanged(nameof(HasPeerIdProblem));
        OptionsChanged?.Invoke();
    }

    partial void OnCustomKeyChanged(string value) => OptionsChanged?.Invoke();

    partial void OnCustomPortChanged(double value) => OptionsChanged?.Invoke();

    partial void OnCustomNumWantChanged(double value) => OptionsChanged?.Invoke();

    [RelayCommand]
    private async Task ReadFromClientAsync()
    {
        var profile = _catalog.GetOrDefault(ClientName);
        IdentityStatus = "Looking for " + profile.Name + "...";

        var result = await _memoryReader.ReadAsync(profile);
        IdentityStatus = result.Describe(profile.Name);
        _logger.LogInformation("{Status}", IdentityStatus);

        if (result.Hint is { } hint)
        {
            CustomPeerId = hint.PeerId ?? string.Empty;
            CustomKey = hint.Key ?? string.Empty;
            CustomPort = hint.Port ?? 0;
            CustomNumWant = hint.NumWant ?? 0;
        }
    }

    [RelayCommand]
    private void ClearIdentity()
    {
        CustomPeerId = string.Empty;
        CustomKey = string.Empty;
        CustomPort = 0;
        CustomNumWant = 0;
        IdentityStatus = "A new identity will be generated at every start.";
    }

    private void ApplyRates()
    {
        if (double.IsNaN(UploadRateKiB) || double.IsNaN(DownloadRateKiB))
        {
            return;
        }

        _handle?.Session.SetRates(TorrentEntry.ToInt(UploadRateKiB) * 1024L, TorrentEntry.ToInt(DownloadRateKiB) * 1024L);
    }

    private void OnSnapshot(SessionSnapshot snapshot) => _ui.TryEnqueue(() => Apply(snapshot));

    private void Apply(SessionSnapshot snapshot)
    {
        var previous = Snapshot;
        Snapshot = snapshot;
        if (previous is null || previous.State != snapshot.State || previous.LastError != snapshot.LastError)
        {
            OnPropertyChanged(string.Empty);
        }
        else
        {
            foreach (var name in LiveProperties)
            {
                OnPropertyChanged(name);
            }
        }

        if (snapshot.State is SessionState.Stopped or SessionState.Faulted && _handle is { } handle)
        {
            _handle = null;
            handle.Session.SnapshotChanged -= OnSnapshot;
            _ = handle.DisposeAsync().AsTask();
            EndRun(snapshot);
            OnPropertyChanged(string.Empty);
            if (snapshot.State == SessionState.Faulted || snapshot.StopConditionMet)
            {
                RunEnded?.Invoke(this, snapshot);
            }
        }
    }

    /// <summary>
    /// The next run starts where this one ended, so the tracker sees a consistent "left" and a finished torrent seeds,
    /// and what this run sent and received joins the totals.
    /// </summary>
    private void EndRun(SessionSnapshot snapshot)
    {
        _totalUploaded += snapshot.Uploaded;
        _totalDownloaded += snapshot.Downloaded;
        if (snapshot.ResumePercent is { } percent && percent > InitialPercent)
        {
            InitialPercent = percent;
        }
        else
        {
            OptionsChanged?.Invoke();
        }
    }
}
