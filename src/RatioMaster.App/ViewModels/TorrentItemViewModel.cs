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
    private static readonly SolidColorBrush ActiveBrush = new(Windows.UI.Color.FromArgb(255, 0x6C, 0xCB, 0x5F));
    private static readonly SolidColorBrush RetryingBrush = new(Windows.UI.Color.FromArgb(255, 0xF7, 0xA9, 0x3B));
    private static readonly SolidColorBrush RefusedBrush = new(Windows.UI.Color.FromArgb(255, 0xFF, 0x6B, 0x6B));
    private static readonly SolidColorBrush StoppedBrush = new(Windows.UI.Color.FromArgb(255, 0x8A, 0x8A, 0x8A));

    public static readonly string[] StopOptions =
    [
        "Never",
        "After (seconds)",
        "Seeders below",
        "Leechers below",
        "Uploaded above (MiB)",
        "Downloaded above (MiB)",
        "Leechers per seeder below",
    ];

    private readonly ISessionFactory _factory;
    private readonly IClientMemoryReader _memoryReader;
    private readonly ClientCatalog _catalog;
    private readonly DispatcherQueue _ui;
    private readonly ILogger _logger;
    private SessionHandle? _handle;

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
    }

    public event Action? OptionsChanged;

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

    public SolidColorBrush StatusBrush => Status switch
    {
        TorrentStatus.Active => ActiveBrush,
        TorrentStatus.Retrying => RetryingBrush,
        TorrentStatus.Refused => RefusedBrush,
        _ => StoppedBrush,
    };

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

    public string ErrorText => Snapshot?.LastError ?? string.Empty;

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

        try
        {
            _handle = _factory.Create(Torrent, ToEntry());
        }
        catch (Exception ex) when (ex is ArgumentException or UriFormatException or InvalidOperationException)
        {
            _logger.LogError("Cannot start {Name}: {Message}", Name, ex.Message);
            return;
        }

        _handle.Session.SnapshotChanged += OnSnapshot;
        _handle.Session.Start();
    }

    public async Task StopAsync()
    {
        if (_handle is { } handle)
        {
            _handle = null;
            handle.Session.SnapshotChanged -= OnSnapshot;
            await handle.DisposeAsync();
            Apply(handle.Session.Snapshot);
            KeepProgress(handle.Session.Snapshot);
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

    partial void OnCustomPeerIdChanged(string value) => OptionsChanged?.Invoke();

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
        Snapshot = snapshot;
        OnPropertyChanged(string.Empty);

        if (snapshot.State is SessionState.Stopped or SessionState.Faulted && _handle is { } handle)
        {
            _handle = null;
            handle.Session.SnapshotChanged -= OnSnapshot;
            _ = handle.DisposeAsync().AsTask();
            KeepProgress(snapshot);
            OnPropertyChanged(string.Empty);
        }
    }

    /// <summary>The next run starts where this one ended, so the tracker sees a consistent "left" and a finished torrent seeds.</summary>
    private void KeepProgress(SessionSnapshot snapshot)
    {
        if (snapshot.ResumePercent is { } percent && percent > InitialPercent)
        {
            InitialPercent = percent;
        }
    }
}
