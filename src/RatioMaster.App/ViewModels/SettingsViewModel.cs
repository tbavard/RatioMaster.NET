using System.ComponentModel;
using RatioMaster.Core.Clients;
using RatioMaster.Core.Tracker;
using RatioMaster.Models;
using RatioMaster.Services;

namespace RatioMaster.ViewModels;

public sealed partial class SettingsViewModel : ObservableObject
{
    private static readonly TimeSpan SaveDelay = TimeSpan.FromMilliseconds(400);

    private readonly ISettingsService _settings;
    private readonly bool _loading;
    private CancellationTokenSource? _saveDelay;

    public SettingsViewModel(ISettingsService settings, ClientCatalog catalog)
    {
        _settings = settings;

        _loading = true;
        var s = settings.Current;
        ThemeIndex = (int)s.Theme;
        MinimizeToTray = s.MinimizeToTray;
        CloseToTray = s.CloseToTray;
        ListenForPeers = s.ListenForPeers;
        CheckForUpdates = s.CheckForUpdates;
        ResumeTorrentsOnStart = s.ResumeTorrentsOnStart;
        StartWithWindows = s.StartWithWindows;
        ShowNotifications = s.ShowNotifications;
        IncludePreReleases = s.IncludePreReleases;
        AnnounceUploadRandomEnabled = s.AnnounceUploadRandomEnabled;
        AnnounceUploadMinKiB = s.AnnounceUploadMinKiB;
        AnnounceUploadMaxKiB = s.AnnounceUploadMaxKiB;
        AnnounceDownloadRandomEnabled = s.AnnounceDownloadRandomEnabled;
        AnnounceDownloadMinKiB = s.AnnounceDownloadMinKiB;
        AnnounceDownloadMaxKiB = s.AnnounceDownloadMaxKiB;
        ClientName = catalog.GetOrDefault(s.ClientName).Name;
        UploadRateKiB = s.UploadRateKiB;
        DownloadRateKiB = s.DownloadRateKiB;
        IntervalSeconds = s.IntervalSeconds;
        UploadJitterEnabled = s.UploadJitterEnabled;
        UploadJitterMinKiB = s.UploadJitterMinKiB;
        UploadJitterMaxKiB = s.UploadJitterMaxKiB;
        DownloadJitterEnabled = s.DownloadJitterEnabled;
        DownloadJitterMinKiB = s.DownloadJitterMinKiB;
        DownloadJitterMaxKiB = s.DownloadJitterMaxKiB;
        RequestScrape = s.RequestScrape;
        PauseUploadWithoutLeechers = s.PauseUploadWithoutLeechers;
        IgnoreTrackerFailure = s.IgnoreTrackerFailure;
        AcceptInvalidCertificates = s.AcceptInvalidCertificates;
        ProxyTypeIndex = (int)s.ProxyType;
        ProxyHost = s.ProxyHost;
        ProxyPort = s.ProxyPort;
        ProxyUser = s.ProxyUser;
        ProxyPassword = s.ProxyPassword;
        _loading = false;
    }

    public static string ClientsFilePath => ClientCatalogLoader.DefaultUserFilePath;

    public bool IsProxyEnabled => ProxyTypeIndex != (int)ProxyType.None;

    [ObservableProperty]
    public partial int ThemeIndex { get; set; }

    [ObservableProperty]
    public partial bool MinimizeToTray { get; set; }

    [ObservableProperty]
    public partial bool CloseToTray { get; set; }

    [ObservableProperty]
    public partial bool ListenForPeers { get; set; }

    [ObservableProperty]
    public partial bool CheckForUpdates { get; set; }

    [ObservableProperty]
    public partial bool ResumeTorrentsOnStart { get; set; }

    [ObservableProperty]
    public partial bool StartWithWindows { get; set; }

    [ObservableProperty]
    public partial bool ShowNotifications { get; set; }

    [ObservableProperty]
    public partial bool IncludePreReleases { get; set; }

    [ObservableProperty]
    public partial bool AnnounceUploadRandomEnabled { get; set; }

    [ObservableProperty]
    public partial double AnnounceUploadMinKiB { get; set; }

    [ObservableProperty]
    public partial double AnnounceUploadMaxKiB { get; set; }

    [ObservableProperty]
    public partial bool AnnounceDownloadRandomEnabled { get; set; }

    [ObservableProperty]
    public partial double AnnounceDownloadMinKiB { get; set; }

    [ObservableProperty]
    public partial double AnnounceDownloadMaxKiB { get; set; }

    [ObservableProperty]
    public partial string ClientName { get; set; } = string.Empty;

    [ObservableProperty]
    public partial double UploadRateKiB { get; set; }

    [ObservableProperty]
    public partial double DownloadRateKiB { get; set; }

    [ObservableProperty]
    public partial double IntervalSeconds { get; set; }

    [ObservableProperty]
    public partial bool UploadJitterEnabled { get; set; }

    [ObservableProperty]
    public partial double UploadJitterMinKiB { get; set; }

    [ObservableProperty]
    public partial double UploadJitterMaxKiB { get; set; }

    [ObservableProperty]
    public partial bool DownloadJitterEnabled { get; set; }

    [ObservableProperty]
    public partial double DownloadJitterMinKiB { get; set; }

