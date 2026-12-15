using Microsoft.Extensions.Logging;
using Microsoft.UI.Dispatching;
using RatioMaster.Core.Engine;
using RatioMaster.Core.Torrents;
using RatioMaster.Services;

namespace RatioMaster.ViewModels;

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
    ];

    private readonly ISessionFactory _factory;
    private readonly DispatcherQueue _ui;
    private readonly ILogger _logger;
    private SessionHandle? _handle;

    public TorrentItemViewModel(
        TorrentMetadata torrent,
        TorrentEntry entry,
        ISessionFactory factory,
        ILogger logger)
    {
        Torrent = torrent;
        _factory = factory;
        _logger = logger;
        _ui = DispatcherQueue.GetForCurrentThread();

        ClientName = entry.ClientName;
        UploadRateKiB = entry.UploadRateKiB;
        DownloadRateKiB = entry.DownloadRateKiB;
        InitialPercent = entry.InitialPercent;
        StopKindIndex = entry.StopKindIndex;
        StopValue = entry.StopValue;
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
    public partial SessionSnapshot? Snapshot { get; set; }

    public string Name => Torrent.Name;

    public string Details => $"{ByteSize.Format(Torrent.TotalLength)}  ·  {Torrent.Files.Count} file(s)  ·  {Torrent.Announce.Host}";

    public string InfoHash => Torrent.InfoHashHex;

    public string Tracker => Torrent.Announce.AbsoluteUri;

    public bool IsRunning => Snapshot?.State is SessionState.Starting or SessionState.Running or SessionState.Stopping;

    public bool CanEdit => !IsRunning;

    public bool CanStart => !IsRunning;

    public bool CanStop => Snapshot?.State is SessionState.Starting or SessionState.Running;

    public bool CanAnnounce => Snapshot?.State == SessionState.Running;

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

    public double ProgressPercent => Snapshot?.PercentComplete ?? InitialPercent;

    public string UploadedText => ByteSize.Format(Snapshot?.Uploaded ?? 0);

    public string DownloadedText => ByteSize.Format(Snapshot?.Downloaded ?? 0);

    public string RatioText => Snapshot?.Ratio is { } ratio ? ratio.ToString("0.00") : "–";

    public string SeedersText => Snapshot?.Seeders?.ToString() ?? "–";

    public string LeechersText => Snapshot?.Leechers?.ToString() ?? "–";

    public string ElapsedText => DurationFormat.Format(Snapshot?.Elapsed ?? TimeSpan.Zero);

    public string NextAnnounceText => IsRunning && Snapshot is { } s ? DurationFormat.Format(s.UntilNextAnnounce) : "–";

    public string SpeedText => IsRunning && Snapshot is { } s
        ? $"↑ {ByteSize.Format(s.UploadRate)}/s   ↓ {ByteSize.Format(s.DownloadRate)}/s"
        : string.Empty;

    public string ErrorText => Snapshot?.LastError ?? string.Empty;

    public bool HasError => !string.IsNullOrEmpty(ErrorText);

    public TorrentEntry ToEntry() => new()
    {
        InfoHash = Torrent.InfoHashHex,
        ClientName = ClientName,
        UploadRateKiB = (int)Math.Max(0, Math.Round(UploadRateKiB)),
        DownloadRateKiB = (int)Math.Max(0, Math.Round(DownloadRateKiB)),
        InitialPercent = Math.Clamp(InitialPercent, 0, 100),
        StopKindIndex = StopKindIndex,
        StopValue = StopValue,
    };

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

    partial void OnClientNameChanged(string value) => OptionsChanged?.Invoke();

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

    private void ApplyRates() =>
        _handle?.Session.SetRates((long)Math.Max(0, UploadRateKiB) * 1024, (long)Math.Max(0, DownloadRateKiB) * 1024);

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
            OnPropertyChanged(string.Empty);
        }
    }
}