    [ObservableProperty]
    public partial double DownloadJitterMaxKiB { get; set; }

    [ObservableProperty]
    public partial bool RequestScrape { get; set; }

    [ObservableProperty]
    public partial bool PauseUploadWithoutLeechers { get; set; }

    [ObservableProperty]
    public partial bool IgnoreTrackerFailure { get; set; }

    [ObservableProperty]
    public partial bool AcceptInvalidCertificates { get; set; }

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(IsProxyEnabled))]
    public partial int ProxyTypeIndex { get; set; }

    [ObservableProperty]
    public partial string ProxyHost { get; set; } = string.Empty;

    [ObservableProperty]
    public partial double ProxyPort { get; set; }

    [ObservableProperty]
    public partial string ProxyUser { get; set; } = string.Empty;

    [ObservableProperty]
    public partial string ProxyPassword { get; set; } = string.Empty;

    [RelayCommand]
    private static void EditClientsFile()
    {
        try
        {
            FileOpener.Open(ClientCatalogLoader.EnsureUserFile());
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or System.ComponentModel.Win32Exception)
        {
            _ = App.GetService<IDialogService>().ShowErrorAsync("Cannot open clients.json", ex.Message);
        }
    }

    protected override void OnPropertyChanged(PropertyChangedEventArgs e)
    {
        base.OnPropertyChanged(e);
        if (!_loading && e.PropertyName != nameof(IsProxyEnabled))
        {
            Persist();
        }
    }

    private void Persist()
    {
        var s = _settings.Current;
        s.Theme = (AppTheme)Math.Clamp(ThemeIndex, 0, 2);
        s.MinimizeToTray = MinimizeToTray;
        s.CloseToTray = CloseToTray;
        s.ListenForPeers = ListenForPeers;
        s.CheckForUpdates = CheckForUpdates;
        s.ResumeTorrentsOnStart = ResumeTorrentsOnStart;
        s.ShowNotifications = ShowNotifications;
        if (s.StartWithWindows != StartWithWindows)
        {
            if (StartupRegistration.Apply(StartWithWindows, UpdateEnvironment.InstallDirectory))
            {
                s.StartWithWindows = StartWithWindows;
            }
            else
            {
                _ = App.GetService<IDialogService>().ShowErrorAsync("Cannot change the start with Windows", "The registry of the current user could not be changed.");
            }
        }
        s.IncludePreReleases = IncludePreReleases;
        s.AnnounceUploadRandomEnabled = AnnounceUploadRandomEnabled;
        s.AnnounceUploadMinKiB = ToInt(AnnounceUploadMinKiB);
        s.AnnounceUploadMaxKiB = ToInt(AnnounceUploadMaxKiB);
        s.AnnounceDownloadRandomEnabled = AnnounceDownloadRandomEnabled;
        s.AnnounceDownloadMinKiB = ToInt(AnnounceDownloadMinKiB);
        s.AnnounceDownloadMaxKiB = ToInt(AnnounceDownloadMaxKiB);
        s.ClientName = ClientName;
        s.UploadRateKiB = ToInt(UploadRateKiB);
        s.DownloadRateKiB = ToInt(DownloadRateKiB);
        s.IntervalSeconds = Math.Clamp(ToInt(IntervalSeconds), 60, 3600);
        s.UploadJitterEnabled = UploadJitterEnabled;
        s.UploadJitterMinKiB = ToInt(UploadJitterMinKiB);
        s.UploadJitterMaxKiB = ToInt(UploadJitterMaxKiB);
        s.DownloadJitterEnabled = DownloadJitterEnabled;
        s.DownloadJitterMinKiB = ToInt(DownloadJitterMinKiB);
        s.DownloadJitterMaxKiB = ToInt(DownloadJitterMaxKiB);
        s.RequestScrape = RequestScrape;
        s.PauseUploadWithoutLeechers = PauseUploadWithoutLeechers;
        s.IgnoreTrackerFailure = IgnoreTrackerFailure;
        s.AcceptInvalidCertificates = AcceptInvalidCertificates;
        s.ProxyType = (ProxyType)Math.Clamp(ProxyTypeIndex, 0, 4);
        s.ProxyHost = ProxyHost.Trim();
        s.ProxyPort = Math.Clamp(ToInt(ProxyPort), 0, 65535);
        s.ProxyUser = ProxyUser;
        s.ProxyPassword = ProxyPassword;
        ScheduleSave();
    }

    /// <summary>Writes the settings now when a change is still waiting, for example when RatioMaster closes.</summary>
    public void Flush()
    {
        if (_saveDelay is { } pending)
        {
            pending.Cancel();
            _saveDelay = null;
            _settings.Save();
        }
    }

    // The settings in memory change at once; the file (and the encryption of the proxy password) waits for a pause in the typing.
    private async void ScheduleSave()
    {
        _saveDelay?.Cancel();
        var delay = _saveDelay = new CancellationTokenSource();
        try
        {
            await Task.Delay(SaveDelay, delay.Token);
        }
        catch (OperationCanceledException)
        {
            return;
        }

        if (ReferenceEquals(_saveDelay, delay))
        {
            _saveDelay = null;
            _settings.Save();
        }
    }

    private static int ToInt(double value) => double.IsNaN(value) ? 0 : (int)Math.Max(0, Math.Round(value));
}
